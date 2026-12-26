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
        "OMM_CONFIG", "/tmp/custom.yml"
      );
      Assert.Equal ("/tmp/custom.yml", ConfigFile.GetConfigPath ());

      Environment.SetEnvironmentVariable ("OMM_CONFIG", null);
      Assert.EndsWith (
        Path.Combine (".config", "omm", "config.yml"),
        ConfigFile.GetConfigPath (),
        StringComparison.Ordinal
      );

      Environment.SetEnvironmentVariable ("OMM_CONFIG", "");
      Assert.EndsWith (
        Path.Combine (".config", "omm", "config.yml"),
        ConfigFile.GetConfigPath (),
        StringComparison.Ordinal
      );
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void TryLoadDefaultAppend_UsesZeroSentinelWhenAbsentOrInvalid () {
    using var context = new SliceTestContext ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", Path.Combine (context.Path, "missing.yml")
      );
      var (missingAppend, missingError) =
        ConfigFile.TryLoadDefaultAppend ();
      Assert.Equal (0, (int)missingAppend);
      Assert.Equal (CreateSliceError.None, missingError);

      File.WriteAllText (
        context.ConfigPath, "pad: value\n", new UTF8Encoding (false)
      );
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", context.ConfigPath
      );
      Assert.Equal (
        (default (SliceAppend), CreateSliceError.None),
        ConfigFile.TryLoadDefaultAppend ()
      );

      File.WriteAllText (
        context.ConfigPath, "append: divider\n", new UTF8Encoding (false)
      );
      Assert.Equal (
        (SliceAppend.Divider, CreateSliceError.None),
        ConfigFile.TryLoadDefaultAppend ()
      );

      File.WriteAllText (
        context.ConfigPath, "append: invalid\n", new UTF8Encoding (false)
      );
      Assert.Equal (
        (default (SliceAppend), CreateSliceError.ConfigMalformed),
        ConfigFile.TryLoadDefaultAppend ()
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
      context.Path, ".config", "omm", "config.yml"
    );

    try {
      Environment.SetEnvironmentVariable ("HOME", context.Path);
      Assert.False (File.Exists (defaultConfigPath));

      foreach (string? configured in new string?[] { null, "" }) {
        Environment.SetEnvironmentVariable ("OMM_CONFIG", configured);

        var result = repository.CreateSliceAppend ("alice");

        Assert.Equal (CreateSliceError.None, result.Error);
        Assert.Equal (default, result.Meta.Append);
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
        blockingFile, "append: divider\n", new UTF8Encoding (false)
      );
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", Path.Combine (blockingFile, "config.yml")
      );

      var result = repository.CreateSliceAppend ("alice");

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
    string missingConfig = Path.Combine (context.Path, "missing.yml");
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", missingConfig);

      var result = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.Equal (default, result.Meta.Append);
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

      foreach (string emptyConfig in new[] { "", "\n", "\n\n" }) {
        File.WriteAllText (
          context.ConfigPath, emptyConfig, new UTF8Encoding (false)
        );

        var exclusive = repository.CreateSliceAppend ("alice");

        Assert.Equal (CreateSliceError.None, exclusive.Error);
        Assert.Equal (default, exclusive.Meta.Append);
        Assert.NotNull (exclusive.Path);
      }

      (string Yaml, SliceAppend Append)[] cases = [
        ("None", SliceAppend.None),
        ("divider", SliceAppend.Divider),
        ("timestamp", SliceAppend.Timestamp),
      ];

      foreach (var item in cases) {
        File.WriteAllText (
          context.ConfigPath,
          "append: " + item.Yaml + "\n",
          new UTF8Encoding (false)
        );

        var result = repository.CreateSliceAppend ("alice");

        Assert.Equal (CreateSliceError.None, result.Error);
        Assert.Equal (item.Append, result.Meta.Append);
        Assert.Null (result.Path);
      }

      File.WriteAllText (
        context.ConfigPath,
        "pad: ignored\nAPPEND: divider\n",
        new UTF8Encoding (false)
      );

      var wrongCaseProperty = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.None, wrongCaseProperty.Error);
      Assert.Equal (default, wrongCaseProperty.Meta.Append);
      Assert.NotNull (wrongCaseProperty.Path);

      File.WriteAllText (
        context.ConfigPath,
        "append: DIVIDER\n",
        new UTF8Encoding (false)
      );

      var wrongCaseValue = repository.CreateSliceAppend ("alice");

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
        context.ConfigPath, "append: [not yaml\n", new UTF8Encoding (false)
      );

      var exclusive = repository.CreateSlice ("alice");
      var appended = repository.CreateSliceAppend ("alice", SliceAppend.None);

      Assert.Equal (CreateSliceError.None, exclusive.Error);
      Assert.NotNull (exclusive.Path);
      Assert.Equal (CreateSliceError.None, appended.Error);
      Assert.Null (appended.Path);
      Assert.Equal (SliceAppend.None, appended.Meta.Append);

      Environment.SetEnvironmentVariable ("OMM_CONFIG", "   ");

      var invalidPathExclusive = repository.CreateSlice ("alice");
      var invalidPathAppended = repository.CreateSliceAppend (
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
        repository.CreateSlice ("alice").Error
      );
      Assert.Equal (
        CreateSliceError.None,
        repository.CreateSliceAppend ("alice", SliceAppend.Timestamp).Error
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

      var builder = new StringBuilder ();

      builder.Append ("padding: ").Append ('x', 20000).Append ('\n');

      for (int index = 0; index < 300; index++) {
        builder.Append ("unknown").Append (index)
          .Append (": value").Append (index).Append ('\n');
      }

      builder.Append ("append: divider\n");

      File.WriteAllText (
        context.ConfigPath, builder.ToString (), new UTF8Encoding (false)
      );

      var result = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.Equal (SliceAppend.Divider, result.Meta.Append);
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_ConfigAtSizeLimitReturnsTooLarge () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", context.ConfigPath
      );

      using (FileStream stream = new (
        context.ConfigPath, FileMode.Create, FileAccess.Write
      )) {
        byte[] content = Encoding.UTF8.GetBytes ("append: divider\n");

        stream.Write (content, 0, content.Length);
        stream.SetLength (2 * 1024 * 1024);
      }

      var tooLarge = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.ConfigTooLarge, tooLarge.Error);
      Assert.Equal (0, context.CountSliceFiles ());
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
        "append: exclusive\n",
        "append: DIVIDER\n",
        "append:\n",
        "append: divider\nappend: timestamp\n",
        "append: [1]\n",
        "append: \"divider\"\n",
        "{ not yaml",
        "bad\tkey: value\n",
        "append: divider\r\n",
      ];

      foreach (string config in invalidConfigs) {
        File.WriteAllText (
          context.ConfigPath, config, new UTF8Encoding (false)
        );

        var result = repository.CreateSliceAppend ("alice");

        Assert.Equal (CreateSliceError.ConfigMalformed, result.Error);
        Assert.Equal (0, context.CountSliceFiles ());
      }

      File.WriteAllBytes (
        context.ConfigPath, new byte[] { 0xFF, 0xFE }
      );

      Assert.Equal (
        CreateSliceError.ConfigMalformed,
        repository.CreateSliceAppend ("alice").Error
      );
      Assert.Equal (0, context.CountSliceFiles ());

      byte[] validConfig = Encoding.UTF8.GetBytes ("append: divider\n");

      using (FileStream stream = new (
        context.ConfigPath,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )) {
        stream.Write (validConfig, 0, validConfig.Length);
        stream.Flush ();

        var locked = repository.CreateSliceAppend ("alice");

        Assert.Equal (CreateSliceError.IoFailure, locked.Error);
        Assert.Equal (0, context.CountSliceFiles ());
      }

      string configDirectory = Path.Combine (context.Path, "config-dir");
      _ = Directory.CreateDirectory (configDirectory);
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", configDirectory
      );

      var ioResult = repository.CreateSliceAppend ("alice");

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
      invalidPaths.Add ("C:\\bad|path\\config.yml");
      invalidPaths.Add ("C:\\bad<path\\config.yml");
      invalidPaths.Add ("C:\\bad?path\\config.yml");
      invalidPaths.Add ("C:\\bad:name\\config.yml");
    }

    try {
      foreach (string path in invalidPaths) {
        Environment.SetEnvironmentVariable ("OMM_CONFIG", path);

        var result = repository.CreateSliceAppend ("alice");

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
        "append: divider\n",
        new UTF8Encoding (false)
      );

      var created = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.None, created.Error);
      Assert.Equal (SliceAppend.Divider, created.Meta.Append);

      File.WriteAllText (
        context.ConfigPath,
        "append: invalid\n",
        new UTF8Encoding (false)
      );
      byte[] content = [0x41];

      Assert.Equal (
        AppendSliceError.None,
        repository.Append (created.Meta.Id, "alice", content)
      );
      var read = repository.ReadSliceMeta (created.Meta.Id);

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
