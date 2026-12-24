// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Slices;

public enum SliceAppend {
  None = 1,
  Divider = 2,
  Timestamp = 3,
}

public static class SliceAppendText {
  private const string NoneText = "None";
  private const string DividerText = "divider";
  private const string TimestampText = "timestamp";

  public static bool TryParse (string? text, out SliceAppend append) {
    if (text is null) {
      append = default;
      return false;
    }

    if (string.Equals (text, NoneText, StringComparison.Ordinal)) {
      append = SliceAppend.None;
      return true;
    }

    if (string.Equals (text, DividerText, StringComparison.Ordinal)) {
      append = SliceAppend.Divider;
      return true;
    }

    if (string.Equals (
      text, TimestampText, StringComparison.Ordinal
    )) {
      append = SliceAppend.Timestamp;
      return true;
    }

    append = default;
    return false;
  }

  public static bool TryParse (ReadOnlySpan<byte> text, out SliceAppend append) {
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

  public static string? TryFormat (SliceAppend append) => append switch {
    SliceAppend.None => NoneText,
    SliceAppend.Divider => DividerText,
    SliceAppend.Timestamp => TimestampText,
    _ => null,
  };
}
