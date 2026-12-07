// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

using Omm;

using Xunit;

namespace Test;

public sealed class SessionReaderTests {
  [Fact]
  public void List_IsEmptyForFreshRoot () {
    using MemoryRoot root = new ();
    var reader = new SessionReader (root.Store ());

    Assert.Empty (reader.List ());
  }

  [Fact]
  public void List_ReturnsEverySession () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    _ = writer.Create ("甲", "p");
    _ = writer.Create ("乙", "p");

    var sessions = new SessionReader (store).List ();

    Assert.Equal (2, sessions.Count);
  }

  [Fact]
  public void List_IncludesArchivedSessions () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("甲", "p");
    _ = editor.SetArchived (created.Meta.Id, true);

    var sessions = new SessionReader (store).List ();

    var only = Assert.Single (sessions);

    Assert.True (only.IsArchived);
  }

  [Fact]
  public void List_CarriesMetadataOnly () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    _ = writer.Create ("甲", "p");

    var meta = new SessionReader (store).List ()[0];

    Assert.Equal ("甲", meta.Title);
    Assert.Equal ("p", meta.Identity);
    Assert.False (meta.IsArchived);
  }

  [Fact]
  public void Get_ReturnsAllSections () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p", "意图", "验证");
    var read = new SessionReader (store).Get (created.Meta.Id);

    Assert.Equal (
      ["意图", "决策", "边界", "进展"],
      read.Sections.Keys);
    Assert.Equal ("验证", read.Sections["意图"]);
  }

  [Fact]
  public void Get_RestrictsToOneSection () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p", "意图", "验证");
    var read = new SessionReader (store).Get (
      created.Meta.Id, "意图");

    _ = Assert.Single (read.Sections);
    Assert.Equal ("验证", read.Sections["意图"]);
  }

  [Fact]
  public void Get_RejectsUnknownSection () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p");

    var error = Assert.Throws<InvalidOperationException> (
      () => new SessionReader (store).Get (created.Meta.Id, "不存在"));

    Assert.Contains ("现有节", error.Message, StringComparison.Ordinal);
  }

  [Fact]
  public void Get_RejectsEmptySectionName () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p");

    _ = Assert.Throws<ArgumentException> (
      () => new SessionReader (store).Get (created.Meta.Id, ""));
  }

  [Fact]
  public void Get_RejectsMissingSession () {
    using MemoryRoot root = new ();
    var reader = new SessionReader (root.Store ());

    _ = Assert.Throws<InvalidOperationException> (
      () => reader.Get (SessionId.New ()));
  }

  [Fact]
  public void Get_ReadsArchivedSession () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    var created = writer.Create ("T", "p");
    _ = editor.SetArchived (created.Meta.Id, true);

    var read = new SessionReader (store).Get (created.Meta.Id);

    Assert.True (read.Meta.IsArchived);
    Assert.NotNull (read.Meta.Archived);
  }

  [Fact]
  public void Get_RecoversTitleFromHeading () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("原标题", "p");
    var read = new SessionReader (store).Get (created.Meta.Id);

    Assert.Equal ("原标题", read.Meta.Title);
  }
}
