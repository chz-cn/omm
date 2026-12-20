// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;
using System.Text;

using Microsoft.Win32.SafeHandles;

using Omm.Paths;
using Omm.Slices;
using Omm.Storage;

namespace Omm.Format;

public readonly record struct SliceFrontMatterFields {
  public string Identity { get; init; }

  public string Created { get; init; }

  public SliceAppend? Append { get; init; }

  public string? Archived { get; init; }
}

public readonly record struct SliceFrontMatterLineRange {
  public SliceFrontMatterLineRange (int start, int end) {
    this.Start = start;
    this.End = end;
  }

  public int Start { get; }

  public int End { get; }

  public bool IsEmpty => this.Start == this.End;
}

public readonly record struct SliceFrontMatterLayout {
  public SliceFrontMatterFields Fields { get; init; }

  public int BodyStart { get; init; }

  public int ContentEnd { get; init; }

  public int FrontMatterEnd => this.ContentEnd;

  public ReadSliceError Error { get; init; }

  public SliceFrontMatterLineRange IdentityLine { get; init; }

  public SliceFrontMatterLineRange CreatedLine { get; init; }

  public SliceFrontMatterLineRange AppendLine { get; init; }

  public SliceFrontMatterLineRange ArchivedLine { get; init; }

  public void Deconstruct (
    out SliceFrontMatterFields fields,
    out int bodyStart,
    out int contentEnd,
    out ReadSliceError error
  ) {
    fields = this.Fields;
    bodyStart = this.BodyStart;
    contentEnd = this.ContentEnd;
    error = this.Error;
  }
}

public static class SliceFrontMatter {
  private const string Fence = "---";
  private const string IdentityKey = "identity";
  private const string CreatedKey = "created";
  private const string AppendKey = "append";
  private const string ArchivedKey = "archived";
  private const string AppendNoneText = "None";
  private const string AppendDividerText = "divider";
  private const string AppendTimestampText = "timestamp";
  private const int IoBufferSize = 64 * 1024;
  private const int MaxIdentityLength = 64;
  private const int TimestampLength = 20;
  private const int MaxAppendLength = 9;

  private const uint IdentityBit = 1u << 0;
  private const uint CreatedBit = 1u << 1;
  private const uint AppendBit = 1u << 2;
  private const uint ArchivedBit = 1u << 3;
  private const uint StandardKeyMask
    = IdentityBit | CreatedBit | AppendBit | ArchivedBit;

  private static readonly UTF8Encoding _utf8 = new (false);

  public static (
    SliceFrontMatterFields Fields, ReadSliceError Error
  ) ReadFile (string path) {
    SliceFrontMatterLayout layout = ReadFileLayout (path);

    return layout.Error is ReadSliceError.None
      ? (layout.Fields, ReadSliceError.None)
      : (default, layout.Error);
  }

  public static SliceFrontMatterLayout ReadFileLayout (string path)
    => ReadFileLayout (
      path, GC.AllocateUninitializedArray<byte> (IoBufferSize)
    );

  public static SliceFrontMatterLayout ReadFileLayout (
    string path, Span<byte> buffer) {
    try {
      using SafeFileHandle handle = File.OpenHandle (
        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
      );

      if (RandomAccess.GetLength (handle) is 0) {
        return ReadFailure (ReadSliceError.FrontMatterMissing);
      }

      Span<char> valueBuffer = stackalloc char[MaxIdentityLength];
      Parser parser = new (valueBuffer);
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

  public static void WriteStandardFields (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    SliceMeta meta
  ) {
    WriteLiteral (destination, ref position, "---\n"u8);
    WriteField (destination, ref position, buffer, IdentityKey, meta.Identity);
    WriteField (destination, ref position, buffer, CreatedKey, meta.Created);

    if (meta.Append is SliceAppend append) {
      WriteField (
        destination,
        ref position,
        buffer,
        AppendKey,
        SliceAppendText.Format (append)
      );
    }

    if (meta.Archived is string archived) {
      WriteField (
        destination, ref position, buffer, ArchivedKey, archived
      );
    }
  }

  public static void WriteClosingFence (Stream destination) {
    WriteText (destination, Fence);
  }

  public static void WriteClosingFence (
    SafeFileHandle destination, ref long position) {
    WriteLiteral (destination, ref position, "---"u8);
  }

  private static SliceFrontMatterLayout ReadFailure (ReadSliceError error)
    => new () { Error = error };

  private static ReadSliceError ClassifyMissingPath (string path)
    => PathRules.ClassifyNotFound (path) is PathEntryStatus.Missing
      ? ReadSliceError.SliceNotFound
      : ReadSliceError.IoFailure;

  private static void WriteLiteral (
    SafeFileHandle destination,
    ref long position,
    ReadOnlySpan<byte> text
  ) {
    RandomAccess.Write (destination, text, position);
    position += text.Length;
  }

  private static void WriteField (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    string key,
    string value
  ) {
    int offset = 0;

    offset += _utf8.GetBytes (key.AsSpan (), buffer[offset..]);
    buffer[offset++] = (byte)':';
    buffer[offset++] = (byte)' ';
    offset += _utf8.GetBytes (value.AsSpan (), buffer[offset..]);
    buffer[offset++] = (byte)'\n';

    RandomAccess.Write (destination, buffer[..offset], position);
    position += offset;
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

  private ref struct Parser {
    private readonly Span<char> _valueChars;
    private SliceFrontMatterFields _fields;
    private ParserStatus _status;
    private ParserState _state;
    private ReadSliceError _error;
    private int _position;
    private int _lineStart;
    private int _linePrefixCount;
    private int _openingIndex;
    private int _keyPendingSpaces;
    private int _valuePendingSpaces;
    private bool _pendingColon;
    private bool _atLineStart;
    private FieldKind _currentKind;
    private int _utf8Expected;
    private int _utf8Min;
    private int _utf8Max;
    private int _utf8Codepoint;
    private int _keyLength;
    private char _keyFirst;
    private char _keyPrev;
    private uint _keyCandidates;
    private uint _seenMask;
    private int _valueLength;
    private SliceFrontMatterLineRange _identityLine;
    private SliceFrontMatterLineRange _createdLine;
    private SliceFrontMatterLineRange _appendLine;
    private SliceFrontMatterLineRange _archivedLine;

    public Parser (Span<char> valueChars) {
      this._valueChars = valueChars;
      this.ResetLine ();
    }

    public int BodyStart { get; private set; }

    public int ContentEnd { get; private set; }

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
        this.ContentEnd = this._lineStart;
        this._status = ParserStatus.Closed;
        return;
      }

      this.Fail (ReadSliceError.FrontMatterMissing);
    }

    public SliceFrontMatterLayout ToLayout () {
      if (this._status is not ParserStatus.Closed) {
        return new SliceFrontMatterLayout {
          Error = this._status is ParserStatus.Error
            ? this._error
            : ReadSliceError.FrontMatterMissing,
        };
      }

      return new SliceFrontMatterLayout {
        Fields = this._fields,
        BodyStart = this.BodyStart,
        ContentEnd = this.ContentEnd,
        Error = ReadSliceError.None,
        IdentityLine = this._identityLine,
        CreatedLine = this._createdLine,
        AppendLine = this._appendLine,
        ArchivedLine = this._archivedLine,
      };
    }

    private static bool IsInvalidUtf8Lead (byte value)
      => value >= 0x80 && (value <= 0xC1 || value >= 0xF5);

    private static bool IsIndicator (char value)
      => value is '-' or '?' or ':' or ',' or '[' or ']' or '{' or '}'
        or '#' or '&' or '*' or '!' or '|' or '>' or '\'' or '"' or '%'
        or '@' or '`';

    private static bool MatchesKeyChar (
      string key, int index, char value) {
      if (index >= key.Length) {
        return false;
      }

      return char.ToUpperInvariant (value)
        == char.ToUpperInvariant (key[index]);
    }

    private static uint FilterKeyCandidates (
      uint candidates, int index, char value) {
      uint result = 0;

      if ((candidates & IdentityBit) != 0
        && MatchesKeyChar (IdentityKey, index, value)) {
        result |= IdentityBit;
      }

      if ((candidates & CreatedBit) != 0
        && MatchesKeyChar (CreatedKey, index, value)) {
        result |= CreatedBit;
      }

      if ((candidates & AppendBit) != 0
        && MatchesKeyChar (AppendKey, index, value)) {
        result |= AppendBit;
      }

      if ((candidates & ArchivedBit) != 0
        && MatchesKeyChar (ArchivedKey, index, value)) {
        result |= ArchivedBit;
      }

      return result;
    }

    private static FieldKind GetFieldKind (uint candidates, int length) {
      if (length == IdentityKey.Length
        && (candidates & IdentityBit) != 0) {
        return FieldKind.Identity;
      }

      if (length == CreatedKey.Length
        && (candidates & CreatedBit) != 0) {
        return FieldKind.Created;
      }

      if (length == AppendKey.Length
        && (candidates & AppendBit) != 0) {
        return FieldKind.Append;
      }

      if (length == ArchivedKey.Length
        && (candidates & ArchivedBit) != 0) {
        return FieldKind.Archived;
      }

      return FieldKind.None;
    }

    private static uint KindBit (FieldKind kind) => kind switch {
      FieldKind.Identity => IdentityBit,
      FieldKind.Created => CreatedBit,
      FieldKind.Append => AppendBit,
      FieldKind.Archived => ArchivedBit,
      FieldKind.None => 0,
      _ => throw new InvalidOperationException ("Unknown field kind."),
    };

    private static bool IsTimestampChar (
      ReadOnlySpan<char> prefix, char value) {
      int index = prefix.Length;

      return index switch {
        0 or 1 or 2 or 3 => char.IsAsciiDigit (value),
        4 or 7 => value is '-',
        5 => value is '0' or '1',
        6 => char.IsAsciiDigit (value)
          && (((prefix[5] - '0') * 10) + (value - '0')) is >= 1 and <= 12,
        8 => value is >= '0' and <= '3',
        9 => char.IsAsciiDigit (value)
          && (((prefix[8] - '0') * 10) + (value - '0')) is >= 1 and <= 31,
        10 => value is 'T',
        11 => value is >= '0' and <= '2',
        12 => char.IsAsciiDigit (value)
          && (((prefix[11] - '0') * 10) + (value - '0')) <= 23,
        13 or 16 => value is ':',
        14 or 17 => value is >= '0' and <= '5',
        15 or 18 => char.IsAsciiDigit (value),
        19 => value is 'Z',
        _ => false,
      };
    }

    private static bool MatchesText (
      ReadOnlySpan<char> text, string candidate) {
      if (text.Length != candidate.Length) {
        return false;
      }

      for (int index = 0; index < text.Length; index++) {
        if (char.ToUpperInvariant (text[index])
          != char.ToUpperInvariant (candidate[index])) {
          return false;
        }
      }

      return true;
    }

    private static bool IsAppendPrefix (
      ReadOnlySpan<char> text, string candidate) {
      if (text.Length > candidate.Length) {
        return false;
      }

      for (int index = 0; index < text.Length; index++) {
        if (char.ToUpperInvariant (text[index])
          != char.ToUpperInvariant (candidate[index])) {
          return false;
        }
      }

      return true;
    }

    private static bool IsAppendTextPrefix (ReadOnlySpan<char> text)
      => IsAppendPrefix (text, AppendNoneText)
        || IsAppendPrefix (text, AppendDividerText)
        || IsAppendPrefix (text, AppendTimestampText);

    private static bool TryMapAppend (
      ReadOnlySpan<char> text, out SliceAppend append) {
      if (MatchesText (text, AppendNoneText)) {
        append = SliceAppend.None;
        return true;
      }

      if (MatchesText (text, AppendDividerText)) {
        append = SliceAppend.Divider;
        return true;
      }

      if (MatchesText (text, AppendTimestampText)) {
        append = SliceAppend.Timestamp;
        return true;
      }

      append = default;
      return false;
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
          this.ContentEnd = this._lineStart;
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
          this.ProcessKeyAsciiByte ((byte)'-');
        }

        this._linePrefixCount = 0;

        if (this._status is not ParserStatus.NeedMore) {
          return;
        }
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
          this.ProcessKeyAsciiByte (value);
        } else if (this._state is ParserState.Value) {
          this.ProcessValueAsciiByte (value, position);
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
        if (!this.CommitPendingColon ()) {
          return;
        }

        this._pendingColon = false;
      }

      if (codepoint <= 0xFFFF) {
        _ = this.AppendKeyChar ((char)codepoint);
        return;
      }

      int value = codepoint - 0x10000;

      if (!this.AppendKeyChar ((char)(0xD800 + (value >> 10)))) {
        return;
      }

      _ = this.AppendKeyChar ((char)(0xDC00 + (value & 0x3FF)));
    }

    private void ProcessKeyAsciiByte (byte value) {
      if (this._pendingColon) {
        if (value is (byte)' ' or (byte)'\n') {
          this._pendingColon = false;
          this._keyPendingSpaces = 0;

          if (!this.FinalizeKey ()) {
            return;
          }

          this._state = ParserState.Value;
          this.ProcessValueAsciiByte (value, this._position);
          return;
        }

        if (!this.CommitPendingColon ()) {
          return;
        }

        this._pendingColon = false;
      }

      if (value is (byte)':') {
        this._pendingColon = true;
        return;
      }

      if (value is (byte)'\n') {
        if (this._keyLength is 0) {
          this.EndLine ();
          return;
        }

        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      }

      if (value is (byte)' ') {
        if (this._keyLength > 0) {
          this._keyPendingSpaces++;
        }

        return;
      }

      if (value < 0x20 || value is 0x7F) {
        this.Fail (ReadSliceError.FrontMatterMalformed);
        return;
      }

      _ = this.AppendKeyChar ((char)value);
    }

    private void ProcessValueAsciiByte (byte value, int position) {
      if (value is (byte)'\n') {
        if (this._currentKind is not FieldKind.None
          && !this.FinishStandardField (position)) {
          return;
        }

        this.EndLine ();
        return;
      }

      if (this._currentKind is FieldKind.None) {
        return;
      }

      if (value is (byte)' ') {
        if (this._valueLength > 0) {
          this._valuePendingSpaces++;
        }

        return;
      }

      _ = this.AppendValueChar ((char)value);
    }

    private void ProcessValueCodepoint (int codepoint) {
      if (this._currentKind is FieldKind.None) {
        return;
      }

      if (codepoint <= 0xFFFF) {
        _ = this.AppendValueChar ((char)codepoint);
        return;
      }

      int value = codepoint - 0x10000;

      if (!this.AppendValueChar ((char)(0xD800 + (value >> 10)))) {
        return;
      }

      _ = this.AppendValueChar ((char)(0xDC00 + (value & 0x3FF)));
    }

    private bool AppendKeyChar (char value) {
      if (this._keyPendingSpaces > 0) {
        int count = this._keyPendingSpaces;

        this._keyPendingSpaces = 0;

        for (int index = 0; index < count; index++) {
          if (!this.AppendKeyEffectiveChar (' ')) {
            return false;
          }
        }
      }

      return this.AppendKeyEffectiveChar (value);
    }

    private bool CommitPendingColon () {
      if (this._keyPendingSpaces > 0) {
        int count = this._keyPendingSpaces;

        this._keyPendingSpaces = 0;

        for (int index = 0; index < count; index++) {
          if (!this.AppendKeyEffectiveChar (' ')) {
            return false;
          }
        }
      }

      return this.AppendKeyEffectiveChar (':');
    }

    private bool AppendKeyEffectiveChar (char value) {
      if (this._keyLength is 0
        && value is not ('-' or '?' or ':')
        && IsIndicator (value)) {
        return this.FailMalformed ();
      }

      if (this._keyLength is 1
        && (this._keyFirst is '-' or '?' or ':')
        && (value is ' ' || char.IsWhiteSpace (value)
          || char.IsControl (value))) {
        return this.FailMalformed ();
      }

      if (char.IsControl (value)
        || value is ',' or '[' or ']' or '{' or '}'
        || (value is not ' ' && char.IsWhiteSpace (value))
        || (value is '#' && this._keyLength > 0
          && this._keyPrev is ' ')) {
        return this.FailMalformed ();
      }

      this._keyCandidates = FilterKeyCandidates (
        this._keyCandidates, this._keyLength, value
      );
      this._keyLength++;

      if (this._keyLength is 1) {
        this._keyFirst = value;
      }

      this._keyPrev = value;

      return true;
    }

    private bool AppendValueChar (char value) {
      if (this._valuePendingSpaces > 0) {
        int count = this._valuePendingSpaces;

        this._valuePendingSpaces = 0;

        for (int index = 0; index < count; index++) {
          if (!this.AppendValueEffectiveChar (' ')) {
            return false;
          }
        }
      }

      return this.AppendValueEffectiveChar (value);
    }

    private bool AppendValueEffectiveChar (char value) {
      switch (this._currentKind) {
        case FieldKind.Identity:
          return this.AppendIdentityChar (value);
        case FieldKind.Created:
        case FieldKind.Archived:
          return this.AppendTimestampChar (value);
        case FieldKind.Append:
          return this.AppendAppendChar (value);
        case FieldKind.None:
          return true;
        default:
          this.Fail (ReadSliceError.FrontMatterMalformed);
          return false;
      }
    }

    private bool AppendIdentityChar (char value) {
      if (this._valueLength >= MaxIdentityLength) {
        this.Fail (ReadSliceError.IdentityInvalid);
        return false;
      }

      if (value is not ((>= 'a' and <= 'z') or '-' or '.')) {
        this.Fail (ReadSliceError.IdentityInvalid);
        return false;
      }

      if (value is '.' && this._valueLength > 0
        && this._valueChars[this._valueLength - 1] is '.') {
        this.Fail (ReadSliceError.IdentityInvalid);
        return false;
      }

      this._valueChars[this._valueLength++] = value;
      return true;
    }

    private bool AppendTimestampChar (char value) {
      if (this._valueLength >= TimestampLength) {
        this.Fail (ReadSliceError.TimestampInvalid);
        return false;
      }

      ReadOnlySpan<char> prefix = this._valueChars[..this._valueLength];

      if (!IsTimestampChar (prefix, value)) {
        this.Fail (ReadSliceError.TimestampInvalid);
        return false;
      }

      this._valueChars[this._valueLength++] = value;

      if (this._valueLength is TimestampLength
        && !Timestamp.TryParse (this._valueChars[..TimestampLength], out _)) {
        this.Fail (ReadSliceError.TimestampInvalid);
        return false;
      }

      return true;
    }

    private bool AppendAppendChar (char value) {
      if (this._valueLength >= MaxAppendLength) {
        this.Fail (ReadSliceError.AppendInvalid);
        return false;
      }

      this._valueChars[this._valueLength] = value;
      this._valueLength++;

      if (!IsAppendTextPrefix (this._valueChars[..this._valueLength])) {
        this.Fail (ReadSliceError.AppendInvalid);
        return false;
      }

      return true;
    }

    private bool FinalizeKey () {
      if (this._keyLength is 0) {
        return this.FailMalformed ();
      }

      FieldKind kind = GetFieldKind (this._keyCandidates, this._keyLength);

      if (kind is FieldKind.None) {
        this._currentKind = FieldKind.None;
        this._valueLength = 0;
        this._valuePendingSpaces = 0;
        return true;
      }

      uint bit = KindBit (kind);

      if ((this._seenMask & bit) != 0) {
        this.Fail (ReadSliceError.DuplicateField);
        return false;
      }

      if ((kind is FieldKind.Append && (this._seenMask & ArchivedBit) != 0)
        || (kind is FieldKind.Archived
          && (this._seenMask & AppendBit) != 0)) {
        this.Fail (ReadSliceError.ArchivedAppendPresent);
        return false;
      }

      this._seenMask |= bit;
      this._currentKind = kind;
      this._valueLength = 0;
      this._valuePendingSpaces = 0;
      return true;
    }

    private bool FinishStandardField (int newlinePosition) {
      SliceFrontMatterLineRange line = new (
        this._lineStart, newlinePosition + 1
      );

      switch (this._currentKind) {
        case FieldKind.Identity:
          if (this._valueLength is 0) {
            this.Fail (ReadSliceError.FrontMatterMissing);
            return false;
          }

          if (this._valueLength is 1 && this._valueChars[0] is '.') {
            this.Fail (ReadSliceError.IdentityInvalid);
            return false;
          }

          this._fields = this._fields with {
            Identity = new string (this._valueChars[..this._valueLength]),
          };
          this._identityLine = line;
          return true;
        case FieldKind.Created:
          if (this._valueLength is 0) {
            this.Fail (ReadSliceError.FrontMatterMissing);
            return false;
          }

          if (this._valueLength is not TimestampLength) {
            this.Fail (ReadSliceError.TimestampInvalid);
            return false;
          }

          this._fields = this._fields with {
            Created = new string (this._valueChars[..this._valueLength]),
          };
          this._createdLine = line;
          return true;
        case FieldKind.Append:
          if (!TryMapAppend (
            this._valueChars[..this._valueLength], out SliceAppend append
          )) {
            this.Fail (ReadSliceError.AppendInvalid);
            return false;
          }

          this._fields = this._fields with { Append = append };
          this._appendLine = line;
          return true;
        case FieldKind.Archived:
          if (this._valueLength is 0) {
            this.Fail (ReadSliceError.ArchivedEmpty);
            return false;
          }

          if (this._valueLength is not TimestampLength) {
            this.Fail (ReadSliceError.TimestampInvalid);
            return false;
          }

          this._fields = this._fields with {
            Archived = new string (this._valueChars[..this._valueLength]),
          };
          this._archivedLine = line;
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
      this._keyLength = 0;
      this._keyFirst = '\0';
      this._keyPrev = '\0';
      this._keyCandidates = StandardKeyMask;
      this._keyPendingSpaces = 0;
      this._pendingColon = false;
      this._valueLength = 0;
      this._valuePendingSpaces = 0;
      this._currentKind = FieldKind.None;
    }

    private bool FailMalformed () {
      this.Fail (ReadSliceError.FrontMatterMalformed);
      return false;
    }

    private void Fail (ReadSliceError error) {
      this._error = error;
      this._status = ParserStatus.Error;
      this._state = ParserState.Done;
    }
  }
}
