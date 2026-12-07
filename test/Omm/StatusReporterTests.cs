// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

using Omm;

using Xunit;

namespace Test;

public sealed class StatusReporterTests {
  [Fact]
  public void GetStatus_CountsSessions () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    _ = writer.Create ("甲", "p");
    _ = writer.Create ("乙", "p");

    var status = Report (root).GetStatus ();

    Assert.Equal (2, status.Total);
    Assert.Equal (2, status.Active);
  }

  [Fact]
  public void GetStatus_SeparatesActiveFromArchived () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);
    var editor = new SessionEditor (store);

    _ = writer.Create ("甲", "p");

    var archived = writer.Create ("乙", "p");

    _ = editor.SetArchived (archived.Meta.Id, true);

    var status = Report (root).GetStatus ();

    Assert.Equal (2, status.Total);
    Assert.Equal (1, status.Active);
  }

  [Fact]
  public void GetStatus_ReportsPaths () {
    using MemoryRoot root = new ();

    var status = Report (root).GetStatus ();

    Assert.Equal (root.Path, status.Root);
    Assert.Equal (root.ConfigPath, status.ConfigPath);
    Assert.Equal (
      System.IO.Path.Combine (root.Path, "sessions"),
      status.SessionsDirectory);
  }

  [Fact]
  public void GetStatus_IsZeroForEmptyRoot () {
    using MemoryRoot root = new ();

    var status = Report (root).GetStatus ();

    Assert.Equal (0, status.Total);
    Assert.Equal (0, status.Active);
  }

  [Fact]
  public void GetStatus_ReadsFrontMatterOnly () {
    using MemoryRoot root = new ();
    var store = root.Store ();
    var writer = new SessionWriter (store);

    var created = writer.Create ("甲", "p");

    // The body is irrelevant to the counts.
    _ = new SessionEditor (store).SetSection (
      created.Meta.Id, "意图", new string ('x', 1000));

    Assert.Equal (1, Report (root).GetStatus ().Total);
  }

  private static StatusReporter Report (MemoryRoot root) {
    root.WriteConfig ();

    var store = root.Store ();

    return new StatusReporter (Load (root), store);
  }

  private static OmmConfiguration Load (MemoryRoot root) {
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", root.ConfigPath);

      return OmmConfiguration.Load ();
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }
}
