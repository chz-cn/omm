// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

using Omm.Configuration;
using Omm.Slices;

using Xunit;

namespace Test.Configuration;

[Collection ("Environment")]
public sealed class ConfigFileTests {
  [Fact]
  public void GetConfigPath_PrefersEnvironmentVariableAndFallsBack () {
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", "/tmp/custom.json"
      );
      Assert.Equal ("/tmp/custom.json", ConfigFile.GetConfigPath ());

      Environment.SetEnvironmentVariable ("OMM_CONFIG", null);
      Assert.EndsWith (
        Path.Combine (".config", "omm", "config.json"),
        ConfigFile.GetConfigPath (),
        StringComparison.Ordinal
      );

      Environment.SetEnvironmentVariable ("OMM_CONFIG", "");
      Assert.EndsWith (
        Path.Combine (".config", "omm", "config.json"),
        ConfigFile.GetConfigPath (),
        StringComparison.Ordinal
      );
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_NoConfigDefaultCreatesExclusive () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");
    string? previousHome = Environment.GetEnvironmentVariable ("HOME");
    string defaultConfigPath = Path.Combine (
      context.Path, ".config", "omm", "config.json"
    );

    try {
      Environment.SetEnvironmentVariable ("HOME", context.Path);
      Assert.False (File.Exists (defaultConfigPath));

      foreach (string? configured in new string?[] { null, "" }) {
        Environment.SetEnvironmentVariable ("OMM_CONFIG", configured);

        var result = repository.CreateSlice ("alice");

        Assert.Equal (CreateSliceError.None, result.Error);
        Assert.Null (result.Meta.Append);
        Assert.Equal (
          context.GetSlicePath (result.Meta.Id), result.Path
        );
      }

      Assert.Equal (defaultConfigPath, ConfigFile.GetConfigPath ());
    }
    finally {
      Environment.SetEnvironmentVariable ("HOME", previousHome);
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_ConfigPathComponentFileReturnsError () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");
    string blockingFile = Path.Combine (context.Path, "config-parent-file");

    try {
      File.WriteAllText (
        blockingFile, "{}", new UTF8Encoding (false)
      );
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", Path.Combine (blockingFile, "config.json")
      );

      var result = repository.CreateSlice ("alice");

      Assert.Equal (CreateSliceError.ConfigPathInvalid, result.Error);
      Assert.Null (result.Path);
      Assert.Equal (0, context.CountSliceFiles ());
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_ValidMissingConfigCreatesExclusive () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string missingConfig = Path.Combine (context.Path, "missing.json");
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", missingConfig);

      var result = repository.CreateSlice ("alice");

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.Null (result.Meta.Append);
      Assert.Equal (
        context.GetSlicePath (result.Meta.Id), result.Path
      );
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_ConfigAppendSelectsDefault () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", context.ConfigPath
      );

      File.WriteAllText (
        context.ConfigPath, "{}", new UTF8Encoding (false)
      );

      var exclusive = repository.CreateSlice ("alice");

      Assert.Equal (CreateSliceError.None, exclusive.Error);
      Assert.Null (exclusive.Meta.Append);
      Assert.NotNull (exclusive.Path);

      (string Json, SliceAppend Append)[] cases = [
        ("None", SliceAppend.None),
        ("divider", SliceAppend.Divider),
        ("timestamp", SliceAppend.Timestamp),
      ];

      foreach (var item in cases) {
        File.WriteAllText (
          context.ConfigPath,
          "{\"append\":\"" + item.Json + "\"}",
          new UTF8Encoding (false)
        );

        var result = repository.CreateSlice ("alice");

        Assert.Equal (CreateSliceError.None, result.Error);
        Assert.Equal (item.Append, result.Meta.Append);
        Assert.Null (result.Path);
      }

      File.WriteAllText (
        context.ConfigPath,
        "{\"APPEND\":\"DIVIDER\"}",
        new UTF8Encoding (false)
      );

      var wrongCaseProperty = repository.CreateSlice ("alice");

      Assert.Equal (CreateSliceError.None, wrongCaseProperty.Error);
      Assert.Null (wrongCaseProperty.Meta.Append);
      Assert.NotNull (wrongCaseProperty.Path);

      File.WriteAllText (
        context.ConfigPath,
        "{\"append\":\"DIVIDER\"}",
        new UTF8Encoding (false)
      );

      var wrongCaseValue = repository.CreateSlice ("alice");

      Assert.Equal (CreateSliceError.ConfigMalformed, wrongCaseValue.Error);
      Assert.Null (wrongCaseValue.Path);
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_ExplicitTierDoesNotReadConfig () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", context.ConfigPath
      );
      File.WriteAllText (
        context.ConfigPath, "{ not json", new UTF8Encoding (false)
      );

      var exclusive = repository.CreateSliceExclusive ("alice");
      var appended = repository.CreateSlice ("alice", SliceAppend.None);

      Assert.Equal (CreateSliceError.None, exclusive.Error);
      Assert.NotNull (exclusive.Path);
      Assert.Equal (CreateSliceError.None, appended.Error);
      Assert.Null (appended.Path);
      Assert.Equal (SliceAppend.None, appended.Meta.Append);

      Environment.SetEnvironmentVariable ("OMM_CONFIG", "   ");

      var invalidPathExclusive = repository.CreateSliceExclusive ("alice");
      var invalidPathAppended = repository.CreateSlice (
        "alice", SliceAppend.Divider
      );

      Assert.Equal (CreateSliceError.None, invalidPathExclusive.Error);
      Assert.NotNull (invalidPathExclusive.Path);
      Assert.Equal (
        CreateSliceError.None, invalidPathAppended.Error
      );
      Assert.Null (invalidPathAppended.Path);

      string notADirectory = Path.Combine (context.Path, "not-a-dir");
      Environment.SetEnvironmentVariable ("OMM_CONFIG", notADirectory);
      _ = Directory.CreateDirectory (notADirectory);

      Assert.Equal (
        CreateSliceError.None,
        repository.CreateSliceExclusive ("alice").Error
      );
      Assert.Equal (
        CreateSliceError.None,
        repository.CreateSlice ("alice", SliceAppend.Timestamp).Error
      );
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_StreamsLargeConfigAcrossBufferBoundaries () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", context.ConfigPath
      );

      string config = "{\n"
        + "/* " + new string ('c', 20000) + " */\n"
        + "\"pad\": \"" + new string ('x', 20000) + "\",\n"
        + "\"append\": \"divider\"\n"
        + "}\n";
      File.WriteAllText (
        context.ConfigPath, config, new UTF8Encoding (false)
      );

      var result = repository.CreateSlice ("alice");

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.Equal (SliceAppend.Divider, result.Meta.Append);
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_InvalidConfigFailsWithoutCreatingSlice () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", context.ConfigPath
      );

      string[] invalidConfigs = [
        "{ not json",
        "[]",
        "{\"append\": 1}",
        "{\"append\": \"exclusive\"}",
        "{\"append\": \"\"}",
        "",
        "{} {}",
        "{\"append\": \"None\"} extra",
      ];

      foreach (string config in invalidConfigs) {
        File.WriteAllText (
          context.ConfigPath, config, new UTF8Encoding (false)
        );

        var result = repository.CreateSlice ("alice");

        Assert.Equal (CreateSliceError.ConfigMalformed, result.Error);
        Assert.Equal (0, context.CountSliceFiles ());
      }

      byte[] lockedConfig = Encoding.UTF8.GetBytes ("{}");

      using (FileStream stream = new (
        context.ConfigPath,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )) {
        stream.Write (lockedConfig, 0, lockedConfig.Length);
        stream.Flush ();

        var locked = repository.CreateSlice ("alice");

        Assert.Equal (CreateSliceError.IoFailure, locked.Error);
        Assert.Equal (0, context.CountSliceFiles ());
      }

      string configDirectory = Path.Combine (context.Path, "config-dir");
      _ = Directory.CreateDirectory (configDirectory);
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", configDirectory
      );

      var ioResult = repository.CreateSlice ("alice");

      Assert.Equal (CreateSliceError.IoFailure, ioResult.Error);
      Assert.Equal (0, context.CountSliceFiles ());
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_InvalidConfigPathReturnsError () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");
    List<string> invalidPaths = [
      " ",
      "\t",
      new string ('a', 40000),
    ];

    if (OperatingSystem.IsWindows ()) {
      invalidPaths.Add ("C:\\bad|path\\config.json");
      invalidPaths.Add ("C:\\bad<path\\config.json");
      invalidPaths.Add ("C:\\bad?path\\config.json");
      invalidPaths.Add ("C:\\bad:name\\config.json");
    }

    try {
      foreach (string path in invalidPaths) {
        Environment.SetEnvironmentVariable ("OMM_CONFIG", path);

        var result = repository.CreateSlice ("alice");

        Assert.Equal (
          CreateSliceError.ConfigPathInvalid, result.Error
        );
        Assert.Equal (0, context.CountSliceFiles ());
      }
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void ConfigChange_DoesNotAffectExistingSliceAppendTier () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", context.ConfigPath
      );
      File.WriteAllText (
        context.ConfigPath,
        "{\"append\":\"divider\"}",
        new UTF8Encoding (false)
      );

      var created = repository.CreateSlice ("alice");

      Assert.Equal (CreateSliceError.None, created.Error);
      Assert.Equal (SliceAppend.Divider, created.Meta.Append);

      File.WriteAllText (
        context.ConfigPath,
        "{\"append\":\"invalid\"}",
        new UTF8Encoding (false)
      );
      byte[] content = [0x41];

      Assert.Equal (
        AppendSliceError.None,
        repository.Append (created.Meta.Id, "alice", content)
      );
      var read = repository.ReadSlice (created.Meta.Id);

      Assert.Equal (ReadSliceError.None, read.Error);
      Assert.Equal (SliceAppend.Divider, read.Meta.Append);

      byte[] bytes = context.ReadSliceBytes (created.Meta.Id);
      byte[] expectedSuffix = Encoding.UTF8.GetBytes ("\n\nA\n\n---");
      Assert.True (
        bytes.AsSpan ().EndsWith (expectedSuffix)
      );
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }
}
