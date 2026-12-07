// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm;

using Xunit;

namespace Test;

public sealed class SessionDocumentTests {
  [Fact]
  public void Read_ParsesFrontMatterAndSections () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p", "意图", "验证");
    string path = store.GetPath (created.Meta.Id);

    var document = SessionDocument.Read (
      path, created.Meta.Id);

    Assert.Equal ("p", document.FrontMatter["identity"]);
    Assert.Equal ("T", document.GetTitle ());
    Assert.False (document.IsArchived);
    Assert.Equal (
      ["意图", "决策", "边界", "进展"],
      document.Sections.Keys);
  }

  [Fact]
  public void Read_RejectsMissingFile () {
    using MemoryRoot root = new ();

    _ = Assert.Throws<InvalidOperationException> (
      () => SessionDocument.Read (
        Path.Combine (root.Path, "absent.md"), SessionId.New ()));
  }

  [Fact]
  public void Read_RejectsEmptyFile () {
    using MemoryRoot root = new ();
    string path = Path.Combine (root.Path, "empty.md");

    File.WriteAllText (path, "");

    _ = Assert.Throws<InvalidOperationException> (
      () => SessionDocument.Read (path, SessionId.New ()));
  }

  [Fact]
  public void Read_HandlesFileWithoutFrontMatter () {
    using MemoryRoot root = new ();
    string path = Path.Combine (root.Path, "plain.md");

    File.WriteAllText (path, "# 标题\n\n## 节\n\n正文");

    var document = SessionDocument.Read (path, SessionId.New ());

    Assert.Equal ("标题", document.GetTitle ());
    Assert.Equal ("正文", document.Sections["节"]);
  }

  [Fact]
  public void Read_TreatsEmptyArtifactAsAbsent () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p");
    string path = store.GetPath (created.Meta.Id);

    // An empty archive value must not count as archived.
    string text = File.ReadAllText (path);
    File.WriteAllText (
      path,
      text.Replace (
        "---\n\n# T",
        "archived:\n---\n\n# T",
        StringComparison.Ordinal));

    var document = SessionDocument.Read (path, created.Meta.Id);

    Assert.False (document.IsArchived);
  }

  [Fact]
  public void Write_IsIdempotent () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p", "意图", "验证");
    string path = store.GetPath (created.Meta.Id);

    var first = SessionDocument.Read (path, created.Meta.Id);
    first.Write ();
    string once = File.ReadAllText (path);

    var second = SessionDocument.Read (path, created.Meta.Id);
    second.Write ();
    string twice = File.ReadAllText (path);

    Assert.Equal (once, twice);
  }

  [Fact]
  public void Write_EndsWithoutTrailingBlank () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p", "意图", "验证");
    string text = File.ReadAllText (store.GetPath (created.Meta.Id));

    Assert.False (text.EndsWith ('\n'));
    Assert.DoesNotContain ("\r", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Write_UsesLineFeedOnly () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p", "意图", "正文");
    string text = File.ReadAllText (store.GetPath (created.Meta.Id));

    Assert.Contains ("\n", text, StringComparison.Ordinal);
    Assert.DoesNotContain ("\r", text, StringComparison.Ordinal);
  }

  [Fact]
  public void Save_RefreshesUpdated () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("T", "p");
    string path = store.GetPath (created.Meta.Id);

    var document = SessionDocument.Read (path, created.Meta.Id);
    document.Preamble.Add ("追加行");
    document.Save ();

    var reloaded = SessionDocument.Read (path, created.Meta.Id);

    Assert.Contains ("追加行", reloaded.Preamble);
    Assert.Matches (
      "^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$",
      reloaded.FrontMatter["updated"]);
  }

  [Fact]
  public void SetTitle_InsertsHeadingWhenAbsent () {
    using MemoryRoot root = new ();
    string path = Path.Combine (root.Path, "notitle.md");

    File.WriteAllText (path, "---\nidentity: p\ncreated: C\nupdated: U\n---\n\n## 节\n\n正文");

    var document = SessionDocument.Read (path, SessionId.New ());

    Assert.Null (document.GetTitle ());

    document.SetTitle ("新标题");

    Assert.Equal ("新标题", document.GetTitle ());
  }

  [Fact]
  public void GetTitle_ReturnsNullWhenNoHeading () {
    using MemoryRoot root = new ();
    string path = Path.Combine (root.Path, "headless.md");

    File.WriteAllText (path, "---\nidentity: p\ncreated: C\nupdated: U\n---\n");

    var document = SessionDocument.Read (path, SessionId.New ());

    Assert.Null (document.GetTitle ());
  }
}
