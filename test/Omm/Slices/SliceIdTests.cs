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
    string text = id.Format ();

    Assert.Matches (
      "^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$",
      text
    );
    Assert.True (id.IsValid);
    Assert.True (SliceId.TryParse (Encoding.UTF8.GetBytes (text), out var parsed));
    Assert.True (parsed.Equals (id));
    Assert.Equal (id.GetHashCode (), parsed.GetHashCode ());
    Assert.Equal (Guid.Parse (text), id.Value);
  }

  [Theory]
  [InlineData ("550e8400-e29b-41d4-8716-446655440000")]
  [InlineData ("550e8400-e29b-41d4-9716-446655440000")]
  [InlineData ("550e8400-e29b-41d4-a716-446655440000")]
  [InlineData ("550e8400-e29b-41d4-b716-446655440000")]
  public void TryParse_AcceptsLowercaseUuidV4Variants (string text) {
    Assert.True (
      SliceId.TryParse (Encoding.UTF8.GetBytes (text), out var id)
    );
    Assert.Equal (text, id.Format ());
    Assert.True (id.IsValid);
  }

  [Fact]
  public void TryParse_RejectsInvalidBytes () {
    Assert.False (SliceId.TryParse (ReadOnlySpan<byte>.Empty, out _));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (""), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid[..^1]), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid + "0"), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid.ToUpperInvariant ()), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (
        "550e8400e29b-41d4-a716-446655440000"
      ), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (
        "550e8400-e29b-31d4-a716-446655440000"
      ), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (
        "550e8400-e29b-41d4-7716-446655440000"
      ), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid + "\n"), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid + "\r\n"), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (" " + ValidUuid), out _
    ));
    Assert.False (SliceId.TryParse (
      Encoding.UTF8.GetBytes (ValidUuid + " "), out _
    ));
    Assert.False (SliceId.TryParse (
      new byte[] { 0xFF, 0xFE }, out _
    ));
  }

  [Fact]
  public void TryParse_StringOverloadUsesSameValidation () {
    Assert.True (SliceId.TryParse (ValidUuid, out var id));
    Assert.Equal (ValidUuid, id.Format ());
    Assert.False (SliceId.TryParse ((string?)null, out _));
    Assert.False (SliceId.TryParse (ValidUuid + "\n", out _));
    Assert.False (SliceId.TryParse (ValidUuid.ToUpperInvariant (), out _));
  }

  [Fact]
  public void TryFromPath_DerivesUuidFromParentAndFileName () {
    string path = System.IO.Path.Combine (
      "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".md"
    );

    Assert.True (SliceId.TryFromPath (path, out var id));
    Assert.Equal (ValidUuid, id.Format ());
    Assert.True (SliceId.TryParse (ValidUuid, out var parsed));
    Assert.True (parsed.Equals (id));
  }

  [Fact]
  public void TryFromPath_RejectsInvalidPathsAndInvalidUuid () {
    const string invalidUuid = "550e8400-e29b-31d4-a716-446655440000";
    string invalidPath = System.IO.Path.Combine (
      "repo", "src", invalidUuid[..2], invalidUuid[2..] + ".md"
    );

    Assert.False (SliceId.TryFromPath (invalidPath, out _));
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", "550", "e8400-e29b-41d4-a716-446655440000"
          + ".md"
      ), out _
    ));
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "other", ValidUuid[..2], ValidUuid[2..] + ".md"
      ), out _
    ));
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".txt"
      ), out _
    ));
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".MD"
      ), out _
    ));
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "SRC", ValidUuid[..2], ValidUuid[2..] + ".md"
      ), out _
    ));
    Assert.False (SliceId.TryFromPath (null, out _));
    Assert.False (SliceId.TryFromPath ("", out _));
    Assert.False (SliceId.TryFromPath (
      System.IO.Path.Combine (
        "repo", "src", ValidUuid[..2], ValidUuid[2..] + ".md"
      ) + "\n", out _
    ));
  }
}
