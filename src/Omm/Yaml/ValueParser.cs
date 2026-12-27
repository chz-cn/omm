// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Yaml;

public ref struct ValueParser {
  private readonly Span<byte> _capture;
  private int _length;
  private uint _pending_spaces;
  private bool _overflow;

  public ValueParser (Span<byte> capture) {
    this._capture = capture;
    this._length = 0;
    this._pending_spaces = 0;
    this._overflow = false;
  }

  public readonly bool IsOverflowed => this._overflow;

  public readonly ReadOnlySpan<byte> Value => this._capture[..this._length];

  public void Reset () {
    this._length = 0;
    this._pending_spaces = 0;
    this._overflow = false;
  }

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
