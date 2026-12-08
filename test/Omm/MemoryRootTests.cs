// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm.Sections;

using Xunit;

namespace Test;

public sealed class MemoryRootTests {
  [Fact]
  public void Dispose_RemovesDirectory () {
    string path;

    using (var root = new MemoryRoot ()) {
      path = root.Path;

      Assert.True (Directory.Exists (path));
    }

    Assert.False (Directory.Exists (path));
  }

  [Fact]
  public void Open_BindsToOwnDirectory () {
    using var root = new MemoryRoot ();

    var error = OmmSession.TryOpen (root.Path, out var session);

    Assert.Equal (OmmError.None, error);
    Assert.Equal (root.Path, session.Root);
  }

  [Fact]
  public void ConfigPath_IsInsideRoot () {
    using var root = new MemoryRoot ();

    Assert.Equal (Path.Combine (root.Path, "config.json"), root.ConfigPath);
  }

  [Fact]
  public void WriteConfig_WritesRootAsForwardSlashes () {
    using var root = new MemoryRoot ();

    root.WriteConfig ();

    string text = File.ReadAllText (root.ConfigPath);

    Assert.Contains ("/", text, StringComparison.Ordinal);
    Assert.DoesNotContain ("\\\\", text, StringComparison.Ordinal);
  }
}
