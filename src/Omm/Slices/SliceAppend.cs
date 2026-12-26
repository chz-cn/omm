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
  public const int MaxLength = 9;

  public static SliceAppend TryParse (ReadOnlySpan<byte> text)
    => text.Length switch {
      4 when text.SequenceEqual ("None"u8) => SliceAppend.None,
      7 when text.SequenceEqual ("divider"u8) => SliceAppend.Divider,
      9 when text.SequenceEqual ("timestamp"u8) => SliceAppend.Timestamp,
      _ => default,
    };

  public static int TryFormatTo (SliceAppend append, Span<byte> destination) {
    var text = append switch {
      SliceAppend.None => "None"u8,
      SliceAppend.Divider => "divider"u8,
      SliceAppend.Timestamp => "timestamp"u8,
      _ => default,
    };

    if (text.IsEmpty || text.Length > destination.Length) {
      return 0;
    }

    text.CopyTo (destination);
    return text.Length;
  }
}
