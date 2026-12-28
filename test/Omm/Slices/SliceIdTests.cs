// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Text;

using Omm.Slices;

using Xunit;

namespace Test.Slices;

public sealed class SliceIdTests {
  private const string ValidUuid
    = "550e8400-e29b-41d4-a716-446655440000";

  [Fact]
  public void New_ProducesLowercaseUuidV4 () {
    SliceId id = SliceId.New ();
    string text = id.ToString ();

    Assert.Matches (
      "^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$",
      text
    );
    Assert.True (id.IsValid);

    var parsed = SliceId.TryParse (Encoding.UTF8.GetBytes (text));

    Assert.True (parsed.IsValid);
    Assert.True (parsed.Equals (id));
    Assert.Equal (id.GetHashCode (), parsed.GetHashCode ());
  }

  [Theory]
  [InlineData ("550e8400-e29b-41d4-8716-446655440000")]
  [InlineData ("550e8400-e29b-41d4-9716-446655440000")]
  [InlineData ("550e8400-e29b-41d4-a716-446655440000")]
  [InlineData ("550e8400-e29b-41d4-b716-446655440000")]
  public void TryParse_AcceptsLowercaseUuidV4Variants (string text) {
    var id = SliceId.TryParse (Encoding.UTF8.GetBytes (text));

    Assert.True (id.IsValid);
    Assert.Equal (text, id.ToString ());
  }

  [Fact]
  public void TryParse_RejectsInvalidBytes () {
    Assert.False (SliceId.TryParse (ReadOnlySpan<byte>.Empty).IsValid);
    Assert.False (SliceId.TryParse (""u8).IsValid);
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid[..^1])
    ).IsValid);
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid + "0")
    ).IsValid);
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid.ToUpperInvariant ())
    ).IsValid);
    Assert.False (SliceId.TryParse (
      "550e8400e29b-41d4-a716-446655440000"u8
    ).IsValid);
    Assert.False (SliceId.TryParse (
      "550e8400-e29b-31d4-a716-446655440000"u8
    ).IsValid);
    Assert.False (SliceId.TryParse (
      "550e8400-e29b-41d4-7716-446655440000"u8
    ).IsValid);
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid + "\n")
    ).IsValid);
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid + "\r\n")
    ).IsValid);
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (" " + ValidUuid)
    ).IsValid);
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid + " ")
    ).IsValid);
    Assert.False (SliceId.TryParse (
      new byte[] { 0xFF, 0xFE }
    ).IsValid);
  }

  [Fact]
  public void TryFromPath_DerivesUuidFromParentAndFileName () {
    string path = System.IO.Path.Combine (
      "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".md"
    );
    var id = SliceId.TryFromPath (path);

    Assert.True (id.IsValid);
    Assert.Equal (ValidUuid, id.ToString ());

    var parsed = SliceId.TryParse (Encoding.UTF8.GetBytes (ValidUuid));

    Assert.True (parsed.Equals (id));
  }

  [Fact]
  public void TryFromPath_RejectsInvalidPathsAndInvalidUuid () {
    const string invalid_uuid = "550e8400-e29b-31d4-a716-446655440000";
    string invalid_path = System.IO.Path.Combine (
      "repo", "src", invalid_uuid[..2], invalid_uuid[2..] + ".md"
    );

    Assert.False (SliceId.TryFromPath (invalid_path).IsValid);
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", "550", "e8400-e29b-41d4-a716-446655440000"
          + ".md"
      )
    ).IsValid);
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "other", ValidUuid[..2], ValidUuid[2..] + ".md"
      )
    ).IsValid);
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".txt"
      )
    ).IsValid);
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".MD"
      )
    ).IsValid);
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "SRC", ValidUuid[..2], ValidUuid[2..] + ".md"
      )
    ).IsValid);
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", ValidUuid[..2],
        ValidUuid[2..].ToUpperInvariant () + ".md"
      )
    ).IsValid);
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".md", "x"
      )
    ).IsValid);
    Assert.False (SliceId.TryFromPath (ReadOnlySpan<char>.Empty).IsValid);
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".md"
      ) + "\n"
    ).IsValid);
  }

  [Fact]
  public void TryFormat_ReturnsFalseWhenDestinationIsTooSmall () {
    SliceId id = SliceId.New ();
    Span<char> small = stackalloc char[35];

    Assert.False (id.TryFormat (small));
  }
}
