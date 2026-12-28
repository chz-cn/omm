// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;

namespace Omm.Yaml;

public enum KeyFeedOutcome {
  Continue = 0,
  Complete = 1,
  BlankLine = 2,
  Malformed = 3,
}

public ref struct KeyParser {
  private readonly Span<byte> _capture;
  private uint _length;
  private int _first;
  private int _previous;
  private uint _pending_spaces;
  private bool _pending_colon;
  private int _captured_length;
  private bool _capture_valid;

  public KeyParser (Span<byte> capture) {
    this._capture = capture;
    this._length = 0;
    this._first = 0;
    this._previous = 0;
    this._pending_spaces = 0;
    this._pending_colon = false;
    this._captured_length = 0;
    this._capture_valid = true;
    this.Reset ();
  }

  public readonly uint KeyLength => this._length;

  public void Reset () {
    this._length = 0;
    this._first = 0;
    this._previous = 0;
    this._pending_spaces = 0;
    this._pending_colon = false;
    this._captured_length = 0;
    this._capture_valid = true;
  }

  public KeyFeedOutcome Feed (int unit) {
    if (this._pending_colon) {
      if (unit is ' ' or '\n') {
        this._pending_colon = false;
        this._pending_spaces = 0;
        return (this._length > 0) switch {
          true => KeyFeedOutcome.Complete,
          false => KeyFeedOutcome.Malformed,
        };
      }

      if (!this.CommitPendingColon ()) {
        return KeyFeedOutcome.Malformed;
      }

      this._pending_colon = false;
    }

    switch (unit) {
      case ':':
        this._pending_colon = true;
        return KeyFeedOutcome.Continue;

      case '\n':
        return (this._length is 0) switch {
          true => KeyFeedOutcome.BlankLine,
          false => KeyFeedOutcome.Malformed,
        };

      case ' ':
        if (this._length > 0) {
          this._pending_spaces += 1;
        }

        return KeyFeedOutcome.Continue;

      case < 0x20 or 0x7F:
        return KeyFeedOutcome.Malformed;

      default:
        return this.AppendKeyUnit (unit) switch {
          true => KeyFeedOutcome.Continue,
          false => KeyFeedOutcome.Malformed,
        };
    }
  }

  public readonly bool TryGetKey (out ReadOnlySpan<byte> key) {
    if (!this._capture_valid || this._length is 0) {
      key = default;
      return false;
    }

    key = this._capture[..this._captured_length];
    return true;
  }

  private static bool IsIndicator (int unit) => unit switch {
    '-' or '?' or ':' or ',' or '[' or ']' or '{' or '}' or '#'
      or '&' or '*' or '!' or '|' or '>' or '\'' or '"' or '%' or '@'
      or '`' => true,
    _ => false,
  };

  private static bool IsControlUnit (int unit)
    => (unit < 0x80) switch {
      true => unit is < 0x20 or 0x7F,
      false => Rune.IsControl (new Rune (unit)),
    };

  private static bool IsWhiteSpaceUnit (int unit)
    => (unit < 0x80) switch {
      true => unit is ' ' or '\t' or '\n' or '\v' or '\f' or '\r',
      false => Rune.IsWhiteSpace (new Rune (unit)),
    };

  private bool CommitPendingColon ()
    => this.FlushPendingSpaces () switch {
      true => this.AppendKeyScalar (':'),
      false => false,
    };

  private bool AppendKeyUnit (int unit)
    => this.FlushPendingSpaces () switch {
      true => this.AppendKeyScalar (unit),
      false => false,
    };

  private bool FlushPendingSpaces () {
    if (this._pending_spaces is 0) {
      return true;
    }

    uint count = this._pending_spaces;

    this._pending_spaces = 0;

    for (uint index = 0; index < count; index += 1) {
      if (!this.AppendKeyScalar (' ')) {
        return false;
      }
    }

    return true;
  }

  private bool AppendKeyScalar (int unit) {
    bool invalid_leading_indicator = this._length is 0
      && unit is not ('-' or '?' or ':')
      && IsIndicator (unit);

    if (invalid_leading_indicator) {
      return false;
    }

    bool invalid_after_indicator = this._length is 1
      && (this._first is '-' or '?' or ':')
      && (unit is ' ' || IsWhiteSpaceUnit (unit) || IsControlUnit (unit));

    if (invalid_after_indicator) {
      return false;
    }

    bool invalid_scalar_unit = IsControlUnit (unit)
      || unit is ',' or '[' or ']' or '{' or '}'
      || (unit is not ' ' && IsWhiteSpaceUnit (unit))
      || (unit is '#' && this._length > 0 && this._previous is ' ');

    if (invalid_scalar_unit) {
      return false;
    }

    this._length += 1;

    if (this._length is 1) {
      this._first = unit;
    }

    this._previous = unit;
    this.Capture (unit);
    return true;
  }

  private void Capture (int unit) {
    if (!this._capture_valid) {
      return;
    }

    if (unit >= 0x80 || this._captured_length >= this._capture.Length) {
      this._capture_valid = false;
      return;
    }

    this._capture[this._captured_length] = (byte)unit;
    this._captured_length += 1;
  }
}
