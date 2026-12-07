// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

using Omm;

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
  public void Parse_AcceptsLowercaseUuidV4 (string text)
    => Assert.Equal (text, SessionId.Parse (text).ToString ());

  [Theory]
  [InlineData ("00000000-0000-1000-8000-000000000000")]
  [InlineData ("0189d0e4-3f2a-7c81-9b00-000000000000")]
  [InlineData ("ffffffff-ffff-4fff-cfff-000000000000")]
  [InlineData ("1F8CA348-01BF-46AE-ABF6-5A7FC3C3EA1B")]
  [InlineData ("1f8ca34801bf46aeabf65a7fc3c3ea1b")]
  [InlineData ("")]
  [InlineData ("not-a-uuid")]
  public void Parse_RejectsEverythingElse (string text)
    => Assert.Throws<ArgumentException> (() => SessionId.Parse (text));

  [Fact]
  public void Parse_RejectsNull ()
    => Assert.Throws<ArgumentException> (() => SessionId.Parse (null));

  [Theory]
  [InlineData ("1f8ca348-01bf-46ae-abf6-5a7fc3c3ea1b", true)]
  [InlineData ("1F8CA348-01BF-46AE-ABF6-5A7FC3C3EA1B", false)]
  [InlineData ("", false)]
  [InlineData (null, false)]
  public void TryParse_ReportsValidity (string? text, bool expected)
    => Assert.Equal (expected, SessionId.TryParse (text, out _));

  [Fact]
  public void Equality_ComparesValue () {
    const string Text = "1f8ca348-01bf-46ae-abf6-5a7fc3c3ea1b";

    var left = SessionId.Parse (Text);
    var right = SessionId.Parse (Text);

    Assert.True (left == right);
    Assert.False (left != right);
    Assert.Equal (left.GetHashCode (), right.GetHashCode ());
    Assert.Equal (left, right);
  }
}
