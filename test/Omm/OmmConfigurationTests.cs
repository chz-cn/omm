// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm.Sections;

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
        StringComparison.Ordinal
      );
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void Load_ReadsRootFromConfig () {
    using MemoryRoot root = new ();

    root.WriteConfig ();

    var error = LoadFrom (root, out string loaded);

    Assert.Equal (OmmError.None, error);
    Assert.Equal (root.Path, loaded);
  }

  [Fact]
  public void Load_RejectsMissingFile () {
    using MemoryRoot root = new ();

    var error = LoadFrom (root, out _);

    Assert.Equal (OmmError.ConfigNotFound, error);
  }

  [Fact]
  public void Load_RejectsEmptyFile () {
    using MemoryRoot root = new ();

    File.WriteAllText (root.ConfigPath, "   ");

    var error = LoadFrom (root, out _);

    Assert.Equal (OmmError.ConfigEmpty, error);
  }

  [Fact]
  public void Load_RejectsMalformedJson () {
    using MemoryRoot root = new ();

    File.WriteAllText (root.ConfigPath, "{ root: ");

    var error = LoadFrom (root, out _);

    Assert.Equal (OmmError.ConfigMalformed, error);
  }

  [Fact]
  public void Load_RejectsMissingRootProperty () {
    using MemoryRoot root = new ();

    File.WriteAllText (root.ConfigPath, /*lang=json,strict*/ "{\"other\": 1}");

    var error = LoadFrom (root, out _);

    Assert.Equal (OmmError.ConfigMalformed, error);
  }

  [Fact]
  public void Load_RejectsNonStringRoot () {
    using MemoryRoot root = new ();

    File.WriteAllText (root.ConfigPath, /*lang=json,strict*/ "{\"root\": 42}");

    var error = LoadFrom (root, out _);

    Assert.Equal (OmmError.ConfigMalformed, error);
  }

  [Fact]
  public void Load_RejectsEmptyRoot () {
    using MemoryRoot root = new ();

    File.WriteAllText (
      root.ConfigPath, /*lang=json,strict*/ "{\"root\": \"\"}"
    );

    var error = LoadFrom (root, out _);

    Assert.Equal (OmmError.ConfigMalformed, error);
  }

  [Fact]
  public void Load_RejectsMissingRootDirectory () {
    using MemoryRoot root = new ();

    string missing = Path.Combine (root.Path, "nope");
    string jsonPath = missing.Replace ("\\", "/", StringComparison.Ordinal);

    File.WriteAllText (
      root.ConfigPath, $"{{\"root\": \"{jsonPath}\"}}"
    );

    var error = LoadFrom (root, out _);

    Assert.Equal (OmmError.ConfigRootMissing, error);
  }

  [Fact]
  public void Load_AcceptsCustomConfigVariable () {
    using MemoryRoot root = new ();

    root.WriteConfig ();

    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", root.ConfigPath);

      var error = OmmConfiguration.TryLoadRoot (out string loaded);

      Assert.Equal (OmmError.None, error);
      Assert.Equal (root.Path, loaded);
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void Load_OnFailureYieldsEmptyRoot () {
    using MemoryRoot root = new ();

    _ = LoadFrom (root, out string loaded);

    Assert.Equal ("", loaded);
  }

  private static OmmError LoadFrom (MemoryRoot root, out string loaded) {
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", root.ConfigPath);

      return OmmConfiguration.TryLoadRoot (out loaded);
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }
}
