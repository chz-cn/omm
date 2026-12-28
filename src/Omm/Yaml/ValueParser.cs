// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Yaml;

/// <summary>Incrementally captures a YAML scalar value.</summary>
public ref struct ValueParser {
  private readonly Span<byte> _capture;
  private int _length;
  private uint _pending_spaces;
  private bool _overflow;

  /// <summary>Initializes a value parser that captures value bytes.</summary>
  /// <param name="capture">The buffer for captured value bytes.</param>
  public ValueParser (Span<byte> capture) {
    this._capture = capture;
    this._length = 0;
    this._pending_spaces = 0;
    this._overflow = false;
  }

  /// <summary>Gets a value indicating whether capture overflowed.</summary>
  public readonly bool IsOverflowed => this._overflow;

  /// <summary>Gets the captured value bytes.</summary>
  public readonly ReadOnlySpan<byte> Value => this._capture[..this._length];

  /// <summary>Resets the parser for the next value.</summary>
  public void Reset () {
    this._length = 0;
    this._pending_spaces = 0;
    this._overflow = false;
  }

  /// <summary>Feeds one decoded character unit to the parser.</summary>
  /// <param name="unit">The Unicode scalar value to parse.</param>
  /// <returns>True when the unit ends the value line.</returns>
  public bool Feed (int unit) {
    if (unit is '\n') {
      return true;
    }

    if (this._overflow) {
      return false;
    }

    if (unit is ' ') {
      if (this._length > 0) {
        this._pending_spaces += 1;
      }

      return false;
    }

    if (unit >= 0x80) {
      this._overflow = true;
      return false;
    }

    if (this._pending_spaces > 0) {
      uint count = this._pending_spaces;

      this._pending_spaces = 0;

      for (uint index = 0; index < count; index += 1) {
        this.AppendByte ((byte)' ');
      }
    }

    if (!this._overflow) {
      this.AppendByte ((byte)unit);
    }

    return false;
  }

  private void AppendByte (byte value) {
    if (this._length >= this._capture.Length) {
      this._overflow = true;
      return;
    }

    this._capture[this._length] = value;
    this._length += 1;
  }
}
