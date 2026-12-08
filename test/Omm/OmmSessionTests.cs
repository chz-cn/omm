// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm.Sections;

using Xunit;

namespace Test;

public sealed class OmmSessionTests {
  [Fact]
  public void Create_WritesFrontMatterTitleAndNoSections () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (result, error) = session.Create ("记忆系统设计", "deepseek-v4-flash");

    Assert.Equal (OmmError.None, error);
    Assert.Equal ("记忆系统设计", result.Meta.Title);
    Assert.Equal ("deepseek-v4-flash", result.Meta.Identity);
    Assert.False (result.Meta.IsArchived);
    Assert.Empty (result.Sections.Keys);
  }

  [Fact]
  public void Create_BucketsFileByFirstTwoCharacters () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (result, _) = session.Create ("T", "p");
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

    var (result, _) = session.Create ("T", "p");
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

    var (result, _) = session.Create ("T", "p");
    string text = File.ReadAllText (session.GetPath (result.Meta.Id));

    Assert.DoesNotContain ("archived", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Create_PopulatesOneNamedSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (result, error) = session.Create ("T", "p", "意图", "验证迁移");

    Assert.Equal (OmmError.None, error);
    Assert.Equal ("验证迁移", result.Sections["意图"]);
    Assert.Null (result.Sections["决策"]);
    _ = Assert.Single (result.Sections.Keys);
  }

  [Fact]
  public void Create_AppendsUnknownSectionName () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (result, _) = session.Create ("T", "p", "性能", "很快");

    Assert.Equal (["性能"], result.Sections.Keys);
  }

  [Theory]
  [InlineData ("", "p")]
  [InlineData ("   ", "p")]
  [InlineData ("T", "")]
  [InlineData ("T", "   ")]
  [InlineData (null, "p")]
  [InlineData ("T", null)]
  public void Create_RejectsEmptyTitleOrIdentity (
    string? title,
    string? identity
  ) {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (_, error) = session.Create (title, identity);

    Assert.NotEqual (OmmError.None, error);
  }

  [Fact]
  public void Create_RejectsTitleWithLineBreak () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (_, error) = session.Create ("a\nb", "p");

    Assert.Equal (OmmError.TitleInvalid, error);
  }

  [Fact]
  public void Create_UsesUtcTimestamps () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (result, _) = session.Create ("T", "p");

    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      result.Meta.Created
    );
    Assert.Equal (result.Meta.Created, result.Meta.Updated);
  }

  [Fact]
  public void Create_RejectsContentWithHeadingLine () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (_, error) = session.Create (
      "T", "p", "意图", "正文\n\n## 伪节\n\n更多"
    );

    Assert.Equal (OmmError.ContentHasHeading, error);
  }

  [Fact]
  public void Append_AddsToExistingSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "进展", "第一行");
    var (appended, error) = session.Append (created.Meta.Id, "进展", "第二行");

    Assert.Equal (OmmError.None, error);
    Assert.Equal ("第一行\n\n第二行", appended.Sections["进展"]);
  }

  [Fact]
  public void Append_CreatesSectionWhenAbsent () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    var (appended, _) = session.Append (created.Meta.Id, "新节", "内容");

    Assert.Equal ("内容", appended.Sections["新节"]);
  }

  [Fact]
  public void Append_ToEmptySectionHasNoLeadingBlank () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    var (appended, _) = session.Append (created.Meta.Id, "意图", "内容");

    Assert.Equal ("内容", appended.Sections["意图"]);
  }

  [Fact]
  public void Append_TrimsBlankEdges () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    var (appended, _) = session.Append (created.Meta.Id, "进展", "\n\n内容\n\n");

    Assert.Equal ("内容", appended.Sections["进展"]);
  }

  [Fact]
  public void Append_RejectsNullContent () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");

    var (_, error) = session.Append (created.Meta.Id, "进展", null);

    Assert.Equal (OmmError.ContentNull, error);
  }

  [Fact]
  public void Append_RejectsContentWithHeadingLine () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");

    var (_, error) = session.Append (
      created.Meta.Id, "进展", "文本\n\n## 伪节\n\n更多"
    );

    Assert.Equal (OmmError.ContentHasHeading, error);
  }

  [Fact]
  public void Append_RejectsContentMergingIntoExistingSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "决策", "原有决策");

    var (_, error) = session.Append (
      created.Meta.Id, "进展", "文本\n\n## 决策\n\n混进来的"
    );

    Assert.Equal (OmmError.ContentHasHeading, error);

    var (reloaded, _) = session.Get (created.Meta.Id, "决策");

    Assert.Equal ("原有决策", reloaded.Sections["决策"]);
  }

  [Fact]
  public void Append_AcceptsTripleHashLine () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");

    var (appended, error) = session.Append (
      created.Meta.Id, "进展", "### 子标题\n\n正文"
    );

    Assert.Equal (OmmError.None, error);
    Assert.Equal ("### 子标题\n\n正文", appended.Sections["进展"]);
    Assert.Equal (1, appended.Sections.Count);
  }

  [Fact]
  public void Append_RejectsArchivedSession () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    var (_, error) = session.Append (created.Meta.Id, "进展", "x");

    Assert.Equal (OmmError.SessionArchived, error);
  }

  [Fact]
  public void Append_PersistsToDisk () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    _ = session.Append (created.Meta.Id, "进展", "落盘");

    var (reloaded, _) = session.Get (created.Meta.Id);

    Assert.Equal ("落盘", reloaded.Sections["进展"]);
  }

  [Fact]
  public void Append_KeepsCreatedAndRefreshesUpdated () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    var (appended, _) = session.Append (created.Meta.Id, "进展", "x");

    Assert.Equal (created.Meta.Created, appended.Meta.Created);
    Assert.True (
      string.CompareOrdinal (
        appended.Meta.Updated, created.Meta.Updated
      ) is >= 0
    );
  }

  [Fact]
  public void Get_ReturnsAllSections () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "意图", "验证");
    var (read, error) = session.Get (created.Meta.Id);

    Assert.Equal (OmmError.None, error);
    Assert.Equal (["意图"], read.Sections.Keys);
  }

  [Fact]
  public void Get_RestrictsToOneSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "意图", "验证");
    var (read, error) = session.Get (created.Meta.Id, "意图");

    Assert.Equal (OmmError.None, error);
    Assert.Equal (1, read.Sections.Count);
    Assert.Equal ("验证", read.Sections["意图"]);
  }

  [Fact]
  public void Get_RejectsUnknownSection () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");

    var (_, error) = session.Get (created.Meta.Id, "不存在");

    Assert.Equal (OmmError.SectionNotFound, error);
  }

  [Fact]
  public void Get_RejectsMissingSession () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (_, error) = session.Get (SessionId.New ());

    Assert.Equal (OmmError.SessionNotFound, error);
  }

  [Fact]
  public void Get_ReadsArchivedSession () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    var (read, error) = session.Get (created.Meta.Id);

    Assert.Equal (OmmError.None, error);
    Assert.True (read.Meta.IsArchived);
  }

  [Fact]
  public void List_IsEmptyForFreshRoot () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (sessions, error) = session.List ();

    Assert.Equal (OmmError.None, error);
    Assert.Empty (sessions);
  }

  [Fact]
  public void List_ReturnsEverySession () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    _ = session.Create ("甲", "p");
    _ = session.Create ("乙", "p");

    var (sessions, _) = session.List ();

    Assert.Equal (2, sessions.Count);
  }

  [Fact]
  public void List_IncludesArchivedSessions () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("甲", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    var (sessions, _) = session.List ();
    var only = Assert.Single (sessions);

    Assert.True (only.IsArchived);
  }

  [Fact]
  public void List_SkipsUnparseableFileNames () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    _ = session.Create ("甲", "p");

    string bucket = Path.Combine (root.Path, "sessions", "zz");
    _ = Directory.CreateDirectory (bucket);
    File.WriteAllText (Path.Combine (bucket, "not-an-id.md"), "x");

    var (sessions, error) = session.List ();

    Assert.Equal (OmmError.None, error);
    _ = Assert.Single (sessions);
  }

  [Fact]
  public void List_ReportsUnbound () {
    OmmSession unbound = default;

    var (sessions, error) = unbound.List ();

    Assert.Equal (OmmError.Unbound, error);
    Assert.Empty (sessions);
  }

  [Fact]
  public void Retitle_ReplacesHeading () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("旧标题", "p");
    var (edited, error) = session.Retitle (created.Meta.Id, "新标题");

    Assert.Equal (OmmError.None, error);
    Assert.Equal ("新标题", edited.Meta.Title);

    var (reopened, _) = session.Get (created.Meta.Id);

    Assert.Equal ("新标题", reopened.Meta.Title);
  }

  [Fact]
  public void Retitle_RejectsEmptyTitle () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    var (_, error) = session.Retitle (created.Meta.Id, "  ");

    Assert.Equal (OmmError.TitleInvalid, error);
  }

  [Fact]
  public void SetArchived_StampsTimestamp () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    var (archived, error) = session.SetArchived (created.Meta.Id, true);

    Assert.Equal (OmmError.None, error);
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

    var (created, _) = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);
    var (resumed, error) = session.SetArchived (created.Meta.Id, false);

    Assert.Equal (OmmError.None, error);
    Assert.False (resumed.Meta.IsArchived);

    string text = File.ReadAllText (session.GetPath (created.Meta.Id));

    Assert.DoesNotContain ("archived", text, StringComparison.Ordinal);
  }

  [Fact]
  public void SetArchived_RejectsDoubleArchive () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    var (_, error) = session.SetArchived (created.Meta.Id, true);

    Assert.Equal (OmmError.SessionAlreadyArchived, error);
  }

  [Fact]
  public void SetSection_ReplacesBody () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "意图", "旧");
    var (edited, error) = session.SetSection (created.Meta.Id, "意图", "新");

    Assert.Equal (OmmError.None, error);
    Assert.Equal ("新", edited.Sections["意图"]);
  }

  [Fact]
  public void SetSection_RejectsContentWithHeadingLine () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");

    var (_, error) = session.SetSection (
      created.Meta.Id, "意图", "正文\n\n## 伪节\n\n更多"
    );

    Assert.Equal (OmmError.ContentHasHeading, error);
  }

  [Fact]
  public void SetSection_EmptyContentKeepsHeading () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "意图", "内容");
    var (edited, _) = session.SetSection (created.Meta.Id, "意图", "");

    Assert.True (edited.Sections.ContainsKey ("意图"));
    Assert.Equal ("", edited.Sections["意图"]);
  }

  [Fact]
  public void RemoveSection_DropsHeadingAndBody () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "意图", "甲");
    _ = session.Append (created.Meta.Id, "决策", "乙");
    _ = session.Append (created.Meta.Id, "边界", "丙");
    _ = session.Append (created.Meta.Id, "进展", "丁");

    var (edited, error) = session.RemoveSection (created.Meta.Id, "决策");

    Assert.Equal (OmmError.None, error);
    Assert.False (edited.Sections.ContainsKey ("决策"));
    Assert.Equal (["意图", "边界", "进展"], edited.Sections.Keys);
  }

  [Fact]
  public void RemoveSection_MissingSectionIsNotAnError () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "意图", "甲");
    _ = session.Append (created.Meta.Id, "决策", "乙");

    var (edited, error) = session.RemoveSection (created.Meta.Id, "不存在");

    Assert.Equal (OmmError.None, error);
    Assert.Equal (2, edited.Sections.Count);
  }

  [Fact]
  public void RemoveSection_ThenReAddSurvivesRoundTrip () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p", "意图", "甲");

    _ = session.RemoveSection (created.Meta.Id, "意图");

    var (emptied, _) = session.Get (created.Meta.Id);

    Assert.Empty (emptied.Sections.Keys);

    _ = session.SetSection (created.Meta.Id, "意图", "回来了");

    var (reloaded, _) = session.Get (created.Meta.Id);

    Assert.Equal ("回来了", reloaded.Sections["意图"]);
  }

  [Theory]
  [InlineData ("Title")]
  [InlineData ("Section")]
  [InlineData ("Remove")]
  public void Archived_RejectsEveryMutation (string operation) {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);

    var error = operation switch {
      "Title" => session.Retitle (created.Meta.Id, "新").Error,
      "Section" => session.SetSection (created.Meta.Id, "意图", "x").Error,
      _ => session.RemoveSection (created.Meta.Id, "意图").Error,
    };

    Assert.Equal (OmmError.SessionArchived, error);
  }

  [Fact]
  public void Unarchive_ReopensForEditing () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, _) = session.Create ("T", "p");
    _ = session.SetArchived (created.Meta.Id, true);
    _ = session.SetArchived (created.Meta.Id, false);

    var (edited, error) = session.SetSection (created.Meta.Id, "意图", "活了");

    Assert.Equal (OmmError.None, error);
    Assert.Equal ("活了", edited.Sections["意图"]);
  }

  [Fact]
  public void GetStatus_CountsActiveAndArchived () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    _ = session.Create ("甲", "p");

    var (archived, _) = session.Create ("乙", "p");
    _ = session.SetArchived (archived.Meta.Id, true);

    var error = session.TryGetStatus (out var status);

    Assert.Equal (OmmError.None, error);
    Assert.Equal (2, status.Total);
    Assert.Equal (1, status.Active);
  }

  [Fact]
  public void GetStatus_ReportsPaths () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var error = session.TryGetStatus (out var status);

    Assert.Equal (OmmError.None, error);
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

    var error = OmmSession.TryOpen (missing, out _);

    Assert.Equal (OmmError.RootNotFound, error);
  }

  [Fact]
  public void Open_RejectsNullRoot () {
    var error = OmmSession.TryOpen (null, out _);

    Assert.Equal (OmmError.RootNotFound, error);
  }

  [Fact]
  public void Default_ReportsUnbound () {
    OmmSession unbound = default;

    Assert.Equal ("", unbound.Root);
    Assert.Equal ("", unbound.SessionsDirectory);
    Assert.Equal ("{unbound}", unbound.ToString ());
  }

  [Fact]
  public void Default_RejectsEveryMutation () {
    OmmSession unbound = default;

    Assert.Equal (OmmError.Unbound, unbound.Create ("T", "p").Error);
    Assert.Equal (OmmError.Unbound, unbound.Get (SessionId.New ()).Error);
    Assert.Equal (OmmError.Unbound, unbound.TryGetStatus (out _));
  }

  [Fact]
  public void GetPath_IsEmptyWhenUnbound () {
    OmmSession unbound = default;

    Assert.Equal ("", unbound.GetPath (SessionId.New ()));
  }

  [Fact]
  public void EndToEnd_PersistsThroughEveryOperation () {
    using var root = new MemoryRoot ();
    var session = root.Open ();

    var (created, error) = session.Create (
      "端到端", "deepseek-v4-flash", "意图", "验证迁移"
    );

    Assert.Equal (OmmError.None, error);

    var id = created.Meta.Id;

    Assert.Equal (
      OmmError.None,
      session.Append (id, "进展", "跑通第一轮").Error
    );
    Assert.Equal (
      OmmError.None,
      session.SetSection (id, "决策", "用 C# 重写").Error
    );
    Assert.Equal (OmmError.None, session.Retitle (id, "端到端改").Error);
    Assert.Equal (OmmError.None, session.SetArchived (id, true).Error);

    var (final, finalError) = session.Get (id);

    Assert.Equal (OmmError.None, finalError);
    Assert.Equal ("端到端改", final.Meta.Title);
    Assert.True (final.Meta.IsArchived);
    Assert.Equal ("验证迁移", final.Sections["意图"]);
    Assert.Equal ("跑通第一轮", final.Sections["进展"]);
    Assert.Equal ("用 C# 重写", final.Sections["决策"]);

    var statusError = session.TryGetStatus (out var status);

    Assert.Equal (OmmError.None, statusError);
    Assert.Equal (1, status.Total);
    Assert.Equal (0, status.Active);
  }
}
