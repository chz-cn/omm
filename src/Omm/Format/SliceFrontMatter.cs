// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;

using Omm.Paths;
using Omm.Slices;
using Omm.Storage;

namespace Omm.Format;

public struct SliceFrontMatterFields {
  public bool HasIdentity { get; set; }

  public string? Identity { get; set; }

  public bool HasCreated { get; set; }

  public string? Created { get; set; }

  public bool HasAppend { get; set; }

  public SliceAppend Append { get; set; }

  public bool HasArchived { get; set; }

  public string? Archived { get; set; }
}

public readonly struct UnknownFieldLine {
  public UnknownFieldLine (int start, int length) {
    this.Start = start;
    this.Length = length;
  }

  public int Start { get; }

  public int Length { get; }
}

public static class SliceFrontMatter {
  private const string Fence = "---";
  private const string IdentityKey = "identity";
  private const string CreatedKey = "created";
  private const string AppendKey = "append";
  private const string ArchivedKey = "archived";
  private const int PageSize = 4096;

  private static readonly UTF8Encoding _utf8 = new (false);

  public static (
    SliceFrontMatterFields Fields, ReadSliceError Error
  ) ReadFile (string path) {
    var (fields, _, error, _) = ReadFileLayout (path, false);

    return (fields, error);
  }

  public static (
    SliceFrontMatterFields Fields,
    int BodyStart,
    ReadSliceError Error,
    List<UnknownFieldLine>? UnknownLines
  ) ReadFileLayout (string path, bool collectUnknownLines) {
    try {
      using FileStream stream = new (
        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
      );
      long length = stream.Length;

      if (length is 0) {
        return ReadFailure (ReadSliceError.FrontMatterMissing);
      }

      int pageSize = (int)Math.Min (length, PageSize);

      return ReadStream (stream, pageSize, collectUnknownLines);
    }
    catch (FileNotFoundException) {
      return ReadFailure (ClassifyMissingPath (path));
    }
    catch (DirectoryNotFoundException) {
      return ReadFailure (ClassifyMissingPath (path));
    }
    catch (PathTooLongException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (IOException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (ArgumentException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (NotSupportedException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (SecurityException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
  }

  public static (
    SliceFrontMatterFields Fields,
    int BodyStart,
    ReadSliceError Error,
    List<UnknownFieldLine>? UnknownLines
  ) ParseBytes (byte[] bytes, bool collectUnknownLines) {
    Parser parser = new (collectUnknownLines);

    parser.Feed (bytes);

    if (parser.Status is ParserStatus.NeedMore) {
      parser.Finish ();
    }

    return (
      parser.Fields,
      parser.BodyStart,
      parser.Error,
      parser.UnknownLines
    );
  }

  public static void WriteStandardFields (
    Stream destination, SliceMeta meta) {
    WriteText (destination, Fence + "\n");
    WriteText (destination, IdentityKey + ": " + meta.Identity + "\n");
    WriteText (destination, CreatedKey + ": " + meta.Created + "\n");

    if (meta.Append is SliceAppend append) {
      WriteText (
        destination,
        AppendKey + ": " + SliceAppendText.Format (append) + "\n"
      );
    }

    if (meta.Archived is string archived) {
      WriteText (destination, ArchivedKey + ": " + archived + "\n");
    }
  }

  public static void WriteClosingFence (Stream destination) {
    WriteText (destination, Fence);
  }

  public static byte[] Write (
    SliceMeta meta,
    byte[]? sourceBytes,
    List<UnknownFieldLine>? unknownLines
  ) {
    using MemoryStream stream = new ();

    WriteStandardFields (stream, meta);

    if (sourceBytes is not null && unknownLines is not null) {
      foreach (UnknownFieldLine line in unknownLines) {
        stream.Write (
          sourceBytes.AsSpan (line.Start, line.Length)
        );
        stream.WriteByte ((byte)'\n');
      }
    }

    WriteClosingFence (stream);

    return stream.ToArray ();
  }

  private static (
    SliceFrontMatterFields Fields,
    int BodyStart,
    ReadSliceError Error,
    List<UnknownFieldLine>? UnknownLines
  ) ReadFailure (ReadSliceError error)
    => (default, 0, error, null);

  private static ReadSliceError ClassifyMissingPath (string path)
    => PathRules.ClassifyNotFound (path) is PathEntryStatus.Missing
      ? ReadSliceError.SliceNotFound
      : ReadSliceError.IoFailure;

  private static (
    SliceFrontMatterFields Fields,
    int BodyStart,
    ReadSliceError Error,
    List<UnknownFieldLine>? UnknownLines
  ) ReadStream (
    Stream stream, int pageSize, bool collectUnknownLines) {
    Span<byte> buffer = stackalloc byte[pageSize];
    Parser parser = new (collectUnknownLines);

    while (parser.Status is ParserStatus.NeedMore) {
      int read = stream.Read (buffer);

      if (read is 0) {
        break;
      }

      parser.Feed (buffer[..read]);
    }

    if (parser.Status is ParserStatus.NeedMore) {
      parser.Finish ();
    }

    return parser.Status is ParserStatus.Closed
      ? (
        parser.Fields,
        parser.BodyStart,
        ReadSliceError.None,
        parser.UnknownLines
      )
      : ReadFailure (parser.Error);
  }

  private static void WriteText (Stream stream, string text) {
    int count = _utf8.GetByteCount (text);
    Span<byte> buffer = stackalloc byte[256];

    if (count <= buffer.Length) {
      int written = _utf8.GetBytes (text.AsSpan (), buffer);
      stream.Write (buffer[..written]);
      return;
    }

    byte[] bytes = _utf8.GetBytes (text);
    stream.Write (bytes, 0, bytes.Length);
  }

  private enum ParserStatus {
    NeedMore = 0,
    Closed = 1,
    Error = 2,
  }

  private enum ParserState {
    Opening = 0,
    LineStart = 1,
    AfterFence = 2,
    Key = 3,
    Value = 4,
    Done = 5,
  }

  private enum FieldKind {
    None = 0,
    Identity = 1,
    Created = 2,
    Append = 3,
    Archived = 4,
  }

  private sealed class Parser {
    private readonly StringBuilder _keyBuilder = new ();
    private readonly StringBuilder _valueBuilder = new ();
    private readonly HashSet<string> _unknownKeys
      = new (StringComparer.OrdinalIgnoreCase);
    private readonly List<UnknownFieldLine>? _unknownLines;
    private SliceFrontMatterFields _fields;
    private ParserStatus _status = ParserStatus.NeedMore;
    private ParserState _state = ParserState.Opening;
    private ReadSliceError _error;
    private int _position;
    private int _lineStart;
    private int _linePrefixCount;
    private int _openingIndex;
    private int _keyPendingSpaces;
    private int _valuePendingSpaces;
    private bool _pendingColon;
    private bool _lineIsUnknown;
    private bool _atLineStart;
    private FieldKind _currentKind;
    private int _utf8Expected;
    private int _utf8Min;
    private int _utf8Max;
    private int _utf8Codepoint;

    public Parser (bool collectUnknownLines) {
      this._unknownLines = collectUnknownLines ? [] : null;
    }

    public SliceFrontMatterFields Fields => this._fields;

    public int BodyStart { get; private set; }

    public ReadSliceError Error => this._error;

    public List<UnknownFieldLine>? UnknownLines => this._unknownLines;

    public ParserStatus Status => this._status;

    public void Feed (ReadOnlySpan<byte> bytes) {
      for (int index = 0;
        index < bytes.Length && this._status is ParserStatus.NeedMore;
        index++) {
        int position = this._position;

        this.ProcessByte (bytes[index], position);

        if (this._status is ParserStatus.NeedMore) {
          this._position++;
        }
      }
    }

    public void Finish () {
      if (this._status is not ParserStatus.NeedMore) {
        return;
      }

      if (this._utf8Expected > 0) {
        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      }

      if (this._state is ParserState.AfterFence) {
        this.BodyStart = this._position;
        this._status = ParserStatus.Closed;
        return;
      }

      this.Fail (ReadSliceError.FrontMatterMissing);
    }

    private static bool IsInvalidUtf8Lead (byte value)
      => value >= 0x80 && (value <= 0xC1 || value >= 0xF5);

    private static bool IsValidKey (StringBuilder key) {
      int length = key.Length;

      if (length is 0) {
        return false;
      }

      char first = key[0];

      if (first is '-' or '?' or ':') {
        if (length < 2) {
          return true;
        }

        char next = key[1];

        if (next == ' ' || char.IsWhiteSpace (next)
          || char.IsControl (next)) {
          return false;
        }
      } else if (IsIndicator (first)) {
        return false;
      }

      for (int index = 0; index < length; index++) {
        char value = key[index];

        if (char.IsControl (value)) {
          return false;
        }

        if (value is ',' or '[' or ']' or '{' or '}') {
          return false;
        }

        if (value != ' ' && char.IsWhiteSpace (value)) {
          return false;
        }

        if (value is '#' && index > 0 && key[index - 1] is ' ') {
          return false;
        }

        if (value is ':'
          && index + 1 < length
          && key[index + 1] is ' ' or '\t') {
          return false;
        }
      }

      return true;
    }

    private static bool IsIndicator (char value)
      => value is '-' or '?' or ':' or ',' or '[' or ']' or '{' or '}'
        or '#' or '&' or '*' or '!' or '|' or '>' or '\'' or '"' or '%'
        or '@' or '`';

    private static FieldKind GetFieldKind (StringBuilder key) {
      if (EqualsAscii (key, IdentityKey)) {
        return FieldKind.Identity;
      }

      if (EqualsAscii (key, CreatedKey)) {
        return FieldKind.Created;
      }

      if (EqualsAscii (key, AppendKey)) {
        return FieldKind.Append;
      }

      if (EqualsAscii (key, ArchivedKey)) {
        return FieldKind.Archived;
      }

      return FieldKind.None;
    }

    private static bool EqualsAscii (
      StringBuilder builder, string text) {
      if (builder.Length != text.Length) {
        return false;
      }

      for (int index = 0; index < text.Length; index++) {
        if (char.ToUpperInvariant (builder[index])
          != char.ToUpperInvariant (text[index])) {
          return false;
        }
      }

      return true;
    }

    private void ProcessByte (byte value, int position) {
      if (this._status is not ParserStatus.NeedMore) {
        return;
      }

      if (this._state is ParserState.Opening) {
        this.ProcessOpening (value);
        return;
      }

      if (this._state is ParserState.AfterFence) {
        if (value is (byte)'\n') {
          this.BodyStart = position;
          this._state = ParserState.Done;
          this._status = ParserStatus.Closed;
          return;
        }

        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      }

      if (this._state is ParserState.LineStart) {
        if (this._atLineStart) {
          this._lineStart = position;
          this._atLineStart = false;
        }

        if (value is (byte)'-') {
          this._linePrefixCount++;

          if (this._linePrefixCount is 3) {
            this._state = ParserState.AfterFence;
          }

          return;
        }

        this._state = ParserState.Key;

        for (int index = 0; index < this._linePrefixCount; index++) {
          this.ProcessAsciiKey ((byte)'-');
        }

        this._linePrefixCount = 0;
      }

      this.ProcessUtf8OrAscii (value, position);
    }

    private void ProcessOpening (byte value) {
      if (this._openingIndex < 3) {
        if (value is (byte)'-') {
          this._openingIndex++;
          return;
        }

        this.Fail (
          value is (byte)'\r' || IsInvalidUtf8Lead (value)
            ? ReadSliceError.FrontMatterMalformed
            : ReadSliceError.FrontMatterMissing
        );
        return;
      }

      if (value is (byte)'\n') {
        this._state = ParserState.LineStart;
        this._atLineStart = true;
        this._linePrefixCount = 0;
        this.ResetLine ();
        return;
      }

      this.Fail (
        value is (byte)'\r' || IsInvalidUtf8Lead (value)
          ? ReadSliceError.FrontMatterMalformed
          : ReadSliceError.FrontMatterMissing
      );
    }

    private void ProcessUtf8OrAscii (byte value, int position) {
      if (this._utf8Expected > 0) {
        if (!this.ContinueUtf8 (value)) {
          this.Fail (ReadSliceError.FrontMatterMalformed);
          return;
        }

        if (this._utf8Expected is 0) {
          this.EmitCodepoint (this._utf8Codepoint);
        }

        return;
      }

      if (value < 0x80) {
        if (value is (byte)'\r') {
          this.Fail (ReadSliceError.FrontMatterMalformed);
          return;
        }

        if (this._state is ParserState.Key) {
          this.ProcessAsciiKey (value);
        } else if (this._state is ParserState.Value) {
          this.ProcessAsciiValue (value, position);
        } else {
          this.Fail (ReadSliceError.FrontMatterMalformed);
        }

        return;
      }

      if (!this.StartUtf8 (value)) {
        this.Fail (ReadSliceError.FrontMatterMalformed);
      }
    }

    private bool StartUtf8 (byte value) {
      if (value is >= 0xC2 and <= 0xDF) {
        this._utf8Expected = 1;
        this._utf8Codepoint = value & 0x1F;
        this._utf8Min = 0x80;
        this._utf8Max = 0xBF;
        return true;
      }

      if (value is 0xE0) {
        this._utf8Expected = 2;
        this._utf8Codepoint = 0;
        this._utf8Min = 0xA0;
        this._utf8Max = 0xBF;
        return true;
      }

      if (value is >= 0xE1 and <= 0xEC
        or 0xEE or 0xEF) {
        this._utf8Expected = 2;
        this._utf8Codepoint = value & 0x0F;
        this._utf8Min = 0x80;
        this._utf8Max = 0xBF;
        return true;
      }

      if (value is 0xED) {
        this._utf8Expected = 2;
        this._utf8Codepoint = value & 0x0F;
        this._utf8Min = 0x80;
        this._utf8Max = 0x9F;
        return true;
      }

      if (value is 0xF0) {
        this._utf8Expected = 3;
        this._utf8Codepoint = 0;
        this._utf8Min = 0x90;
        this._utf8Max = 0xBF;
        return true;
      }

      if (value is >= 0xF1 and <= 0xF3) {
        this._utf8Expected = 3;
        this._utf8Codepoint = value & 0x07;
        this._utf8Min = 0x80;
        this._utf8Max = 0xBF;
        return true;
      }

      if (value is 0xF4) {
        this._utf8Expected = 3;
        this._utf8Codepoint = value & 0x07;
        this._utf8Min = 0x80;
        this._utf8Max = 0x8F;
        return true;
      }

      return false;
    }

    private bool ContinueUtf8 (byte value) {
      if (value < this._utf8Min || value > this._utf8Max) {
        return false;
      }

      this._utf8Codepoint = (this._utf8Codepoint << 6) | (value & 0x3F);
      this._utf8Expected--;
      this._utf8Min = 0x80;
      this._utf8Max = 0xBF;
      return true;
    }

    private void EmitCodepoint (int codepoint) {
      if (this._state is ParserState.Key) {
        this.ProcessKeyCodepoint (codepoint);
      } else if (this._state is ParserState.Value) {
        this.ProcessValueCodepoint (codepoint);
      } else {
        this.Fail (ReadSliceError.FrontMatterMalformed);
      }
    }

    private void ProcessKeyCodepoint (int codepoint) {
      if (this._pendingColon) {
        this.AppendKeyColon ();
        this._pendingColon = false;
      }

      if (codepoint <= 0xFFFF) {
        this.AppendKeyChar ((char)codepoint);
        return;
      }

      int value = codepoint - 0x10000;

      this.AppendKeyChar ((char)(0xD800 + (value >> 10)));
      this.AppendKeyChar ((char)(0xDC00 + (value & 0x3FF)));
    }

    private void ProcessAsciiKey (byte value) {
      if (this._pendingColon) {
        if (value is (byte)' ' or (byte)'\n') {
          this._pendingColon = false;
          this._keyPendingSpaces = 0;

          if (!this.TryFinalizeKey ()) {
            return;
          }

          this._state = ParserState.Value;
          this.ProcessAsciiValue (value, this._position);
          return;
        }

        this.AppendKeyColon ();
        this._pendingColon = false;
      }

      if (value is (byte)':') {
        this._pendingColon = true;
        return;
      }

      if (value is (byte)'\n') {
        if (this._keyBuilder.Length is 0) {
          this.EndLine ();
          return;
        }

        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      }

      if (value is (byte)' ') {
        if (this._keyBuilder.Length > 0) {
          this._keyPendingSpaces++;
        }

        return;
      }

      if (value < 0x20 || value is 0x7F) {
        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      }

      this.AppendKeyChar ((char)value);
    }

    private void ProcessAsciiValue (byte value, int position) {
      if (value is (byte)'\n') {
        if (this._lineIsUnknown) {
          this._unknownLines?.Add (
            new UnknownFieldLine (
              this._lineStart, position - this._lineStart
            )
          );
        } else {
          string text = this._valueBuilder.ToString ();

          if (!this.ApplyStandardField (this._currentKind, text)) {
            return;
          }
        }

        this.EndLine ();
        return;
      }

      if (this._currentKind is FieldKind.None) {
        return;
      }

      if (value is (byte)' ') {
        if (this._valueBuilder.Length > 0) {
          this._valuePendingSpaces++;
        }

        return;
      }

      this.AppendValueChar ((char)value);
    }

    private void ProcessValueCodepoint (int codepoint) {
      if (this._currentKind is FieldKind.None) {
        return;
      }

      if (codepoint <= 0xFFFF) {
        this.AppendValueChar ((char)codepoint);
        return;
      }

      int value = codepoint - 0x10000;

      this.AppendValueChar ((char)(0xD800 + (value >> 10)));
      this.AppendValueChar ((char)(0xDC00 + (value & 0x3FF)));
    }

    private void AppendKeyChar (char value) {
      if (this._keyPendingSpaces > 0) {
        this._keyBuilder.Append (' ', this._keyPendingSpaces);
        this._keyPendingSpaces = 0;
      }

      this._keyBuilder.Append (value);
    }

    private void AppendKeyColon () {
      if (this._keyPendingSpaces > 0) {
        this._keyBuilder.Append (' ', this._keyPendingSpaces);
        this._keyPendingSpaces = 0;
      }

      this._keyBuilder.Append (':');
    }

    private void AppendValueChar (char value) {
      if (this._valuePendingSpaces > 0) {
        this._valueBuilder.Append (' ', this._valuePendingSpaces);
        this._valuePendingSpaces = 0;
      }

      this._valueBuilder.Append (value);
    }

    private bool TryFinalizeKey () {
      if (!IsValidKey (this._keyBuilder)) {
        this.Fail (ReadSliceError.FrontMatterMalformed);
        return false;
      }

      FieldKind kind = GetFieldKind (this._keyBuilder);

      if (kind is FieldKind.None) {
        string key = this._keyBuilder.ToString ();

        if (!this._unknownKeys.Add (key)) {
          this.Fail (ReadSliceError.DuplicateField);
          return false;
        }

        this._lineIsUnknown = true;
        this._currentKind = FieldKind.None;
      } else {
        if (this.HasField (kind)) {
          this.Fail (ReadSliceError.DuplicateField);
          return false;
        }

        this._lineIsUnknown = false;
        this._currentKind = kind;
      }

      this._valueBuilder.Clear ();
      this._valuePendingSpaces = 0;
      this._keyPendingSpaces = 0;
      return true;
    }

    private bool HasField (FieldKind kind) {
      switch (kind) {
        case FieldKind.None:
          return false;
        case FieldKind.Identity:
          return this._fields.HasIdentity;
        case FieldKind.Created:
          return this._fields.HasCreated;
        case FieldKind.Append:
          return this._fields.HasAppend;
        case FieldKind.Archived:
          return this._fields.HasArchived;
        default:
          throw new InvalidOperationException ("Unknown field kind.");
      }
    }

    private bool ApplyStandardField (FieldKind kind, string value) {
      switch (kind) {
        case FieldKind.Identity:
          if (value.Length is 0) {
            this.Fail (ReadSliceError.FrontMatterMissing);
            return false;
          }

          if (!Repository.IsValidIdentity (value)) {
            this.Fail (ReadSliceError.IdentityInvalid);
            return false;
          }

          this._fields.Identity = value;
          this._fields.HasIdentity = true;
          return true;
        case FieldKind.Created:
          if (value.Length is 0) {
            this.Fail (ReadSliceError.FrontMatterMissing);
            return false;
          }

          if (!Timestamp.TryParse (value, out _)) {
            this.Fail (ReadSliceError.TimestampInvalid);
            return false;
          }

          this._fields.Created = value;
          this._fields.HasCreated = true;
          return true;
        case FieldKind.Append:
          if (this._fields.HasArchived) {
            this.Fail (ReadSliceError.ArchivedAppendPresent);
            return false;
          }

          if (!SliceAppendText.TryParse (value, out SliceAppend append)) {
            this.Fail (ReadSliceError.AppendInvalid);
            return false;
          }

          this._fields.Append = append;
          this._fields.HasAppend = true;
          return true;
        case FieldKind.Archived:
          if (value.Length is 0) {
            this.Fail (ReadSliceError.ArchivedEmpty);
            return false;
          }

          if (!Timestamp.TryParse (value, out _)) {
            this.Fail (ReadSliceError.TimestampInvalid);
            return false;
          }

          if (this._fields.HasAppend) {
            this.Fail (ReadSliceError.ArchivedAppendPresent);
            return false;
          }

          this._fields.Archived = value;
          this._fields.HasArchived = true;
          return true;
        case FieldKind.None:
          this.Fail (ReadSliceError.FrontMatterMalformed);
          return false;
        default:
          this.Fail (ReadSliceError.FrontMatterMalformed);
          return false;
      }
    }

    private void EndLine () {
      this.ResetLine ();
      this._state = ParserState.LineStart;
      this._atLineStart = true;
      this._linePrefixCount = 0;
    }

    private void ResetLine () {
      this._keyBuilder.Clear ();
      this._valueBuilder.Clear ();
      this._keyPendingSpaces = 0;
      this._valuePendingSpaces = 0;
      this._pendingColon = false;
      this._lineIsUnknown = false;
      this._currentKind = FieldKind.None;
    }

    private void Fail (ReadSliceError error) {
      this._error = error;
      this._status = ParserStatus.Error;
      this._state = ParserState.Done;
    }
  }
}
