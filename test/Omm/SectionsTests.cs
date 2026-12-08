// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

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

    _ = sections.Set ("甲", "1");
    _ = sections.Set ("乙", "2");
    _ = sections.Set ("丙", "3");

    Assert.Equal (["甲", "乙", "丙"], sections.Keys);
  }

  [Fact]
  public void Set_ReplacesExistingBody () {
    var sections = new Sections ();

    _ = sections.Set ("甲", "旧");
    _ = sections.Set ("甲", "新");

    Assert.Equal (1, sections.Count);
    Assert.Equal ("新", sections["甲"]);
  }

  [Fact]
  public void Set_TreatsDifferentCasingAsSeparateSections () {
    var sections = new Sections ();

    _ = sections.Set ("Case", "1");
    _ = sections.Set ("case", "2");

    Assert.Equal (2, sections.Count);
    Assert.Equal ("1", sections["Case"]);
    Assert.Equal ("2", sections["case"]);
    Assert.Null (sections["CASE"]);
  }

  [Fact]
  public void Set_HandlesUnicodeNames () {
    var sections = new Sections ();

    _ = sections.Set ("意图", "验证迁移");

    Assert.True (sections.ContainsKey ("意图"));
    Assert.Equal ("验证迁移", sections["意图"]);
  }

  [Fact]
  public void Remove_DropsSectionAndKeepsOrder () {
    var sections = new Sections ();

    _ = sections.Set ("甲", "1");
    _ = sections.Set ("乙", "2");
    _ = sections.Set ("丙", "3");
    _ = sections.Remove ("乙");

    Assert.Equal (["甲", "丙"], sections.Keys);
    Assert.False (sections.ContainsKey ("乙"));
  }

  [Fact]
  public void Remove_RequiresTheExactName () {
    var sections = new Sections ();

    _ = sections.Set ("Case", "1");
    _ = sections.Remove ("CASE");

    Assert.Equal (1, sections.Count);
    Assert.True (sections.ContainsKey ("Case"));
  }

  [Theory]
  [InlineData ("乙")]
  public void Remove_MissingSectionIsNotAnError (string name) {
    var sections = new Sections ();

    _ = sections.Set ("甲", "1");
    _ = sections.Set ("丙", "2");

    Assert.Equal (OmmError.None, sections.Remove (name));
    Assert.Equal (2, sections.Count);
  }

  [Fact]
  public void Remove_AgainstDefaultDoesNothing () {
    Sections sections = default;

    var error = sections.Remove ("甲");

    Assert.Equal (OmmError.None, error);
    Assert.Equal (0, sections.Count);
  }

  [Fact]
  public void TryGetValue_ReportsPresence () {
    var sections = new Sections ();

    _ = sections.Set ("甲", "正文");

    Assert.True (sections.TryGetValue ("甲", out string? body));
    Assert.Equal ("正文", body);
    Assert.False (sections.TryGetValue ("乙", out _));
  }

  [Fact]
  public void Indexer_ReturnsNullForMissingName () {
    var sections = new Sections ();

    _ = sections.Set ("甲", "1");

    Assert.Null (sections["乙"]);
    Assert.Null (sections[null]);
  }

  [Fact]
  public void Indexer_ReturnsNullOnDefault () {
    Sections sections = default;

    Assert.Null (sections["甲"]);
  }

  [Fact]
  public void Keys_HoldNamesInFileOrder () {
    var sections = new Sections ();

    _ = sections.Set ("甲", "1");
    _ = sections.Set ("乙", "2");

    Assert.Equal (["甲", "乙"], sections.Keys);
    Assert.Equal ("1", sections["甲"]);
    Assert.Equal ("2", sections["乙"]);
  }

  [Fact]
  public void Keys_OnDefaultAreEmpty () {
    Sections sections = default;

    Assert.Empty (sections.Keys);
  }

  [Fact]
  public void Remove_LeavesOtherSectionsIntact () {
    var sections = new Sections ();

    _ = sections.Set ("甲", "1");

    _ = sections.Remove ("甲");
    _ = sections.Set ("乙", "2");

    _ = Assert.Single (sections.Keys);
    Assert.Null (sections["甲"]);
  }

  [Fact]
  public void Set_RejectsNullName () {
    var sections = new Sections ();

    Assert.Equal (OmmError.SectionNameInvalid, sections.Set (null, "x"));
  }

  [Fact]
  public void Set_RejectsNullContent () {
    var sections = new Sections ();

    Assert.Equal (OmmError.ContentNull, sections.Set ("甲", null));
  }

  [Theory]
  [InlineData ("")]
  [InlineData ("   ")]
  [InlineData ("甲\n乙")]
  [InlineData ("甲\r乙")]
  public void Set_RejectsUnwritableNames (string name) {
    var sections = new Sections ();

    Assert.Equal (
      OmmError.SectionNameInvalid, sections.Set (name, "x")
    );
  }

  [Fact]
  public void Set_RejectsNothingOnEmptyContent () {
    var sections = new Sections ();

    Assert.Equal (OmmError.None, sections.Set ("甲", ""));
    Assert.Equal ("", sections["甲"]);
  }

  [Fact]
  public void Set_OnDefaultInitializesBackingStorage () {
    Sections sections = default;

    Assert.Equal (OmmError.None, sections.Set ("甲", "1"));
    Assert.Equal (1, sections.Count);
    Assert.Equal ("1", sections["甲"]);
  }
}
