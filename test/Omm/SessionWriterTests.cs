// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm;

using Xunit;

namespace Test;

public sealed class SessionWriterTests {
  [Fact]
  public void Create_WritesFrontMatterTitleAndDefaultSections () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var result = writer.Create ("记忆系统设计", "deepseek-v4-flash");

    Assert.Equal ("记忆系统设计", result.Meta.Title);
    Assert.Equal ("deepseek-v4-flash", result.Meta.Identity);
    Assert.False (result.Meta.IsArchived);
    Assert.Equal (
      ["意图", "决策", "边界", "进展"],
      result.Sections.Keys);
  }

  [Fact]
  public void Create_BucketsFileByFirstTwoCharacters () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var result = writer.Create ("T", "p");
    string path = root.Store ().GetPath (result.Meta.Id);

    Assert.True (File.Exists (path));

    string text = result.Meta.Id.ToString ();

    Assert.Equal (text[..2], Path.GetFileName (Path.GetDirectoryName (path)));
    Assert.Equal (text[2..] + ".md", Path.GetFileName (path));
  }

  [Fact]
  public void Create_WritesExpectedFileLayout () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var result = writer.Create ("T", "p");
    string path = root.Store ().GetPath (result.Meta.Id);
    string[] lines = File.ReadAllLines (path);

    Assert.Equal ("---", lines[0]);
    Assert.Equal ("identity: p", lines[1]);
    Assert.StartsWith ("created: ", lines[2], StringComparison.Ordinal);
    Assert.StartsWith ("updated: ", lines[3], StringComparison.Ordinal);
    Assert.Equal ("---", lines[4]);
    Assert.Equal ("", lines[5]);
    Assert.Equal ("# T", lines[6]);
    Assert.Equal ("", lines[7]);
    Assert.Equal ("## 意图", lines[8]);
  }

  [Fact]
  public void Create_OmitsArchivedLine () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var result = writer.Create ("T", "p");
    string text = File.ReadAllText (root.Store ().GetPath (result.Meta.Id));

    Assert.DoesNotContain ("archived", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Create_PopulatesOneNamedSection () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var result = writer.Create ("T", "p", "意图", "验证迁移");

    Assert.Equal ("验证迁移", result.Sections["意图"]);
    Assert.Equal ("", result.Sections["决策"]);
  }

  [Fact]
  public void Create_AppendsUnknownSectionName () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var result = writer.Create ("T", "p", "性能", "很快");

    Assert.Equal (
      ["意图", "决策", "边界", "进展", "性能"],
      result.Sections.Keys);
    Assert.Equal ("很快", result.Sections["性能"]);
  }

  [Theory]
  [InlineData ("", "p")]
  [InlineData ("   ", "p")]
  [InlineData ("T", "")]
  [InlineData ("T", "   ")]
  public void Create_RejectsEmptyTitleOrIdentity (string title, string identity) {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    _ = Assert.Throws<ArgumentException> (
      () => writer.Create (title, identity));
  }

  [Fact]
  public void Create_RejectsEmptySectionName () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    _ = Assert.Throws<ArgumentException> (
      () => writer.Create ("T", "p", "", "x"));
  }

  [Fact]
  public void Create_UsesUtcTimestampsWithSecondPrecision () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var result = writer.Create ("T", "p");

    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      result.Meta.Created);
    Assert.Equal (result.Meta.Created, result.Meta.Updated);
  }

  [Fact]
  public void Append_AddsToExistingSection () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var created = writer.Create ("T", "p", "进展", "第一行");
    var appended = writer.Append (created.Meta.Id, "进展", "第二行");

    Assert.Equal ("第一行\n\n第二行", appended.Sections["进展"]);
  }

  [Fact]
  public void Append_CreatesSectionWhenAbsent () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var created = writer.Create ("T", "p");
    var appended = writer.Append (created.Meta.Id, "新节", "内容");

    Assert.Equal ("内容", appended.Sections["新节"]);
    Assert.Equal (
      ["意图", "决策", "边界", "进展", "新节"],
      appended.Sections.Keys);
  }

  [Fact]
  public void Append_ToEmptySectionDoesNotLeadingBlank () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var created = writer.Create ("T", "p");
    var appended = writer.Append (created.Meta.Id, "意图", "内容");

    Assert.Equal ("内容", appended.Sections["意图"]);
  }

  [Fact]
  public void Append_KeepsMultipleLines () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var created = writer.Create ("T", "p");
    var appended = writer.Append (
      created.Meta.Id, "进展", "第一行\n第二行");

    Assert.Equal ("第一行\n第二行", appended.Sections["进展"]);
  }

  [Fact]
  public void Append_TrimsBlankEdges () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var created = writer.Create ("T", "p");
    var appended = writer.Append (
      created.Meta.Id, "进展", "\n\n内容\n\n");

    Assert.Equal ("内容", appended.Sections["进展"]);
  }

  [Fact]
  public void Append_RejectsNullContent () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var created = writer.Create ("T", "p");

    _ = Assert.Throws<ArgumentNullException> (
      () => writer.Append (created.Meta.Id, "进展", null!));
  }

  [Fact]
  public void Append_RejectsEmptySectionName () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var created = writer.Create ("T", "p");

    _ = Assert.Throws<ArgumentException> (
      () => writer.Append (created.Meta.Id, "", "x"));
  }

  [Fact]
  public void Append_RejectsArchivedSession () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);

    _ = Assert.Throws<InvalidOperationException> (
      () => writer.Append (created.Meta.Id, "进展", "x"));
  }

  [Fact]
  public void Append_KeepsCreatedAndRefreshesUpdated () {
    using MemoryRoot root = new ();
    var writer = new SessionWriter (root.Store ());

    var created = writer.Create ("T", "p");
    var appended = writer.Append (created.Meta.Id, "进展", "x");

    Assert.Equal (created.Meta.Created, appended.Meta.Created);
    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      appended.Meta.Updated);
    Assert.True (
      string.CompareOrdinal (
        appended.Meta.Updated, created.Meta.Updated) >= 0);
  }

  [Fact]
  public void Append_PersistsToDisk () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p");
    _ = writer.Append (created.Meta.Id, "进展", "落盘");

    var reloaded = new SessionReader (store).Get (created.Meta.Id);

    Assert.Equal ("落盘", reloaded.Sections["进展"]);
  }
}
