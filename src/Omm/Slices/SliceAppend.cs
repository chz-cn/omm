// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Slices;

public enum SliceAppend : sbyte {
  None = 1,
  Divider = 2,
  Timestamp = 3,
}

public static class SliceAppendText {
  public const int MaxLength = 9;

  public const int MaxSuffixLength = 4 + Timestamp.Size + 5;

  public static ReadOnlySpan<byte> Separator => "\n\n"u8;

  public static bool IsDefined (SliceAppend append)
    => append switch {
      SliceAppend.None => true,
      SliceAppend.Divider => true,
      SliceAppend.Timestamp => true,
      _ => false,
    };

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

  public static int TryFormatSuffix (
    SliceAppend append,
    DateTime timestamp,
    Span<byte> destination
  ) {
    switch (append) {
      case SliceAppend.None:
        return 0;
      case SliceAppend.Divider:
        if (destination.Length < 5) {
          return 0;
        }

        "\n\n---"u8.CopyTo (destination);
        return 5;
      case SliceAppend.Timestamp:
        if (destination.Length < MaxSuffixLength) {
          return 0;
        }

        "\n\n> "u8.CopyTo (destination);
        int timestamp_length = Timestamp.TryFormatTo (
          timestamp,
          destination[4..]
        );

        if (timestamp_length is 0) {
          return 0;
        }

        "\n\n---"u8.CopyTo (destination[(4 + timestamp_length)..]);
        return 4 + timestamp_length + 5;
      default:
        return 0;
    }
  }
}
