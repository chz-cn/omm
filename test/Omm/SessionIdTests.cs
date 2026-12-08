// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using Omm.Sections;

using Xunit;

namespace Test;

public sealed class SessionIdTests {
  [Fact]
  public void New_ProducesLowercaseUuidV4 () {
    var id = SessionId.New ();

    string text = id.ToString ();

    Assert.Equal (36, text.Length);
    Assert.DoesNotContain (text, char.IsUpper);
    Assert.Equal ('4', text[14]);
    Assert.Contains (text[19], "89ab");
  }

  [Fact]
  public void New_ProducesDistinctValues ()
    => Assert.NotEqual (SessionId.New (), SessionId.New ());

  [Theory]
  [InlineData ("1f8ca348-01bf-46ae-abf6-5a7fc3c3ea1b")]
  [InlineData ("00000000-0000-4000-8000-000000000000")]
  [InlineData ("ffffffff-ffff-4fff-bfff-ffffffffffff")]
  public void TryParse_AcceptsLowercaseUuidV4 (string text) {
    Assert.True (SessionId.TryParse (text, out var id));
    Assert.Equal (text, id.ToString ());
  }

  [Theory]
  [InlineData ("00000000-0000-1000-8000-000000000000")]
  [InlineData ("0189d0e4-3f2a-7c81-9b00-000000000000")]
  [InlineData ("ffffffff-ffff-4fff-cfff-000000000000")]
  [InlineData ("1F8CA348-01BF-46AE-ABF6-5A7FC3C3EA1B")]
  [InlineData ("1f8ca34801bf46aeabf65a7fc3c3ea1b")]
  [InlineData ("")]
  [InlineData ("not-a-uuid")]
  [InlineData (null)]
  public void TryParse_RejectsEverythingElse (string? text)
    => Assert.False (SessionId.TryParse (text, out _));

  [Fact]
  public void TryParse_OnFailureYieldsDefault () {
    _ = SessionId.TryParse ("nope", out var id);

    Assert.Equal (default, id);
  }

  [Fact]
  public void Equality_ComparesValue () {
    const string Text = "1f8ca348-01bf-46ae-abf6-5a7fc3c3ea1b";

    _ = SessionId.TryParse (Text, out var left);
    _ = SessionId.TryParse (Text, out var right);

    Assert.True (left.Equals (right));
    Assert.False (left.Equals (default));
    Assert.Equal (left.GetHashCode (), right.GetHashCode ());
    Assert.Equal (left, right);
  }
}
