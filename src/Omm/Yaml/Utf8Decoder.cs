// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Yaml;

public enum Utf8FeedStatus {
  Ascii = 0,
  Codepoint = 1,
  NeedMore = 2,
  Invalid = 3,
}

public struct Utf8Decoder {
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
      this._expected -= 1;
      this._min = 0x80;
      this._max = 0xBF;

      if (this._expected > 0) {
        return Utf8FeedStatus.NeedMore;
      }

      codepoint = this._codepoint;
      return Utf8FeedStatus.Codepoint;
    }

    switch (value) {
      case < 0x80:
        codepoint = value;
        return Utf8FeedStatus.Ascii;

      case >= 0xC2 and <= 0xDF:
        this._expected = 1;
        this._codepoint = value & 0x1F;
        this._min = 0x80;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;

      case 0xE0:
        this._expected = 2;
        this._codepoint = value & 0x0F;
        this._min = 0xA0;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;

      case (>= 0xE1 and <= 0xEC) or 0xEE or 0xEF:
        this._expected = 2;
        this._codepoint = value & 0x0F;
        this._min = 0x80;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;

      case 0xED:
        this._expected = 2;
        this._codepoint = value & 0x0F;
        this._min = 0x80;
        this._max = 0x9F;
        return Utf8FeedStatus.NeedMore;

      case 0xF0:
        this._expected = 3;
        this._codepoint = value & 0x07;
        this._min = 0x90;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;

      case >= 0xF1 and <= 0xF3:
        this._expected = 3;
        this._codepoint = value & 0x07;
        this._min = 0x80;
        this._max = 0xBF;
        return Utf8FeedStatus.NeedMore;

      case 0xF4:
        this._expected = 3;
        this._codepoint = value & 0x07;
        this._min = 0x80;
        this._max = 0x8F;
        return Utf8FeedStatus.NeedMore;

      default:
        return Utf8FeedStatus.Invalid;
    }
  }
}
