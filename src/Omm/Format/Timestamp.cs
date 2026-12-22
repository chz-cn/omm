// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;

namespace Omm.Format;

public static class Timestamp {
  private const string TimestampPattern = "yyyy-MM-dd'T'HH:mm:ss'Z'";
  private const int TimestampLength = 20;

  public static DateTime Now () {
    long ticks = DateTime.UtcNow.Ticks;

    return new (
      ticks - (ticks % TimeSpan.TicksPerSecond),
      DateTimeKind.Utc
    );
  }

  public static string Format (DateTime value) => value.ToString (
    TimestampPattern, CultureInfo.InvariantCulture);

  public static int TryFormatTo (
    DateTime value, Span<byte> destination) {
    if (destination.Length < TimestampLength) {
      return 0;
    }

    Span<char> chars = stackalloc char[TimestampLength];

    if (!value.TryFormat (
      chars, out int charsWritten, TimestampPattern,
      CultureInfo.InvariantCulture
    ) || charsWritten is not TimestampLength) {
      return 0;
    }

    for (int index = 0; index < TimestampLength; index++) {
      destination[index] = (byte)chars[index];
    }

    return TimestampLength;
  }

  public static bool TryParse (string? text, out DateTime value)
    => TryParse (text.AsSpan (), out value);

  public static bool TryParse (ReadOnlySpan<char> text, out DateTime value) {
    value = default;

    return !text.IsEmpty
      && DateTime.TryParseExact (
        text,
        TimestampPattern,
        CultureInfo.InvariantCulture,
        DateTimeStyles.AdjustToUniversal
          | DateTimeStyles.AssumeUniversal,
        out value
      );
  }
}
