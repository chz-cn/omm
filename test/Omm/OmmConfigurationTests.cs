// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm;

using Xunit;

namespace Test;

public sealed class OmmConfigurationTests {
  [Fact]
  public void GetConfigPath_PrefersEnvironmentVariable () {
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", "/tmp/custom.json");

      Assert.Equal ("/tmp/custom.json", OmmConfiguration.GetConfigPath ());
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void GetConfigPath_FallsBackToUserProfile () {
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", null);

      string path = OmmConfiguration.GetConfigPath ();

      Assert.EndsWith (
        Path.Combine (".config", "omm", "config.json"),
        path,
        StringComparison.Ordinal);
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void Load_ReadsRootFromConfig () {
    using MemoryRoot root = new ();

    root.WriteConfig ();

    var configuration = LoadFrom (root);

    Assert.Equal (root.Path, configuration.Root);
    Assert.Equal (root.ConfigPath, configuration.ConfigPath);
  }

  [Fact]
  public void Load_RejectsMissingFile () {
    using MemoryRoot root = new ();

    _ = Assert.Throws<InvalidOperationException> (
      () => LoadFrom (root));
  }

  [Fact]
  public void Load_RejectsEmptyFile () {
    using MemoryRoot root = new ();

    File.WriteAllText (root.ConfigPath, "   ");

    _ = Assert.Throws<InvalidOperationException> (
      () => LoadFrom (root));
  }

  [Fact]
  public void Load_RejectsMalformedJson () {
    using MemoryRoot root = new ();

    File.WriteAllText (root.ConfigPath, "{ root: ");

    _ = Assert.Throws<InvalidOperationException> (
      () => LoadFrom (root));
  }

  [Fact]
  public void Load_RejectsMissingRootProperty () {
    using MemoryRoot root = new ();

    File.WriteAllText (root.ConfigPath, /*lang=json,strict*/ "{\"other\": 1}");

    _ = Assert.Throws<InvalidOperationException> (
      () => LoadFrom (root));
  }

  [Fact]
  public void Load_RejectsNonStringRoot () {
    using MemoryRoot root = new ();

    File.WriteAllText (root.ConfigPath, /*lang=json,strict*/ "{\"root\": 42}");

    _ = Assert.Throws<InvalidOperationException> (
      () => LoadFrom (root));
  }

  [Fact]
  public void Load_RejectsMissingRootDirectory () {
    using MemoryRoot root = new ();

    string missing = Path.Combine (root.Path, "nope");

    File.WriteAllText (
      root.ConfigPath,
      $"{{\"root\": \"{missing.Replace ("\\", "/", StringComparison.Ordinal)}\"}}");

    _ = Assert.Throws<InvalidOperationException> (
      () => LoadFrom (root));
  }

  [Fact]
  public void Load_AcceptsCustomConfigVariable () {
    using MemoryRoot root = new ();

    root.WriteConfig ();

    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", root.ConfigPath);

      var configuration = OmmConfiguration.Load ();

      Assert.Equal (root.Path, configuration.Root);
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  private static OmmConfiguration LoadFrom (MemoryRoot root) {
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
