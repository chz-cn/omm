// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

using Omm;

using Xunit;

namespace Test;

public sealed class SessionEditorTests {
  [Fact]
  public void Retitle_ReplacesHeading () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("旧标题", "p");
    var edited = editor.Retitle (created.Meta.Id, "新标题");

    Assert.Equal ("新标题", edited.Meta.Title);

    var read = new SessionReader (store).Get (created.Meta.Id);

    Assert.Equal ("新标题", read.Meta.Title);
  }

  [Fact]
  public void Retitle_PreservesSections () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("旧", "p", "意图", "验证");
    var edited = editor.Retitle (created.Meta.Id, "新");

    Assert.Equal ("验证", edited.Sections["意图"]);
  }

  [Theory]
  [InlineData ("")]
  [InlineData ("   ")]
  public void Retitle_RejectsEmptyTitle (string title) {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("旧", "p");

    _ = Assert.Throws<ArgumentException> (
      () => new SessionEditor (store).Retitle (created.Meta.Id, title));
  }

  [Fact]
  public void SetArchived_StampsTimestamp () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    var archived = editor.SetArchived (created.Meta.Id, true);

    Assert.True (archived.Meta.IsArchived);
    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      archived.Meta.Archived);
  }

  [Fact]
  public void SetArchived_WritesArchivedLine () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);

    string text = System.IO.File.ReadAllText (store.GetPath (created.Meta.Id));

    Assert.Contains ("archived: ", text, StringComparison.Ordinal);
  }

  [Fact]
  public void SetArchived_FalseRemovesLine () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);
    var resumed = editor.SetArchived (created.Meta.Id, false);

    Assert.False (resumed.Meta.IsArchived);
    Assert.Null (resumed.Meta.Archived);

    string text = System.IO.File.ReadAllText (store.GetPath (created.Meta.Id));

    Assert.DoesNotContain ("archived", text, StringComparison.Ordinal);
  }

  [Fact]
  public void SetArchived_RejectsDoubleArchive () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);

    _ = Assert.Throws<InvalidOperationException> (
      () => editor.SetArchived (created.Meta.Id, true));
  }

  [Fact]
  public void SetArchived_FalseOnActiveSessionIsNoOp () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    var resumed = editor.SetArchived (created.Meta.Id, false);

    Assert.False (resumed.Meta.IsArchived);
  }

  [Fact]
  public void SetSection_ReplacesBody () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p", "意图", "旧");
    var edited = editor.SetSection (created.Meta.Id, "意图", "新");

    Assert.Equal ("新", edited.Sections["意图"]);
  }

  [Fact]
  public void SetSection_CreatesUnknownSection () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    var edited = editor.SetSection (created.Meta.Id, "新节", "内容");

    Assert.Equal ("内容", edited.Sections["新节"]);
  }

  [Fact]
  public void SetSection_EmptyContentKeepsHeading () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p", "意图", "内容");
    var edited = editor.SetSection (created.Meta.Id, "意图", "");

    Assert.True (edited.Sections.ContainsKey ("意图"));
    Assert.Equal ("", edited.Sections["意图"]);
  }

  [Fact]
  public void SetSection_RejectsEmptySectionName () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p");

    _ = Assert.Throws<ArgumentException> (
      () => new SessionEditor (store).SetSection (created.Meta.Id, "", "x"));
  }

  [Fact]
  public void SetSection_RejectsArchivedSession () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);

    _ = Assert.Throws<InvalidOperationException> (
      () => editor.SetSection (created.Meta.Id, "意图", "x"));
  }

  [Fact]
  public void RemoveSection_DropsHeadingAndBody () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    var edited = editor.RemoveSection (created.Meta.Id, "决策");

    Assert.False (edited.Sections.ContainsKey ("决策"));
    Assert.Equal (
      ["意图", "边界", "进展"],
      edited.Sections.Keys);
  }

  [Fact]
  public void RemoveSection_MissingSectionIsNotAnError () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    var edited = editor.RemoveSection (created.Meta.Id, "不存在");

    Assert.Equal (4, edited.Sections.Count);
  }

  [Fact]
  public void RemoveSection_RejectsArchivedSession () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);

    _ = Assert.Throws<InvalidOperationException> (
      () => editor.RemoveSection (created.Meta.Id, "意图"));
  }

  [Fact]
  public void Retitle_RejectsArchivedSession () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);

    _ = Assert.Throws<InvalidOperationException> (
      () => editor.Retitle (created.Meta.Id, "新"));
  }

  [Fact]
  public void SetArchived_FalseOnArchivedSessionIsAllowed () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);
    var resumed = editor.SetArchived (created.Meta.Id, false);

    var edited = editor.SetSection (created.Meta.Id, "意图", "活了");

    Assert.Equal ("活了", edited.Sections["意图"]);
    Assert.False (resumed.Meta.IsArchived);
  }
}
