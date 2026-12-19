// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Slices;

public enum SliceAppend {
  None = 0,
  Divider = 1,
  Timestamp = 2,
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

    if (string.Equals (text, NoneText, StringComparison.OrdinalIgnoreCase)) {
      append = SliceAppend.None;
      return true;
    }

    if (string.Equals (text, DividerText, StringComparison.OrdinalIgnoreCase)) {
      append = SliceAppend.Divider;
      return true;
    }

    if (string.Equals (
      text, TimestampText, StringComparison.OrdinalIgnoreCase
    )) {
      append = SliceAppend.Timestamp;
      return true;
    }

    append = default;
    return false;
  }

  public static string Format (SliceAppend append) => append switch {
    SliceAppend.None => NoneText,
    SliceAppend.Divider => DividerText,
    SliceAppend.Timestamp => TimestampText,
    _ => throw new InvalidOperationException ("Unknown append mode."),
  };
}
