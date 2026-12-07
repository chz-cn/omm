// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

using Omm;

using Xunit;

namespace Test;

public sealed class OmmSessionTests {
  private static OmmSession Open (MemoryRoot root) {
    root.WriteConfig ();

    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", root.ConfigPath);

      return OmmSession.Open ();
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void Open_BindsToConfiguredRoot () {
    using MemoryRoot root = new ();

    var session = Open (root);

    Assert.Equal (root.Path, session.Store.Root);
    Assert.Equal (root.Path, session.Configuration.Root);
  }

  [Fact]
  public void Open_ExposesCollaborators () {
    using MemoryRoot root = new ();

    var session = Open (root);

    Assert.NotNull (session.Reader);
    Assert.NotNull (session.Writer);
    Assert.NotNull (session.Editor);
  }

  [Fact]
  public void List_DelegatesToReader () {
    using MemoryRoot root = new ();

    var session = Open (root);

    _ = session.Writer.Create ("甲", "p");

    var sessions = session.List ();

    _ = Assert.Single (sessions);
  }

  [Fact]
  public void GetStatus_DelegatesToReporter () {
    using MemoryRoot root = new ();

    var session = Open (root);

    _ = session.Writer.Create ("甲", "p");

    Assert.Equal (1, session.GetStatus ().Total);
  }

  [Fact]
  public void EndToEnd_CreatesModifiesReadsAndArchives () {
    using MemoryRoot root = new ();

    var session = Open (root);

    var created = session.Writer.Create (
      "端到端", "deepseek-v4-flash", "意图", "验证迁移");
    var id = created.Meta.Id;

    _ = session.Writer.Append (id, "进展", "跑通第一轮");
    _ = session.Editor.SetSection (id, "决策", "用 C# 重写");
    _ = session.Editor.Retitle (id, "端到端改");
    _ = session.Editor.SetArchived (id, true);

    var final = session.Reader.Get (id);

    Assert.Equal ("端到端改", final.Meta.Title);
    Assert.True (final.Meta.IsArchived);
    Assert.Equal ("验证迁移", final.Sections["意图"]);
    Assert.Equal ("跑通第一轮", final.Sections["进展"]);
    Assert.Equal ("用 C# 重写", final.Sections["决策"]);

    var status = session.GetStatus ();

    Assert.Equal (1, status.Total);
    Assert.Equal (0, status.Active);
  }
}

