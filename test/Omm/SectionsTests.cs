// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;

using Omm;

using Xunit;

namespace Test;

public sealed class SectionsTests {
  [Fact]
  public void Default_IsEmpty () {
    Sections sections = default;

    Assert.Equal (0, sections.Count);
    Assert.True (sections.IsEmpty);
    Assert.Empty (sections.Keys);
  }

  [Fact]
  public void Set_KeepsInsertionOrder () {
    var sections = new Sections ();

    sections.Set ("甲", "1");
    sections.Set ("乙", "2");
    sections.Set ("丙", "3");

    Assert.Equal (["甲", "乙", "丙"], sections.Keys);
  }

  [Fact]
  public void Set_ReplacesExistingBody () {
    var sections = new Sections ();

    sections.Set ("甲", "旧");
    sections.Set ("甲", "新");

    Assert.Equal (1, sections.Count);
    Assert.Equal ("新", sections["甲"]);
  }

  [Fact]
  public void Set_MatchesNamesCaseInsensitively () {
    var sections = new Sections ();

    sections.Set ("Case", "1");
    sections.Set ("case", "2");

    Assert.Equal (1, sections.Count);
    Assert.Equal ("2", sections["CASE"]);
  }

  [Fact]
  public void Set_AdoptsTheLatestSpelling () {
    var sections = new Sections ();

    sections.Set ("Case", "1");
    sections.Set ("case", "2");

    Assert.Equal ("case", sections.Keys.Single ());
  }

  [Fact]
  public void Set_HandlesUnicodeNames () {
    var sections = new Sections ();

    sections.Set ("意图", "验证迁移");

    Assert.True (sections.ContainsKey ("意图"));
    Assert.Equal ("验证迁移", sections["意图"]);
  }

  [Fact]
  public void Remove_DropsSectionAndKeepsOrder () {
    var sections = new Sections ();

    sections.Set ("甲", "1");
    sections.Set ("乙", "2");
    sections.Set ("丙", "3");
    sections.Remove ("乙");

    Assert.Equal (["甲", "丙"], sections.Keys);
    Assert.False (sections.ContainsKey ("乙"));
  }

  [Fact]
  public void Remove_MatchesCaseInsensitively () {
    var sections = new Sections ();

    sections.Set ("Case", "1");
    sections.Remove ("CASE");

    Assert.Equal (0, sections.Count);
  }

  [Theory]
  [InlineData ("乙")]
  [InlineData ("")]
  [InlineData ("  ")]
  public void Remove_MissingSectionIsNotAnError (string name) {
    var sections = new Sections ();

    sections.Set ("甲", "1");
    sections.Set ("丙", "2");
    sections.Remove (name);

    Assert.Equal (2, sections.Count);
  }

  [Fact]
  public void Remove_AgainstDefaultDoesNothing () {
    Sections sections = default;

    sections.Remove ("甲");

    Assert.Equal (0, sections.Count);
  }

  [Fact]
  public void TryGetValue_ReportsPresence () {
    var sections = new Sections ();

    sections.Set ("甲", "正文");

    Assert.True (sections.TryGetValue ("甲", out string? body));
    Assert.Equal ("正文", body);
    Assert.False (sections.TryGetValue ("乙", out _));
  }

  [Fact]
  public void Indexer_ThrowsForMissingName () {
    var sections = new Sections ();

    sections.Set ("甲", "1");

    _ = Assert.Throws<KeyNotFoundException> (() => sections["乙"]);
  }

  [Fact]
  public void ToList_PairsNamesWithBodies () {
    var sections = new Sections ();

    sections.Set ("甲", "1");
    sections.Set ("乙", "2");

    var pairs = sections.ToList ();

    Assert.Equal (2, pairs.Count);
    Assert.Equal ("甲", pairs[0].Key);
    Assert.Equal ("1", pairs[0].Value);
    Assert.Equal ("乙", pairs[1].Key);
    Assert.Equal ("2", pairs[1].Value);
  }

  [Fact]
  public void ToList_OnDefaultReturnsEmpty () {
    Sections sections = default;

    Assert.Empty (sections.ToList ());
  }

  [Fact]
  public void ToList_IsDetachedFromLaterMutation () {
    var sections = new Sections ();

    sections.Set ("甲", "1");

    var snapshot = sections.ToList ();

    sections.Set ("乙", "2");

    _ = Assert.Single (snapshot);
  }

  [Fact]
  public void Set_RejectsNullName () {
    var sections = new Sections ();

    _ = Assert.Throws<ArgumentNullException> (
      () => sections.Set (null!, "x")
    );
  }

  [Fact]
  public void Set_RejectsNullContent () {
    var sections = new Sections ();

    _ = Assert.Throws<ArgumentNullException> (
      () => sections.Set ("甲", null!)
    );
  }
}
