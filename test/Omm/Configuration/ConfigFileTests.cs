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
      var (missing_append, missing_error) =
        ConfigFile.TryLoadDefaultAppend ();
      Assert.Equal (0, (int)missing_append);
      Assert.Equal (CreateSliceError.None, missing_error);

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
    string? previous_home = Environment.GetEnvironmentVariable ("HOME");
    string default_config_path = Path.Combine (
      context.Path, ".config", "omm", "config.yml"
    );

    try {
      Environment.SetEnvironmentVariable ("HOME", context.Path);
      Assert.False (File.Exists (default_config_path));

      foreach (string? configured in new string?[] { null, "" }) {
        Environment.SetEnvironmentVariable ("OMM_CONFIG", configured);

        var result = repository.CreateSliceAppend ("alice");

        Assert.Equal (CreateSliceError.None, result.Error);
        Assert.Equal (default, result.Meta.Append);
        Assert.Equal (
          context.GetSlicePath (result.Meta.Id), result.Path
        );
      }

      Assert.Equal (default_config_path, ConfigFile.GetConfigPath ());
    }
    finally {
      Environment.SetEnvironmentVariable ("HOME", previous_home);
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_ConfigPathComponentFileTreatedAsMissingConfig () {
    using var context = new SliceTestContext ();
    context.AddIdentity ("alice");
    var repository = context.Open ();
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");
    string blocking_file = Path.Combine (
      context.Path, "config-parent-file"
    );

    try {
      File.WriteAllText (
        blocking_file, "append: divider\n", new UTF8Encoding (false)
      );
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", Path.Combine (blocking_file, "config.yml")
      );

      var result = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.None, result.Error);
      Assert.Equal (default, result.Meta.Append);
      Assert.Equal (
        context.GetSlicePath (result.Meta.Id), result.Path
      );
      Assert.Equal (1, context.CountSliceFiles ());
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
    string missing_config = Path.Combine (context.Path, "missing.yml");
    string? previous = Environment.GetEnvironmentVariable ("OMM_CONFIG");

    try {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", missing_config);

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

      foreach (string empty_config in new[] { "", "\n", "\n\n" }) {
        File.WriteAllText (
          context.ConfigPath, empty_config, new UTF8Encoding (false)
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

      var wrong_case_property = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.None, wrong_case_property.Error);
      Assert.Equal (default, wrong_case_property.Meta.Append);
      Assert.NotNull (wrong_case_property.Path);

      File.WriteAllText (
        context.ConfigPath,
        "append: DIVIDER\n",
        new UTF8Encoding (false)
      );

      var wrong_case_value = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.ConfigMalformed, wrong_case_value.Error);
      Assert.Null (wrong_case_value.Path);
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }

  [Fact]
  public void CreateSlice_ExplicitAppendDoesNotReadConfig () {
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

      var invalid_path_exclusive = repository.CreateSlice ("alice");
      var invalid_path_appended = repository.CreateSliceAppend (
        "alice", SliceAppend.Divider
      );

      Assert.Equal (CreateSliceError.None, invalid_path_exclusive.Error);
      Assert.NotNull (invalid_path_exclusive.Path);
      Assert.Equal (
        CreateSliceError.None, invalid_path_appended.Error
      );
      Assert.Null (invalid_path_appended.Path);

      string not_a_directory = Path.Combine (context.Path, "not-a-dir");
      Environment.SetEnvironmentVariable ("OMM_CONFIG", not_a_directory);
      _ = Directory.CreateDirectory (not_a_directory);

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

      for (int index = 0; index < 300; index += 1) {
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

      var too_large = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.ConfigTooLarge, too_large.Error);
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

      string[] invalid_configs = [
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

      foreach (string config in invalid_configs) {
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

      byte[] valid_config = Encoding.UTF8.GetBytes ("append: divider\n");

      using (FileStream stream = new (
        context.ConfigPath,
        FileMode.Create,
        FileAccess.Write,
        FileShare.None
      )) {
        stream.Write (valid_config, 0, valid_config.Length);
        stream.Flush ();

        var locked = repository.CreateSliceAppend ("alice");

        Assert.Equal (CreateSliceError.IoFailure, locked.Error);
        Assert.Equal (0, context.CountSliceFiles ());
      }

      string config_directory = Path.Combine (context.Path, "config-dir");
      _ = Directory.CreateDirectory (config_directory);
      Environment.SetEnvironmentVariable (
        "OMM_CONFIG", config_directory
      );

      var io_result = repository.CreateSliceAppend ("alice");

      Assert.Equal (CreateSliceError.IoFailure, io_result.Error);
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
    List<string> invalid_paths = [
      " ",
      "\t",
      new string ('a', 40000),
    ];

    if (OperatingSystem.IsWindows ()) {
      invalid_paths.Add ("C:\\bad|path\\config.yml");
      invalid_paths.Add ("C:\\bad<path\\config.yml");
      invalid_paths.Add ("C:\\bad?path\\config.yml");
      invalid_paths.Add ("C:\\bad:name\\config.yml");
    }

    try {
      foreach (string path in invalid_paths) {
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
  public void ConfigChange_DoesNotAffectExistingSliceAppendMode () {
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
      byte[] expected_suffix = Encoding.UTF8.GetBytes ("\n\nA\n\n---");
      Assert.True (
        bytes.AsSpan ().EndsWith (expected_suffix)
      );
    }
    finally {
      Environment.SetEnvironmentVariable ("OMM_CONFIG", previous);
    }
  }
}
