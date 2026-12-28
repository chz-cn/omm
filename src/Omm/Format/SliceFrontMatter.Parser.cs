// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Text;

using Microsoft.Win32.SafeHandles;

using Omm.Slices;
using Omm.Yaml;

namespace Omm.Format;

public static partial class SliceFrontMatter {
  private const int MaxKeyLength = 8;

  private static SliceFrontMatterLayout ReadFrontMatter (
    SafeFileHandle handle,
    Span<byte> buffer
  ) {
    Span<byte> key_buffer = stackalloc byte[MaxKeyLength];
    Span<byte> value_buffer = stackalloc byte[
      SliceFrontMatterFields.MaxIdentityLength
    ];
    Parser parser = new (key_buffer, value_buffer);
    long offset = 0;

    while (parser.Status is ParserStatus.NeedMore) {
      int read = RandomAccess.Read (handle, buffer, offset);

      if (read is 0) {
        break;
      }

      offset += read;
      parser.Feed (buffer[..read]);
    }

    if (parser.Status is ParserStatus.NeedMore) {
      parser.Finish ();
    }

    return parser.ToLayout ();
  }
}

file enum ParserPhase : byte {
  Opening = 0,
  LineStart = 1,
  AfterFence = 2,
  Key = 3,
  Value = 4,
}

file enum StandardField : byte {
  Identity = 1,
  Created = 2,
  Append = 3,
  Archived = 4,
}

file enum ParserStatus : byte {
  NeedMore = 0,
  Closed = 1,
  Error = 2,
}

file struct FieldsBuilder {
  private const uint IdentityBit = 1u << 0;
  private const uint CreatedBit = 1u << 1;
  private const uint AppendBit = 1u << 2;
  private const uint ArchivedBit = 1u << 3;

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
    this._append = default;
    this._archived = default;
    this._identity_line = default;
    this._created_line = default;
    this._append_line = default;
    this._archived_line = default;
  }

  public bool TrySelectField (StandardField field, out ReadSliceError error) {
    error = ReadSliceError.None;
    uint bit = GetFieldBit (field);

    if (bit is 0) {
      return true;
    }

    if ((this._seen & bit) != 0) {
      error = ReadSliceError.DuplicateField;
      return false;
    }

    bool conflicts_with_append = field is StandardField.Append
      && (this._seen & ArchivedBit) != 0;
    bool conflicts_with_archived = field is StandardField.Archived
      && (this._seen & AppendBit) != 0;

    if (conflicts_with_append || conflicts_with_archived) {
      error = ReadSliceError.ArchivedAppendPresent;
      return false;
    }

    this._seen |= bit;
    return true;
  }

  public void SetIdentity (string identity, LineRange line) {
    this._identity = identity;
    this._identity_line = line;
  }

  public void SetCreated (DateTime created, LineRange line) {
    this._created = created;
    this._has_created = true;
    this._created_line = line;
  }

  public void SetAppend (SliceAppend append, LineRange line) {
    this._append = append;
    this._append_line = line;
  }

  public void SetArchived (DateTime archived, LineRange line) {
    this._archived = archived;
    this._archived_line = line;
  }

  public readonly bool TryValidateRequired (out ReadSliceError error) {
    if (this._identity.Length is 0 || !this._has_created) {
      error = ReadSliceError.FrontMatterMissing;
      return false;
    }

    error = ReadSliceError.None;
    return true;
  }

  public SliceFrontMatterLayout ToLayout (
    uint body_start,
    uint content_end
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

file ref struct Parser {
  public static ReadOnlySpan<byte> IdentityKeyText => "identity"u8;

  public static ReadOnlySpan<byte> CreatedKeyText => "created"u8;

  public static ReadOnlySpan<byte> AppendKeyText => "append"u8;

  public static ReadOnlySpan<byte> ArchivedKeyText => "archived"u8;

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
    this._field = default;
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
    for (int index = 0; index < bytes.Length; index += 1) {
      if (this._status is not ParserStatus.NeedMore) {
        break;
      }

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

  public SliceFrontMatterLayout ToLayout ()
    => this._status switch {
      ParserStatus.Closed => this._fields.ToLayout (
        this._body_start,
        this._content_end
      ),
      ParserStatus.Error => new SliceFrontMatterLayout (this._error),
      ParserStatus.NeedMore =>
        new SliceFrontMatterLayout (ReadSliceError.FrontMatterMissing),
      _ => new SliceFrontMatterLayout ((ReadSliceError)(-1)),
    };

  private static StandardField ClassifyKey (KeyParser key)
    => key.TryGetKey (out var text) switch {
      false => default,
      true => text.Length switch {
        6 when text.SequenceEqual (AppendKeyText) => StandardField.Append,
        7 when text.SequenceEqual (CreatedKeyText) => StandardField.Created,
        8 when text.SequenceEqual (IdentityKeyText) => StandardField.Identity,
        8 when text.SequenceEqual (ArchivedKeyText) => StandardField.Archived,
        _ => default,
      },
    };

  private static ReadSliceError InvalidFieldError (
    StandardField field
  ) => field switch {
    StandardField.Identity => ReadSliceError.IdentityInvalid,
    StandardField.Created or StandardField.Archived
      => ReadSliceError.TimestampInvalid,
    StandardField.Append => ReadSliceError.AppendInvalid,
    _ => (ReadSliceError)(-1),
  };

  private static ReadSliceError ParseIdentity (
    ValueParser value,
    out string identity
  ) {
    identity = "";
    var text = value.Value;

    if (value.IsOverflowed) {
      return ReadSliceError.IdentityInvalid;
    }

    if (text.IsEmpty) {
      return ReadSliceError.FrontMatterMissing;
    }

    if (!SliceFrontMatterFields.IsValidIdentity (text)) {
      return ReadSliceError.IdentityInvalid;
    }

    identity = Encoding.ASCII.GetString (text);
    return ReadSliceError.None;
  }

  private static ReadSliceError ParseTimestamp (
    ValueParser value,
    bool is_archived,
    out DateTime timestamp
  ) {
    timestamp = default;
    var text = value.Value;

    if (value.IsOverflowed) {
      return ReadSliceError.TimestampInvalid;
    }

    if (text.IsEmpty) {
      return is_archived switch {
        true => ReadSliceError.ArchivedEmpty,
        false => ReadSliceError.FrontMatterMissing,
      };
    }

    timestamp = Timestamp.TryParse (text);

    return (timestamp == default) switch {
      true => ReadSliceError.TimestampInvalid,
      false => ReadSliceError.None,
    };
  }

  private static ReadSliceError ParseAppend (
    ValueParser value,
    out SliceAppend append
  ) {
    append = default;

    if (value.IsOverflowed) {
      return ReadSliceError.AppendInvalid;
    }

    append = SliceAppendText.TryParse (value.Value);

    return (append is 0) switch {
      true => ReadSliceError.AppendInvalid,
      false => ReadSliceError.None,
    };
  }

  private ReadSliceError FinishField (StandardField field) {
    var line = this._tracker.LineRange (this._tracker.Position + 1);

    switch (field) {
      case StandardField.Identity:
        var identity_error = ParseIdentity (this._value, out string identity);

        if (identity_error is ReadSliceError.None) {
          this._fields.SetIdentity (identity, line);
        }

        return identity_error;
      case StandardField.Created:
        var created_error = ParseTimestamp (
          this._value,
          is_archived: false,
          out var created
        );

        if (created_error is ReadSliceError.None) {
          this._fields.SetCreated (created, line);
        }

        return created_error;
      case StandardField.Archived:
        var archived_error = ParseTimestamp (
          this._value,
          is_archived: true,
          out var archived
        );

        if (archived_error is ReadSliceError.None) {
          this._fields.SetArchived (archived, line);
        }

        return archived_error;
      case StandardField.Append:
        var append_error = ParseAppend (this._value, out var append);

        if (append_error is ReadSliceError.None) {
          this._fields.SetAppend (append, line);
        }

        return append_error;
      default:
        return (ReadSliceError)(-1);
    }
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
        this._line_dashes += 1;

        if (this._line_dashes is 3) {
          this._phase = ParserPhase.AfterFence;
        }

        return;
      }

      this._phase = ParserPhase.Key;
      int dashes = this._line_dashes;

      this._line_dashes = 0;

      for (int index = 0; index < dashes; index += 1) {
        this.ProcessKeyUnit ('-');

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
        this._opening_dashes += 1;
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
      case Utf8FeedStatus.Invalid:
        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      default:
        this.Fail (ReadSliceError.FrontMatterMalformed);
        break;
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
        var field = ClassifyKey (this._key);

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
      case KeyFeedOutcome.Malformed:
        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      default:
        this.Fail (ReadSliceError.FrontMatterMalformed);
        break;
    }
  }

  private void ProcessValueUnit (int unit) {
    if (!this._value.Feed (unit)) {
      if (this._field is not 0 && this._value.IsOverflowed) {
        this.Fail (InvalidFieldError (this._field));
      }

      return;
    }

    if (this._field is not 0) {
      var error = this.FinishField (this._field);

      if (error is not ReadSliceError.None) {
        this.Fail (error);
        return;
      }
    }

    this.EndLine ();
  }

  private void EndLine () {
    this._tracker.StartNewLine ();
    this._key.Reset ();
    this._value.Reset ();
    this._field = default;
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
    => (value is (byte)'\r' || Utf8Decoder.IsInvalidLead (value)) switch {
      true => ReadSliceError.FrontMatterMalformed,
      false => ReadSliceError.FrontMatterMissing,
    };
}
