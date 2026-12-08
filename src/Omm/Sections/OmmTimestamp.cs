// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;

namespace Omm.Sections;

/// <summary>
/// Produces and validates the timestamp format used in session files.
/// </summary>
/// <remarks>
/// Timestamps are UTC, second precision, with a trailing <c>Z</c>.
/// <see cref="DateTimeOffset.ToString (string)"/> with the invariant culture
/// is used instead of a round-trip format because the latter emits a local
/// offset and sub-second digits, which are not comparable across machines.
/// </remarks>
public static class OmmTimestamp {
  private const string TimestampPattern = "yyyy-MM-dd'T'HH:mm:ss'Z'";

  /// <summary>
  /// Gets the current UTC timestamp.
  /// </summary>
  /// <returns>A timestamp such as <c>2026-12-07T05:43:14Z</c>.</returns>
  public static string Now () => Format (DateTime.UtcNow);

  /// <summary>
  /// Formats a value as a session timestamp.
  /// </summary>
  /// <param name="value">The instant to format.</param>
  /// <returns>A timestamp such as <c>2026-12-07T05:43:14Z</c>.</returns>
  public static string Format (DateTime value) => value.ToString (
    TimestampPattern, CultureInfo.InvariantCulture);

  /// <summary>
  /// Tries to read a session timestamp.
  /// </summary>
  /// <param name="text">A candidate timestamp.</param>
  /// <param name="value">Receives the parsed instant on success.</param>
  /// <returns>
  /// <see langword="true"/> when <paramref name="text"/> is a session
  /// timestamp; otherwise <see langword="false"/>.
  /// </returns>
  public static bool TryParse (string? text, out DateTime value) {
    value = default;

    return !string.IsNullOrEmpty (text)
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
