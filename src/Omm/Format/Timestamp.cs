// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;

namespace Omm.Format;

public static class Timestamp {
  private const string TimestampPattern = "yyyy-MM-dd'T'HH:mm:ss'Z'";

  public static string Now () => Format (DateTime.UtcNow);

  public static string Format (DateTime value) => value.ToString (
    TimestampPattern, CultureInfo.InvariantCulture);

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
