// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

using Omm.Sections;

using Xunit;

namespace Test;

public sealed class OmmTimestampTests {
  [Fact]
  public void Now_HasSecondPrecisionAndZulu ()
    => Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      OmmTimestamp.Now ()
    );

  [Fact]
  public void Now_IsUtc () {
    var parsed = Parse (OmmTimestamp.Now ());

    Assert.Equal (DateTimeKind.Utc, parsed.Kind);
    Assert.True (
      (DateTime.UtcNow - parsed).Duration () < TimeSpan.FromMinutes (1)
    );
  }

  [Fact]
  public void Format_UsesRoundTripFreeLayout () {
    DateTime value = new (2026, 12, 7, 5, 43, 14, DateTimeKind.Utc);

    Assert.Equal ("2026-12-07T05:43:14Z", OmmTimestamp.Format (value));
  }

  [Theory]
  [InlineData ("2026-12-07T05:43:14Z", true)]
  [InlineData ("2026-12-07T05:43:14.123Z", false)]
  [InlineData ("2026-12-07 05:43:14Z", false)]
  [InlineData ("2026-12-07T05:43:14", false)]
  [InlineData ("", false)]
  public void TryParse_AcceptsOnlySecondPrecision (string text, bool expected)
    => Assert.Equal (expected, OmmTimestamp.TryParse (text, out _));

  [Fact]
  public void TryParse_RejectsNull ()
    => Assert.False (OmmTimestamp.TryParse (null, out _));

  [Fact]
  public void TryParse_ReadsBackFormattedValue () {
    string text = OmmTimestamp.Now ();

    Assert.True (OmmTimestamp.TryParse (text, out var value));
    Assert.Equal (text, OmmTimestamp.Format (value));
  }

  private static DateTime Parse (string text) {
    _ = OmmTimestamp.TryParse (text, out var value);

    return value;
  }
}
