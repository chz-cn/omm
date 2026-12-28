// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Slices;

/// <summary>Describes how appended content is marked inside a slice.</summary>
public enum SliceAppend : sbyte {
  /// <summary>Adds no marker after appended content.</summary>
  None = 1,
  /// <summary>Separates appended content with a horizontal rule.</summary>
  Divider = 2,
  /// <summary>Adds a timestamp quote line and divider after content.</summary>
  Timestamp = 3,
}

/// <summary>Formats and parses append style names and suffixes.</summary>
public static class SliceAppendText {
  /// <summary>Gets the maximum byte length of an append style name.</summary>
  public const int MaxLength = 9;

  /// <summary>Gets the maximum byte length of an append suffix.</summary>
  public const int MaxSuffixLength = 4 + Timestamp.Size + 5;

  /// <summary>Gets the blank-line separator for appended content.</summary>
  public static ReadOnlySpan<byte> Separator => "\n\n"u8;

  /// <summary>Returns true when the append value is defined.</summary>
  /// <param name="append">The append value to check.</param>
  public static bool IsDefined (SliceAppend append)
    => append switch {
      SliceAppend.None => true,
      SliceAppend.Divider => true,
      SliceAppend.Timestamp => true,
      _ => false,
    };

  /// <summary>Parses an append style name into its enum member.</summary>
  /// <param name="text">The UTF-8 append style name to parse.</param>
  public static SliceAppend TryParse (ReadOnlySpan<byte> text)
    => text.Length switch {
      4 when text.SequenceEqual ("None"u8) => SliceAppend.None,
      7 when text.SequenceEqual ("divider"u8) => SliceAppend.Divider,
      9 when text.SequenceEqual ("timestamp"u8) => SliceAppend.Timestamp,
      _ => default,
    };

  /// <summary>Formats an append style name into the buffer.</summary>
  /// <param name="append">The append style whose name is formatted.</param>
  /// <param name="destination">The buffer for the name bytes.</param>
  /// <returns>The number of bytes written.</returns>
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

  /// <summary>Formats the suffix that follows appended content.</summary>
  /// <param name="append">The append style whose suffix is formatted.</param>
  /// <param name="timestamp">The UTC time used by the timestamp style.</param>
  /// <param name="destination">The destination buffer for the suffix.</param>
  /// <returns>The number of bytes written.</returns>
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
