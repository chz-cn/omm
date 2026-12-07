// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm;

using Xunit;

namespace Test;

public sealed class OmmSessionTests {
  [Fact]
  public void Create_WritesFrontMatterTitleAndDefaultSections () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var result = session.Create ("记忆系统设计", "deepseek-v4-flash");

    Assert.Equal ("记忆系统设计", result.Meta.Title);
    Assert.Equal ("deepseek-v4-flash", result.Meta.Identity);
    Assert.False (result.Meta.IsArchived);
    Assert.Equal (
      ["意图", "决策", "边界", "进展"],
      result.Sections.Keys
    );
  }

  [Fact]
  public void Create_BucketsFileByFirstTwoCharacters () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var result = session.Create ("T", "p");
    string path = session.GetPath (result.Meta.Id);
    string text = result.Meta.Id.ToString ();

    Assert.True (File.Exists (path));
    Assert.Equal (text[..2], Path.GetFileName (Path.GetDirectoryName (path)));
    Assert.Equal (text[2..] + ".md", Path.GetFileName (path));
  }

  [Fact]
  public void Create_WritesExpectedFileLayout () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var result = session.Create ("T", "p");
    string[] lines = File.ReadAllLines (session.GetPath (result.Meta.Id));

    Assert.Equal ("---", lines[0]);
    Assert.Equal ("identity: p", lines[1]);
    Assert.StartsWith ("created: ", lines[2], StringComparison.Ordinal);
    Assert.StartsWith ("updated: ", lines[3], StringComparison.Ordinal);
    Assert.Equal ("---", lines[4]);
    Assert.Equal ("", lines[5]);
    Assert.Equal ("# T", lines[6]);
  }

  [Fact]
  public void Create_OmitsArchivedLine () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var result = session.Create ("T", "p");
    string text = File.ReadAllText (session.GetPath (result.Meta.Id));

    Assert.DoesNotContain ("archived", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Create_PopulatesOneNamedSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var result = session.Create ("T", "p", "意图", "验证迁移");

    Assert.Equal ("验证迁移", result.Sections["意图"]);
    Assert.Equal ("", result.Sections["决策"]);
  }

  [Fact]
  public void Create_AppendsUnknownSectionName () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var result = session.Create ("T", "p", "性能", "很快");

    Assert.Equal (
      ["意图", "决策", "边界", "进展", "性能"],
      result.Sections.Keys
    );
  }

  [Theory]
  [InlineData ("", "p")]
  [InlineData ("   ", "p")]
  [InlineData ("T", "")]
  [InlineData ("T", "   ")]
  public void Create_RejectsEmptyTitleOrIdentity (
    string title,
    string identity
  ) {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    _ = Assert.Throws<ArgumentException> (
      () => session.Create (title, identity)
    );
  }

  [Fact]
  public void Create_UsesUtcTimestamps () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var result = session.Create ("T", "p");

    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      result.Meta.Created
    );
    Assert.Equal (result.Meta.Created, result.Meta.Updated);
  }

  [Fact]
  public void Append_AddsToExistingSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p", "进展", "第一行");
    var appended = session.Append (created.Meta.Id, "进展", "第二行");

    Assert.Equal ("第一行\n\n第二行", appended.Sections["进展"]);
  }

  [Fact]
  public void Append_CreatesSectionWhenAbsent () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    var appended = session.Append (created.Meta.Id, "新节", "内容");

    Assert.Equal ("内容", appended.Sections["新节"]);
  }

  [Fact]
  public void Append_ToEmptySectionHasNoLeadingBlank () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    var appended = session.Append (created.Meta.Id, "意图", "内容");

    Assert.Equal ("内容", appended.Sections["意图"]);
  }

  [Fact]
  public void Append_TrimsBlankEdges () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    var appended = session.Append (created.Meta.Id, "进展", "\n\n内容\n\n");

    Assert.Equal ("内容", appended.Sections["进展"]);
  }

  [Fact]
  public void Append_RejectsNullContent () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");

    _ = Assert.Throws<ArgumentNullException> (
      () => session.Append (created.Meta.Id, "进展", null!)
    );
  }

  [Fact]
  public void Append_RejectsArchivedSession () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    _ = Assert.Throws<InvalidOperationException> (
      () => session.Append (created.Meta.Id, "进展", "x")
    );
  }

  [Fact]
  public void Append_PersistsToDisk () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    _ = session.Append (created.Meta.Id, "进展", "落盘");

    var reloaded = session.Get (created.Meta.Id);

    Assert.Equal ("落盘", reloaded.Sections["进展"]);
  }

  [Fact]
  public void Append_KeepsCreatedAndRefreshesUpdated () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    var appended = session.Append (created.Meta.Id, "进展", "x");

    Assert.Equal (created.Meta.Created, appended.Meta.Created);
    Assert.True (
      string.CompareOrdinal (
        appended.Meta.Updated, created.Meta.Updated) >= 0
    );
  }

  [Fact]
  public void Get_ReturnsAllSections () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p", "意图", "验证");
    var read = session.Get (created.Meta.Id);

    Assert.Equal (
      ["意图", "决策", "边界", "进展"],
      read.Sections.Keys
    );
  }

  [Fact]
  public void Get_RestrictsToOneSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p", "意图", "验证");
    var read = session.Get (created.Meta.Id, "意图");

    Assert.Equal (1, read.Sections.Count);
    Assert.Equal ("验证", read.Sections["意图"]);
  }

  [Fact]
  public void Get_RejectsUnknownSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");

    var error = Assert.Throws<InvalidOperationException> (
      () => session.Get (created.Meta.Id, "不存在")
    );

    Assert.Contains ("现有节", error.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void Get_RejectsMissingSession () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    _ = Assert.Throws<InvalidOperationException> (
      () => session.Get (SessionId.New ())
    );
  }

  [Fact]
  public void Get_ReadsArchivedSession () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    var read = session.Get (created.Meta.Id);

    Assert.True (read.Meta.IsArchived);
  }

  [Fact]
  public void List_IsEmptyForFreshRoot () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    Assert.Empty (session.List ());
  }

  [Fact]
  public void List_ReturnsEverySession () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    _ = session.Create ("甲", "p");
    _ = session.Create ("乙", "p");

    Assert.Equal (2, session.List ().Count);
  }

  [Fact]
  public void List_IncludesArchivedSessions () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("甲", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    var only = Assert.Single (session.List ());

    Assert.True (only.IsArchived);
  }

  [Fact]
  public void Retitle_ReplacesHeading () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("旧标题", "p");
    var edited = session.Retitle (created.Meta.Id, "新标题");

    Assert.Equal ("新标题", edited.Meta.Title);
    Assert.Equal ("新标题", session.Get (created.Meta.Id).Meta.Title);
  }

  [Fact]
  public void SetArchived_StampsTimestamp () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    var archived = session.SetArchived (created.Meta.Id, true);

    Assert.True (archived.Meta.IsArchived);
    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      archived.Meta.Archived
    );
  }

  [Fact]
  public void SetArchived_FalseRemovesLine () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);
    var resumed = session.SetArchived (created.Meta.Id, false);

    Assert.False (resumed.Meta.IsArchived);

    string text = File.ReadAllText (session.GetPath (created.Meta.Id));

    Assert.DoesNotContain ("archived", text, StringComparison.Ordinal);
  }

  [Fact]
  public void SetArchived_RejectsDoubleArchive () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    _ = Assert.Throws<InvalidOperationException> (
      () => session.SetArchived (created.Meta.Id, true)
    );
  }

  [Fact]
  public void SetSection_ReplacesBody () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p", "意图", "旧");
    var edited = session.SetSection (created.Meta.Id, "意图", "新");

    Assert.Equal ("新", edited.Sections["意图"]);
  }

  [Fact]
  public void SetSection_EmptyContentKeepsHeading () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p", "意图", "内容");
    var edited = session.SetSection (created.Meta.Id, "意图", "");

    Assert.True (edited.Sections.ContainsKey ("意图"));
    Assert.Equal ("", edited.Sections["意图"]);
  }

  [Fact]
  public void RemoveSection_DropsHeadingAndBody () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    var edited = session.RemoveSection (created.Meta.Id, "决策");

    Assert.False (edited.Sections.ContainsKey ("决策"));
    Assert.Equal (["意图", "边界", "进展"], edited.Sections.Keys);
  }

  [Fact]
  public void RemoveSection_MissingSectionIsNotAnError () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    var edited = session.RemoveSection (created.Meta.Id, "不存在");

    Assert.Equal (4, edited.Sections.Count);
  }

  [Theory]
  [InlineData ("Title")]
  [InlineData ("Section")]
  [InlineData ("Remove")]
  public void Archived_RejectsEveryMutation (string operation) {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    _ = Assert.Throws<InvalidOperationException> (() => {
      return operation switch {
        "Title" => session.Retitle (created.Meta.Id, "新"),
        "Section" => session.SetSection (created.Meta.Id, "意图", "x"),
        _ => session.RemoveSection (created.Meta.Id, "意图"),
      };
    });
  }

  [Fact]
  public void Unarchive_ReopensForEditing () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);
    _ = session.SetArchived (created.Meta.Id, false);

    var edited = session.SetSection (created.Meta.Id, "意图", "活了");

    Assert.Equal ("活了", edited.Sections["意图"]);
  }

  [Fact]
  public void GetStatus_CountsActiveAndArchived () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    _ = session.Create ("甲", "p");

    var archived = session.Create ("乙", "p");
    _ = session.SetArchived (archived.Meta.Id, true);

    var status = session.GetStatus ();

    Assert.Equal (2, status.Total);
    Assert.Equal (1, status.Active);
  }

  [Fact]
  public void GetStatus_ReportsPaths () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var status = session.GetStatus ();

    Assert.Equal (root.Path, status.Root);
    Assert.Equal ("", status.ConfigPath);
    Assert.Equal (
      Path.Combine (root.Path, "sessions"),
      status.SessionsDirectory
    );
  }

  [Fact]
  public void Open_RejectsMissingRoot () {
    string missing = Path.Combine (
      Path.GetTempPath (), "omm-missing-" + Guid.NewGuid ().ToString ("N")
    );

    _ = Assert.Throws<DirectoryNotFoundException> (
      () => OmmSession.Open (missing)
    );
  }

  [Fact]
  public void Default_ThrowsOnUse () {
    OmmSession unbound = default;

    _ = Assert.Throws<InvalidOperationException> (() => unbound.Root);
  }

  [Fact]
  public void EndToEnd_PersistsThroughEveryOperation () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var created = session.Create (
      "端到端", "deepseek-v4-flash", "意图", "验证迁移"
    );

    var id = created.Meta.Id;

    _ = session.Append (id, "进展", "跑通第一轮");
    _ = session.SetSection (id, "决策", "用 C# 重写");
    _ = session.Retitle (id, "端到端改");
    _ = session.SetArchived (id, true);

    var final = session.Get (id);

    Assert.Equal ("端到端改", final.Meta.Title);
    Assert.True (final.Meta.IsArchived);
    Assert.Equal ("验证迁移", final.Sections["意图"]);
    Assert.Equal ("跑通第一轮", final.Sections["进展"]);
    Assert.Equal ("用 C# 重写", final.Sections["决策"]);
    Assert.Equal (1, session.GetStatus ().Total);
    Assert.Equal (0, session.GetStatus ().Active);
  }
}
