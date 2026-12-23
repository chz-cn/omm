// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;

using Omm.Slices;
using Omm.Yaml;

namespace Omm.Format;

public static partial class SliceFrontMatter {
  private const int MaxTimestampLength = 20;
  private const int MaxAppendLength = 9;
  private const int MaxKeyLength = 8;

  private const uint IdentityBit = 1u << 0;
  private const uint CreatedBit = 1u << 1;
  private const uint AppendBit = 1u << 2;
  private const uint ArchivedBit = 1u << 3;

  private static ReadOnlySpan<byte> IdentityKeyText => "identity"u8;

  private static ReadOnlySpan<byte> CreatedKeyText => "created"u8;

  private static ReadOnlySpan<byte> AppendKeyText => "append"u8;

  private static ReadOnlySpan<byte> ArchivedKeyText => "archived"u8;

  private enum ParserStatus : byte {
    NeedMore = 0,
    Closed = 1,
    Error = 2,
  }

  private enum ParserPhase : byte {
    Opening = 0,
    LineStart = 1,
    AfterFence = 2,
    Key = 3,
    Value = 4,
  }

  private enum StandardField : byte {
    None = 0,
    Identity = 1,
    Created = 2,
    Append = 3,
    Archived = 4,
  }

  private readonly struct FieldValue {
    private FieldValue (
      string? identity,
      DateTime timestamp,
      SliceAppend append,
      ReadSliceError error
    ) {
      this.Identity = identity;
      this.Timestamp = timestamp;
      this.Append = append;
      this.Error = error;
    }

    public string? Identity { get; }

    public DateTime Timestamp { get; }

    public SliceAppend Append { get; }

    public ReadSliceError Error { get; }

    public static FieldValue FromIdentity (string identity)
      => new (identity, default, (SliceAppend)(-1), ReadSliceError.None);

    public static FieldValue FromTimestamp (DateTime timestamp)
      => new (null, timestamp, (SliceAppend)(-1), ReadSliceError.None);

    public static FieldValue FromAppend (SliceAppend append)
      => new (null, default, append, ReadSliceError.None);

    public static FieldValue Failed (ReadSliceError error)
      => new (null, default, (SliceAppend)(-1), error);
  }

  private struct FieldsBuilder {
    private uint _seen;
    private string _identity;
    private DateTime _created;
    private bool _has_created;
    private SliceAppend _append;
    private DateTime _archived;
    private LineRange _identity_line;
    private LineRange _created_line;
    private LineRange _append_line;
    private LineRange _archived_line;

    public FieldsBuilder () {
      this._seen = 0;
      this._identity = "";
      this._created = default;
      this._has_created = false;
      this._append = (SliceAppend)(-1);
      this._archived = default;
      this._identity_line = default;
      this._created_line = default;
      this._append_line = default;
      this._archived_line = default;
    }

    public bool TrySelectField (
      StandardField field, out ReadSliceError error
    ) {
      error = ReadSliceError.None;

      if (field is StandardField.None) {
        return true;
      }

      uint bit = GetFieldBit (field);

      if ((this._seen & bit) != 0) {
        error = ReadSliceError.DuplicateField;
        return false;
      }

      if ((field is StandardField.Append
          && (this._seen & ArchivedBit) != 0)
        || (field is StandardField.Archived
          && (this._seen & AppendBit) != 0)) {
        error = ReadSliceError.ArchivedAppendPresent;
        return false;
      }

      this._seen |= bit;
      return true;
    }

    public void SetValue (
      StandardField field,
      in FieldValue value,
      LineRange line
    ) {
      switch (field) {
        case StandardField.Identity:
          this._identity = value.Identity!;
          this._identity_line = line;
          break;
        case StandardField.Created:
          this._created = value.Timestamp;
          this._has_created = true;
          this._created_line = line;
          break;
        case StandardField.Append:
          this._append = value.Append;
          this._append_line = line;
          break;
        case StandardField.Archived:
          this._archived = value.Timestamp;
          this._archived_line = line;
          break;
      }
    }

    public bool TryValidateRequired (out ReadSliceError error) {
      if (this._identity.Length is 0 || !this._has_created) {
        error = ReadSliceError.FrontMatterMissing;
        return false;
      }

      error = ReadSliceError.None;
      return true;
    }

    public SliceFrontMatterLayout ToLayout (
      uint body_start, uint content_end
    ) => new (body_start, content_end) {
      Fields = new SliceFrontMatterFields {
        Identity = this._identity,
        Created = this._created,
        Append = this._append,
        Archived = this._archived,
      },
      Lines = new SliceFrontMatterLines {
        Identity = this._identity_line,
        Created = this._created_line,
        Append = this._append_line,
        Archived = this._archived_line,
      },
    };

    private static uint GetFieldBit (StandardField field) => field switch {
      StandardField.Identity => IdentityBit,
      StandardField.Created => CreatedBit,
      StandardField.Append => AppendBit,
      StandardField.Archived => ArchivedBit,
      _ => 0,
    };
  }

  private ref struct Parser {
    private Utf8Decoder _decoder;
    private LineTracker _tracker;
    private KeyParser _key;
    private ValueParser _value;
    private FieldsBuilder _fields;
    private StandardField _field;
    private ParserPhase _phase;
    private ParserStatus _status;
    private ReadSliceError _error;
    private int _opening_dashes;
    private int _line_dashes;
    private uint _body_start;
    private uint _content_end;

    public Parser (Span<byte> key_buffer, Span<byte> value_buffer) {
      this._decoder = default;
      this._tracker = default;
      this._key = new KeyParser (key_buffer);
      this._value = new ValueParser (value_buffer);
      this._fields = new FieldsBuilder ();
      this._field = StandardField.None;
      this._phase = ParserPhase.Opening;
      this._status = ParserStatus.NeedMore;
      this._error = ReadSliceError.None;
      this._opening_dashes = 0;
      this._line_dashes = 0;
      this._body_start = 0;
      this._content_end = 0;
    }

    public readonly ParserStatus Status => this._status;

    public void Feed (ReadOnlySpan<byte> bytes) {
      for (int index = 0;
        index < bytes.Length && this._status is ParserStatus.NeedMore;
        index++) {
        this.ProcessByte (bytes[index]);

        if (this._status is ParserStatus.NeedMore) {
          this._tracker.Advance ();
        }
      }
    }

    public void Finish () {
      if (this._status is not ParserStatus.NeedMore) {
        return;
      }

      if (this._decoder.IsPending) {
        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      }

      if (this._phase is ParserPhase.AfterFence) {
        if (!this._fields.TryValidateRequired (out var error)) {
          this.Fail (error);
          return;
        }

        this.CloseFrontMatter ();
        return;
      }

      this.Fail (ReadSliceError.FrontMatterMissing);
    }

    public SliceFrontMatterLayout ToLayout () {
      if (this._status is not ParserStatus.Closed) {
        return new SliceFrontMatterLayout (
          this._status is ParserStatus.Error
            ? this._error
            : ReadSliceError.FrontMatterMissing
        );
      }

      return this._fields.ToLayout (
        this._body_start, this._content_end
      );
    }

    private static StandardField ClassifyKey (KeyParser key) {
      if (!key.TryGetKey (out ReadOnlySpan<byte> text)) {
        return StandardField.None;
      }

      if (text.SequenceEqual (IdentityKeyText)) {
        return StandardField.Identity;
      }

      if (text.SequenceEqual (CreatedKeyText)) {
        return StandardField.Created;
      }

      if (text.SequenceEqual (AppendKeyText)) {
        return StandardField.Append;
      }

      if (text.SequenceEqual (ArchivedKeyText)) {
        return StandardField.Archived;
      }

      return StandardField.None;
    }

    private static bool IsTimestampByte (
      ReadOnlySpan<byte> prefix, byte value
    ) => prefix.Length switch {
      0 or 1 or 2 or 3 => value is >= (byte)'0' and <= (byte)'9',
      4 or 7 => value is (byte)'-',
      5 => value is (byte)'0' or (byte)'1',
      6 => value is >= (byte)'0' and <= (byte)'9'
        && ((((prefix[5] - (byte)'0') * 10) + (value - (byte)'0'))
          is >= 1 and <= 12),
      8 => value is >= (byte)'0' and <= (byte)'3',
      9 => value is >= (byte)'0' and <= (byte)'9'
        && ((((prefix[8] - (byte)'0') * 10) + (value - (byte)'0'))
          is >= 1 and <= 31),
      10 => value is (byte)'T',
      11 => value is >= (byte)'0' and <= (byte)'2',
      12 => value is >= (byte)'0' and <= (byte)'9'
        && (((prefix[11] - (byte)'0') * 10) + (value - (byte)'0'))
          <= 23,
      13 or 16 => value is (byte)':',
      14 or 17 => value is >= (byte)'0' and <= (byte)'5',
      15 or 18 => value is >= (byte)'0' and <= (byte)'9',
      19 => value is (byte)'Z',
      _ => false,
    };

    private static bool TryParseTimestamp (
      ReadOnlySpan<byte> text, out DateTime value
    ) {
      value = default;

      if (text.Length is not MaxTimestampLength) {
        return false;
      }

      int year = ((text[0] - (byte)'0') * 1000)
        + ((text[1] - (byte)'0') * 100)
        + ((text[2] - (byte)'0') * 10)
        + (text[3] - (byte)'0');
      int month = ((text[5] - (byte)'0') * 10)
        + (text[6] - (byte)'0');
      int day = ((text[8] - (byte)'0') * 10)
        + (text[9] - (byte)'0');
      int hour = ((text[11] - (byte)'0') * 10)
        + (text[12] - (byte)'0');
      int minute = ((text[14] - (byte)'0') * 10)
        + (text[15] - (byte)'0');
      int second = ((text[17] - (byte)'0') * 10)
        + (text[18] - (byte)'0');

      if (year is < 1 or > 9999
        || month is < 1 or > 12
        || hour > 23
        || minute > 59
        || second > 59) {
        return false;
      }

      if (day < 1 || day > DateTime.DaysInMonth (year, month)) {
        return false;
      }

      value = new DateTime (
        year, month, day, hour, minute, second, DateTimeKind.Utc
      );
      return true;
    }

    private static bool IsPrefix (
      ReadOnlySpan<byte> text, ReadOnlySpan<byte> candidate
    ) => text.Length <= candidate.Length
      && text.SequenceEqual (candidate[..text.Length]);

    private static bool IsAppendPrefix (ReadOnlySpan<byte> text)
      => IsPrefix (text, "None"u8)
        || IsPrefix (text, "divider"u8)
        || IsPrefix (text, "timestamp"u8);

    private static ReadSliceError InvalidFieldError (
      StandardField field
    ) => field switch {
      StandardField.Identity => ReadSliceError.IdentityInvalid,
      StandardField.Created or StandardField.Archived
        => ReadSliceError.TimestampInvalid,
      StandardField.Append => ReadSliceError.AppendInvalid,
      _ => ReadSliceError.FrontMatterMalformed,
    };

    private static ReadSliceError ValidatePartialField (
      StandardField field, ValueParser value
    ) {
      if (field is StandardField.None) {
        return ReadSliceError.None;
      }

      if (value.IsOverflowed) {
        return InvalidFieldError (field);
      }

      ReadOnlySpan<byte> text = value.Value;

      switch (field) {
        case StandardField.Identity:
          for (int index = 0; index < text.Length; index++) {
            byte current = text[index];

            if (current is not ((>= (byte)'a' and <= (byte)'z')
              or (byte)'-' or (byte)'.')) {
              return ReadSliceError.IdentityInvalid;
            }

            if (current is (byte)'.' && index > 0
              && text[index - 1] is (byte)'.') {
              return ReadSliceError.IdentityInvalid;
            }
          }

          return ReadSliceError.None;
        case StandardField.Created or StandardField.Archived:
          if (text.Length > MaxTimestampLength) {
            return ReadSliceError.TimestampInvalid;
          }

          for (int index = 0; index < text.Length; index++) {
            if (!IsTimestampByte (text[..index], text[index])) {
              return ReadSliceError.TimestampInvalid;
            }
          }

          if (text.Length is MaxTimestampLength
            && !TryParseTimestamp (text, out _)) {
            return ReadSliceError.TimestampInvalid;
          }

          return ReadSliceError.None;
        case StandardField.Append:
          if (text.Length > MaxAppendLength
            || !IsAppendPrefix (text)) {
            return ReadSliceError.AppendInvalid;
          }

          return ReadSliceError.None;
        default:
          return ReadSliceError.FrontMatterMalformed;
      }
    }

    private static FieldValue FinishField (
      StandardField field, ValueParser value
    ) => field switch {
      StandardField.Identity => FinishIdentity (value),
      StandardField.Created => FinishTimestamp (value, is_archived: false),
      StandardField.Archived => FinishTimestamp (value, is_archived: true),
      StandardField.Append => FinishAppend (value),
      _ => FieldValue.Failed (ReadSliceError.FrontMatterMalformed),
    };

    private static FieldValue FinishIdentity (ValueParser value) {
      ReadOnlySpan<byte> text = value.Value;

      if (value.IsOverflowed) {
        return FieldValue.Failed (ReadSliceError.IdentityInvalid);
      }

      if (text.IsEmpty) {
        return FieldValue.Failed (ReadSliceError.FrontMatterMissing);
      }

      if (text.Length is 1 && text[0] is (byte)'.') {
        return FieldValue.Failed (ReadSliceError.IdentityInvalid);
      }

      for (int index = 0; index < text.Length; index++) {
        byte current = text[index];

        if (current is not ((>= (byte)'a' and <= (byte)'z')
          or (byte)'-' or (byte)'.')) {
          return FieldValue.Failed (ReadSliceError.IdentityInvalid);
        }

        if (current is (byte)'.' && index > 0
          && text[index - 1] is (byte)'.') {
          return FieldValue.Failed (ReadSliceError.IdentityInvalid);
        }
      }

      return FieldValue.FromIdentity (
        Encoding.ASCII.GetString (text)
      );
    }

    private static FieldValue FinishTimestamp (
      ValueParser value, bool is_archived
    ) {
      ReadOnlySpan<byte> text = value.Value;

      if (value.IsOverflowed) {
        return FieldValue.Failed (ReadSliceError.TimestampInvalid);
      }

      if (text.IsEmpty) {
        return FieldValue.Failed (
          is_archived
            ? ReadSliceError.ArchivedEmpty
            : ReadSliceError.FrontMatterMissing
        );
      }

      if (text.Length is not MaxTimestampLength) {
        return FieldValue.Failed (ReadSliceError.TimestampInvalid);
      }

      for (int index = 0; index < MaxTimestampLength; index++) {
        if (!IsTimestampByte (text[..index], text[index])) {
          return FieldValue.Failed (ReadSliceError.TimestampInvalid);
        }
      }

      if (!TryParseTimestamp (text, out DateTime timestamp)) {
        return FieldValue.Failed (ReadSliceError.TimestampInvalid);
      }

      return FieldValue.FromTimestamp (timestamp);
    }

    private static FieldValue FinishAppend (ValueParser value) {
      if (value.IsOverflowed) {
        return FieldValue.Failed (ReadSliceError.AppendInvalid);
      }

      return SliceAppendText.TryParse (value.Value, out SliceAppend append)
        ? FieldValue.FromAppend (append)
        : FieldValue.Failed (ReadSliceError.AppendInvalid);
    }

    private void ProcessByte (byte value) {
      if (this._phase is ParserPhase.Opening) {
        this.ProcessOpening (value);
        return;
      }

      if (this._phase is ParserPhase.AfterFence) {
        this.ProcessAfterFence (value);
        return;
      }

      if (this._phase is ParserPhase.LineStart) {
        this._tracker.BeginLine ();

        if (value is (byte)'-') {
          this._line_dashes++;

          if (this._line_dashes is 3) {
            this._phase = ParserPhase.AfterFence;
          }

          return;
        }

        this._phase = ParserPhase.Key;
        int dashes = this._line_dashes;

        this._line_dashes = 0;

        for (int index = 0; index < dashes; index++) {
          this.ProcessKeyUnit ((int)'-');

          if (this._status is not ParserStatus.NeedMore) {
            return;
          }
        }
      }

      this.ProcessLineByte (value);
    }

    private void ProcessOpening (byte value) {
      if (this._opening_dashes < 3) {
        if (value is (byte)'-') {
          this._opening_dashes++;
          return;
        }

        this.Fail (ClassifyOpening (value));
        return;
      }

      if (value is (byte)'\n') {
        this._tracker.StartNewLine ();
        this._key.Reset ();
        this._phase = ParserPhase.LineStart;
        return;
      }

      this.Fail (ClassifyOpening (value));
    }

    private void ProcessAfterFence (byte value) {
      if (value is (byte)'\n') {
        if (!this._fields.TryValidateRequired (out var error)) {
          this.Fail (error);
          return;
        }

        this.CloseFrontMatter ();
        return;
      }

      this.Fail (ReadSliceError.FrontMatterMalformed);
    }

    private void ProcessLineByte (byte value) {
      switch (this._decoder.Feed (value, out int codepoint)) {
        case Utf8FeedStatus.Ascii:
          if (value is (byte)'\r') {
            this.Fail (ReadSliceError.FrontMatterMalformed);
            return;
          }

          this.DispatchUnit (value);
          return;
        case Utf8FeedStatus.Codepoint:
          this.DispatchUnit (codepoint);
          return;
        case Utf8FeedStatus.NeedMore:
          return;
        default:
          this.Fail (ReadSliceError.FrontMatterMalformed);
          return;
      }
    }

    private void DispatchUnit (int unit) {
      if (this._phase is ParserPhase.Key) {
        this.ProcessKeyUnit (unit);
        return;
      }

      if (this._phase is ParserPhase.Value) {
        this.ProcessValueUnit (unit);
        return;
      }

      this.Fail (ReadSliceError.FrontMatterMalformed);
    }

    private void ProcessKeyUnit (int unit) {
      switch (this._key.Feed (unit)) {
        case KeyFeedOutcome.Continue:
          return;
        case KeyFeedOutcome.Complete:
          StandardField field = ClassifyKey (this._key);

          if (!this._fields.TrySelectField (field, out var select_error)) {
            this.Fail (select_error);
            return;
          }

          this._field = field;
          this._value.Reset ();
          this._phase = ParserPhase.Value;
          this.ProcessValueUnit (unit);
          return;
        case KeyFeedOutcome.BlankLine:
          this.EndLine ();
          return;
        default:
          this.Fail (ReadSliceError.FrontMatterMalformed);
          return;
      }
    }

    private void ProcessValueUnit (int unit) {
      if (!this._value.Feed (unit)) {
        ReadSliceError partial_error = ValidatePartialField (
          this._field, this._value
        );

        if (partial_error is not ReadSliceError.None) {
          this.Fail (partial_error);
        }

        return;
      }

      if (this._field is not StandardField.None) {
        var field_value = FinishField (this._field, this._value);

        if (field_value.Error is not ReadSliceError.None) {
          this.Fail (field_value.Error);
          return;
        }

        this._fields.SetValue (
          this._field,
          field_value,
          this._tracker.LineRange (this._tracker.Position + 1)
        );
      }

      this.EndLine ();
    }

    private void EndLine () {
      this._tracker.StartNewLine ();
      this._key.Reset ();
      this._value.Reset ();
      this._field = StandardField.None;
      this._line_dashes = 0;
      this._phase = ParserPhase.LineStart;
    }

    private void CloseFrontMatter () {
      this._body_start = this._tracker.Position;
      this._content_end = this._tracker.LineStart;
      this._status = ParserStatus.Closed;
    }

    private void Fail (ReadSliceError error) {
      this._error = error;
      this._status = ParserStatus.Error;
    }

    private static ReadSliceError ClassifyOpening (byte value)
      => value is (byte)'\r' || Utf8Decoder.IsInvalidLead (value)
        ? ReadSliceError.FrontMatterMalformed
        : ReadSliceError.FrontMatterMissing;
  }
}
