// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Generic;
using System.Linq;

using Omm;

using Xunit;

namespace Test;

public sealed class SectionCollectionTests {
  [Fact]
  public void New_IsEmpty () {
    var sections = new SectionCollection ();

    Assert.Empty (sections);
  }

  [Fact]
  public void Set_KeepsInsertionOrder () {
    var sections = new SectionCollection ();

    sections.Set ("甲", "1");
    sections.Set ("乙", "2");
    sections.Set ("丙", "3");

    Assert.Equal (["甲", "乙", "丙"], sections.Keys);
  }

  [Fact]
  public void Set_ReplacesExistingBody () {
    var sections = new SectionCollection ();

    sections.Set ("甲", "旧");
    sections.Set ("甲", "新");

    _ = Assert.Single (sections);
    Assert.Equal ("新", sections["甲"]);
  }

  [Fact]
  public void Set_MatchesNamesCaseInsensitively () {
    var sections = new SectionCollection ();

    sections.Set ("Case", "1");
    sections.Set ("case", "2");

    _ = Assert.Single (sections);
    Assert.Equal ("2", sections["CASE"]);
  }

  [Fact]
  public void Set_AdoptsTheLatestSpelling () {
    var sections = new SectionCollection ();

    sections.Set ("Case", "1");
    sections.Set ("case", "2");

    Assert.Equal ("case", sections.Keys.Single ());
  }

  [Fact]
  public void Set_TreatsUnicodeNamesAsWhole () {
    var sections = new SectionCollection ();

    sections.Set ("意图", "验证迁移");

    Assert.True (sections.ContainsKey ("意图"));
    Assert.Equal ("验证迁移", sections["意图"]);
  }

  [Fact]
  public void Remove_DropsSectionAndKeepsOrder () {
    var sections = new SectionCollection ();

    sections.Set ("甲", "1");
    sections.Set ("乙", "2");
    sections.Set ("丙", "3");
    sections.Remove ("乙");

    Assert.Equal (["甲", "丙"], sections.Keys);
    Assert.False (sections.ContainsKey ("乙"));
  }

  [Fact]
  public void Remove_MatchesCaseInsensitively () {
    var sections = new SectionCollection ();

    sections.Set ("Case", "1");
    sections.Remove ("CASE");

    Assert.Empty (sections);
  }

  [Theory]
  [InlineData ("乙")]
  [InlineData ("")]
  [InlineData ("  ")]
  public void Remove_MissingSectionIsNotAnError (string name) {
    var sections = new SectionCollection ();

    sections.Set ("甲", "1");
    sections.Set ("丙", "2");
    sections.Remove (name);

    Assert.Equal (2, sections.Count);
  }

  [Fact]
  public void TryGetValue_ReportsPresence () {
    var sections = new SectionCollection ();

    sections.Set ("甲", "正文");

    Assert.True (sections.TryGetValue ("甲", out string? body));
    Assert.Equal ("正文", body);
    Assert.False (sections.TryGetValue ("乙", out _));
  }

  [Fact]
  public void Indexer_ThrowsForMissingName () {
    var sections = new SectionCollection ();

    sections.Set ("甲", "1");

    _ = Assert.Throws<KeyNotFoundException> (() => sections["乙"]);
  }

  [Fact]
  public void Enumeration_PairsNamesWithBodies () {
    var sections = new SectionCollection ();

    sections.Set ("甲", "1");
    sections.Set ("乙", "2");

    List<KeyValuePair<string, string>> pairs = [.. sections];

    Assert.Equal (2, pairs.Count);
    Assert.Equal ("甲", pairs[0].Key);
    Assert.Equal ("1", pairs[0].Value);
    Assert.Equal ("乙", pairs[1].Key);
    Assert.Equal ("2", pairs[1].Value);
  }
}
