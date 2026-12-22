// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;

using Omm.Slices;

namespace Omm.Format;

public static partial class SliceFrontMatter {
  private const int MaxTimestampLength = 20;
  private const int MaxAppendLength = 9;

  private const uint IdentityBit = 1u << 0;
  private const uint CreatedBit = 1u << 1;
  private const uint AppendBit = 1u << 2;
  private const uint ArchivedBit = 1u << 3;
  private const uint StandardKeyMask
    = IdentityBit | CreatedBit | AppendBit | ArchivedBit;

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

  private enum Utf8FeedStatus : byte {
    Ascii = 0,
    Codepoint = 1,
    NeedMore = 2,
    Invalid = 3,
  }

  private enum KeyFeedOutcome : byte {
    Continue = 0,
    Complete = 1,
    BlankLine = 2,
    Malformed = 3,
  }

  private struct Utf8Decoder {
    private int _expected;
    private int _min;
    private int _max;
    private int _codepoint;

    public readonly bool IsPending => this._expected > 0;

    public static bool IsInvalidLead (byte value)
      => value is >= 0x80 and (<= 0xC1 or >= 0xF5);

    public Utf8FeedStatus Feed (byte value, out int codepoint) {
      codepoint = 0;

      if (this._expected > 0) {
        if (value < this._min || value > this._max) {
          return Utf8FeedStatus.Invalid;
        }

        this._codepoint = (this._codepoint << 6) | (value & 0x3F);
        this._expected--;
        this._min = 0x80;
        this._max = 0xBF;

        if (this._expected > 0) {
          return Utf8FeedStatus.NeedMore;
        }

        codepoint = this._codepoint;
        return Utf8FeedStatus.Codepoint;
      }

      if (value < 0x80) {
        codepoint = value;
        return Utf8FeedStatus.Ascii;
      }

      if (value is >= 0xC2 and <= 0xDF) {
        this._expected = 1;
        this._codepoint = value & 0x1F;
        this._min = 0x80;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;
      }

      if (value is 0xE0) {
        this._expected = 2;
        this._codepoint = value & 0x0F;
        this._min = 0xA0;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;
      }

      if (value is (>= 0xE1 and <= 0xEC) or 0xEE or 0xEF) {
        this._expected = 2;
        this._codepoint = value & 0x0F;
        this._min = 0x80;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;
      }

      if (value is 0xED) {
        this._expected = 2;
        this._codepoint = value & 0x0F;
        this._min = 0x80;
        this._max = 0x9F;
        return Utf8FeedStatus.NeedMore;
      }

      if (value is 0xF0) {
        this._expected = 3;
        this._codepoint = value & 0x07;
        this._min = 0x90;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;
      }

      if (value is >= 0xF1 and <= 0xF3) {
        this._expected = 3;
        this._codepoint = value & 0x07;
        this._min = 0x80;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;
      }

      if (value is 0xF4) {
        this._expected = 3;
        this._codepoint = value & 0x07;
        this._min = 0x80;
        this._max = 0x8F;
        return Utf8FeedStatus.NeedMore;
      }

      return Utf8FeedStatus.Invalid;
    }
  }

  private struct LineTracker {
    private bool _at_line_start;

    public int Position { get; private set; }

    public int LineStart { get; private set; }

    public int BodyStart { get; private set; }

    public int ContentEnd { get; private set; }

    public int LeadingDashes { get; private set; }

    public void Advance () => this.Position++;

    public void StartNewLine () {
      this._at_line_start = true;
      this.LeadingDashes = 0;
    }

    public void BeginLine () {
      if (this._at_line_start) {
        this.LineStart = this.Position;
        this._at_line_start = false;
      }
    }

    public void CountLeadingDash () => this.LeadingDashes++;

    public int TakeLeadingDashes () {
      int count = this.LeadingDashes;

      this.LeadingDashes = 0;
      return count;
    }

    public void CloseFrontMatter () {
      this.BodyStart = this.Position;
      this.ContentEnd = this.LineStart;
    }

    public readonly SliceFrontMatterLineRange LineRange (int endExclusive)
      => new (this.LineStart, endExclusive);
  }

  private struct KeyParser {
    private int _length;
    private int _first;
    private int _previous;
    private int _pending_spaces;
    private bool _pending_colon;
    private uint _candidates;

    public StandardField Field { get; private set; }

    public void Reset () {
      this._length = 0;
      this._first = 0;
      this._previous = 0;
      this._pending_spaces = 0;
      this._pending_colon = false;
      this._candidates = StandardKeyMask;
      this.Field = StandardField.None;
    }

    public KeyFeedOutcome Feed (int unit) {
      if (this._pending_colon) {
        if (unit is ' ' or '\n') {
          this._pending_colon = false;
          this._pending_spaces = 0;
          return this.FinalizeKey ()
            ? KeyFeedOutcome.Complete
            : KeyFeedOutcome.Malformed;
        }

        if (!this.CommitPendingColon ()) {
          return KeyFeedOutcome.Malformed;
        }

        this._pending_colon = false;
      }

      if (unit is ':') {
        this._pending_colon = true;
        return KeyFeedOutcome.Continue;
      }

      if (unit is '\n') {
        return this._length is 0
          ? KeyFeedOutcome.BlankLine
          : KeyFeedOutcome.Malformed;
      }

      if (unit is ' ') {
        if (this._length > 0) {
          this._pending_spaces++;
        }

        return KeyFeedOutcome.Continue;
      }

      if (unit is < 0x20 or 0x7F) {
        return KeyFeedOutcome.Malformed;
      }

      return this.AppendKeyUnit (unit)
        ? KeyFeedOutcome.Continue
        : KeyFeedOutcome.Malformed;
    }

    private static bool IsIndicator (int unit) => unit switch {
      '-' or '?' or ':' or ',' or '[' or ']' or '{' or '}' or '#'
        or '&' or '*' or '!' or '|' or '>' or '\'' or '"' or '%' or '@'
        or '`' => true,
      _ => false,
    };

    private static bool IsControlUnit (int unit)
      => unit < 0x80
        ? unit is < 0x20 or 0x7F
        : Rune.IsControl (new Rune (unit));

    private static bool IsWhiteSpaceUnit (int unit)
      => unit < 0x80
        ? unit is ' ' or '\t' or '\n' or '\v' or '\f' or '\r'
        : Rune.IsWhiteSpace (new Rune (unit));

    private static bool MatchesKey (
      ReadOnlySpan<byte> key, int index, int unit
    ) => index < key.Length && unit == key[index];

    private static uint FilterKeyCandidates (
      uint candidates, int index, int unit) {
      uint result = 0;

      if ((candidates & IdentityBit) != 0
        && MatchesKey (IdentityKeyText, index, unit)) {
        result |= IdentityBit;
      }

      if ((candidates & CreatedBit) != 0
        && MatchesKey (CreatedKeyText, index, unit)) {
        result |= CreatedBit;
      }

      if ((candidates & AppendBit) != 0
        && MatchesKey (AppendKeyText, index, unit)) {
        result |= AppendBit;
      }

      if ((candidates & ArchivedBit) != 0
        && MatchesKey (ArchivedKeyText, index, unit)) {
        result |= ArchivedBit;
      }

      return result;
    }

    private static StandardField GetFieldKind (
      uint candidates, int length) {
      if (length == IdentityKeyText.Length
        && (candidates & IdentityBit) != 0) {
        return StandardField.Identity;
      }

      if (length == CreatedKeyText.Length
        && (candidates & CreatedBit) != 0) {
        return StandardField.Created;
      }

      if (length == AppendKeyText.Length
        && (candidates & AppendBit) != 0) {
        return StandardField.Append;
      }

      if (length == ArchivedKeyText.Length
        && (candidates & ArchivedBit) != 0) {
        return StandardField.Archived;
      }

      return StandardField.None;
    }

    private bool FinalizeKey () {
      if (this._length is 0) {
        return false;
      }

      this.Field = GetFieldKind (this._candidates, this._length);
      return true;
    }

    private bool CommitPendingColon () {
      if (!this.FlushPendingSpaces ()) {
        return false;
      }

      return this.AppendKeyScalar (':');
    }

    private bool AppendKeyUnit (int unit) {
      if (!this.FlushPendingSpaces ()) {
        return false;
      }

      return this.AppendKeyScalar (unit);
    }

    private bool FlushPendingSpaces () {
      if (this._pending_spaces is 0) {
        return true;
      }

      int count = this._pending_spaces;

      this._pending_spaces = 0;

      for (int index = 0; index < count; index++) {
        if (!this.AppendKeyScalar (' ')) {
          return false;
        }
      }

      return true;
    }

    private bool AppendKeyScalar (int unit) {
      if (this._length is 0
        && unit is not ('-' or '?' or ':')
        && IsIndicator (unit)) {
        return false;
      }

      if (this._length is 1
        && (this._first is '-' or '?' or ':')
        && (unit is ' ' || IsWhiteSpaceUnit (unit)
          || IsControlUnit (unit))) {
        return false;
      }

      if (IsControlUnit (unit)
        || unit is ',' or '[' or ']' or '{' or '}'
        || (unit is not ' ' && IsWhiteSpaceUnit (unit))
        || (unit is '#' && this._length > 0 && this._previous is ' ')) {
        return false;
      }

      this._candidates = FilterKeyCandidates (
        this._candidates, this._length, unit
      );
      this._length++;

      if (this._length is 1) {
        this._first = unit;
      }

      this._previous = unit;
      return true;
    }
  }

  private readonly struct FieldValue {
    private FieldValue (
      string? identity,
      DateTime timestamp,
      SliceAppend? append,
      ReadSliceError error
    ) {
      this.Identity = identity;
      this.Timestamp = timestamp;
      this.Append = append;
      this.Error = error;
    }

    public string? Identity { get; }

    public DateTime Timestamp { get; }

    public SliceAppend? Append { get; }

    public ReadSliceError Error { get; }

    public static FieldValue FromIdentity (string identity)
      => new (identity, default, null, ReadSliceError.None);

    public static FieldValue FromTimestamp (DateTime timestamp)
      => new (null, timestamp, null, ReadSliceError.None);

    public static FieldValue FromAppend (SliceAppend append)
      => new (null, default, append, ReadSliceError.None);

    public static FieldValue Failed (ReadSliceError error)
      => new (null, default, null, error);
  }

  private ref struct ValueParser {
    private readonly Span<byte> _buffer;
    private StandardField _field;
    private int _length;
    private int _pending_spaces;
    private DateTime _timestamp;

    public ValueParser (Span<byte> buffer) {
      this._buffer = buffer;
      this._field = StandardField.None;
      this._length = 0;
      this._pending_spaces = 0;
      this._timestamp = default;
      this.Error = ReadSliceError.None;
    }

    public StandardField Field => this._field;

    public ReadSliceError Error { get; private set; }

    public void Reset (StandardField field) {
      this._field = field;
      this._length = 0;
      this._pending_spaces = 0;
      this._timestamp = default;
      this.Error = ReadSliceError.None;
    }

    public bool Feed (int unit, out bool lineEnd) {
      lineEnd = false;

      if (unit is '\n') {
        lineEnd = true;
        return true;
      }

      if (this._field is StandardField.None) {
        return true;
      }

      if (unit is ' ') {
        if (this._length > 0) {
          this._pending_spaces++;
        }

        return true;
      }

      if (unit >= 0x80) {
        return this.Fail (this.InvalidError ());
      }

      if (this._pending_spaces > 0) {
        int count = this._pending_spaces;

        this._pending_spaces = 0;

        for (int index = 0; index < count; index++) {
          if (!this.AppendByte ((byte)' ')) {
            return false;
          }
        }
      }

      return this.AppendByte ((byte)unit);
    }

    public FieldValue Finish () => this._field switch {
      StandardField.Identity => this.FinishIdentity (),
      StandardField.Created => this.FinishTimestamp (false),
      StandardField.Archived => this.FinishTimestamp (true),
      StandardField.Append => this.FinishAppend (),
      _ => FieldValue.Failed (ReadSliceError.FrontMatterMalformed),
    };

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

    private static bool TryMapAppend (
      ReadOnlySpan<byte> text, out SliceAppend append
    ) {
      if (text.SequenceEqual ("None"u8)) {
        append = SliceAppend.None;
        return true;
      }

      if (text.SequenceEqual ("divider"u8)) {
        append = SliceAppend.Divider;
        return true;
      }

      if (text.SequenceEqual ("timestamp"u8)) {
        append = SliceAppend.Timestamp;
        return true;
      }

      append = default;
      return false;
    }

    private ReadSliceError InvalidError () => this._field switch {
      StandardField.Identity => ReadSliceError.IdentityInvalid,
      StandardField.Created or StandardField.Archived
        => ReadSliceError.TimestampInvalid,
      StandardField.Append => ReadSliceError.AppendInvalid,
      _ => ReadSliceError.FrontMatterMalformed,
    };

    private bool Fail (ReadSliceError error) {
      this.Error = error;
      return false;
    }

    private bool AppendByte (byte value) => this._field switch {
      StandardField.Identity => this.AppendIdentityByte (value),
      StandardField.Created or StandardField.Archived
        => this.AppendTimestampByte (value),
      StandardField.Append => this.AppendAppendByte (value),
      _ => true,
    };

    private bool AppendIdentityByte (byte value) {
      if (this._length >= MaxIdentityLength) {
        return this.Fail (ReadSliceError.IdentityInvalid);
      }

      if (value is not ((>= (byte)'a' and <= (byte)'z')
        or (byte)'-' or (byte)'.')) {
        return this.Fail (ReadSliceError.IdentityInvalid);
      }

      if (value is (byte)'.' && this._length > 0
        && this._buffer[this._length - 1] is (byte)'.') {
        return this.Fail (ReadSliceError.IdentityInvalid);
      }

      this._buffer[this._length++] = value;
      return true;
    }

    private bool AppendTimestampByte (byte value) {
      if (this._length >= MaxTimestampLength) {
        return this.Fail (ReadSliceError.TimestampInvalid);
      }

      if (!IsTimestampByte (this._buffer[..this._length], value)) {
        return this.Fail (ReadSliceError.TimestampInvalid);
      }

      this._buffer[this._length++] = value;

      if (this._length is MaxTimestampLength
        && !TryParseTimestamp (
          this._buffer[..MaxTimestampLength], out this._timestamp
        )) {
        return this.Fail (ReadSliceError.TimestampInvalid);
      }

      return true;
    }

    private bool AppendAppendByte (byte value) {
      if (this._length >= MaxAppendLength) {
        return this.Fail (ReadSliceError.AppendInvalid);
      }

      this._buffer[this._length] = value;
      this._length++;

      if (!IsAppendPrefix (this._buffer[..this._length])) {
        return this.Fail (ReadSliceError.AppendInvalid);
      }

      return true;
    }

    private FieldValue FinishIdentity () {
      if (this._length is 0) {
        return FieldValue.Failed (ReadSliceError.FrontMatterMissing);
      }

      if (this._length is 1 && this._buffer[0] is (byte)'.') {
        return FieldValue.Failed (ReadSliceError.IdentityInvalid);
      }

      return FieldValue.FromIdentity (
        Encoding.ASCII.GetString (this._buffer[..this._length])
      );
    }

    private FieldValue FinishTimestamp (bool isArchived) {
      if (this._length is 0) {
        return FieldValue.Failed (
          isArchived
            ? ReadSliceError.ArchivedEmpty
            : ReadSliceError.FrontMatterMissing
        );
      }

      if (this._length is not MaxTimestampLength) {
        return FieldValue.Failed (ReadSliceError.TimestampInvalid);
      }

      return FieldValue.FromTimestamp (this._timestamp);
    }

    private FieldValue FinishAppend () => TryMapAppend (
      this._buffer[..this._length], out SliceAppend append
    )
      ? FieldValue.FromAppend (append)
      : FieldValue.Failed (ReadSliceError.AppendInvalid);
  }

  private struct FieldsBuilder {
    private uint _seen;
    private string _identity;
    private DateTime _created;
    private bool _has_created;
    private SliceAppend? _append;
    private DateTime? _archived;
    private SliceFrontMatterLineRange _identity_line;
    private SliceFrontMatterLineRange _created_line;
    private SliceFrontMatterLineRange _append_line;
    private SliceFrontMatterLineRange _archived_line;

    public FieldsBuilder () {
      this._seen = 0;
      this._identity = "";
      this._created = default;
      this._has_created = false;
      this._append = null;
      this._archived = null;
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
      SliceFrontMatterLineRange line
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
      int bodyStart, int contentEnd
    ) => new (
      new SliceFrontMatterFields (
        this._identity, this._created, this._append, this._archived
      ),
      bodyStart,
      contentEnd,
      ReadSliceError.None,
      this._identity_line,
      this._created_line,
      this._append_line,
      this._archived_line
    );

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
    private ParserPhase _phase;
    private ParserStatus _status;
    private ReadSliceError _error;
    private int _opening_dashes;

    public Parser (Span<byte> valueBuffer) {
      this._decoder = default;
      this._tracker = default;
      this._key = default;
      this._value = new ValueParser (valueBuffer);
      this._fields = new FieldsBuilder ();
      this._phase = ParserPhase.Opening;
      this._status = ParserStatus.NeedMore;
      this._error = ReadSliceError.None;
      this._opening_dashes = 0;
      this._key.Reset ();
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

        this._tracker.CloseFrontMatter ();
        this._status = ParserStatus.Closed;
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
        this._tracker.BodyStart, this._tracker.ContentEnd
      );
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
          this._tracker.CountLeadingDash ();

          if (this._tracker.LeadingDashes is 3) {
            this._phase = ParserPhase.AfterFence;
          }

          return;
        }

        this._phase = ParserPhase.Key;
        int dashes = this._tracker.TakeLeadingDashes ();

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

        this._tracker.CloseFrontMatter ();
        this._status = ParserStatus.Closed;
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
          if (!this._fields.TrySelectField (
            this._key.Field, out var selectError
          )) {
            this.Fail (selectError);
            return;
          }

          this._value.Reset (this._key.Field);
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
      if (!this._value.Feed (unit, out bool lineEnd)) {
        this.Fail (this._value.Error);
        return;
      }

      if (!lineEnd) {
        return;
      }

      if (this._value.Field is not StandardField.None) {
        var fieldValue = this._value.Finish ();

        if (fieldValue.Error is not ReadSliceError.None) {
          this.Fail (fieldValue.Error);
          return;
        }

        this._fields.SetValue (
          this._value.Field,
          fieldValue,
          this._tracker.LineRange (this._tracker.Position + 1)
        );
      }

      this.EndLine ();
    }

    private void EndLine () {
      this._tracker.StartNewLine ();
      this._key.Reset ();
      this._value.Reset (StandardField.None);
      this._phase = ParserPhase.LineStart;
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
