// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm.Sections;

namespace Test;

/// <summary>
/// Provides an isolated memory root for a single test.
/// </summary>
public sealed class MemoryRoot : IDisposable {
  /// <summary>
  /// Creates a temporary directory to act as the memory root.
  /// </summary>
  public MemoryRoot () {
    this.Path = System.IO.Path.Combine (
      System.IO.Path.GetTempPath (),
      "omm-test-" + Guid.NewGuid ().ToString ("N")
    );

    _ = Directory.CreateDirectory (this.Path);
  }

  /// <summary>
  /// Gets the memory root directory.
  /// </summary>
  public string Path { get; }

  /// <summary>
  /// Gets the path of a configuration file inside the root.
  /// </summary>
  public string ConfigPath => System.IO.Path.Combine (this.Path, "config.json");

  /// <summary>
  /// Opens a session bound to this root.
  /// </summary>
  /// <returns>A session that writes under <see cref="Path"/>.</returns>
  /// <exception cref="InvalidOperationException">
  /// The root cannot be opened, which would make the test meaningless.
  /// </exception>
  public OmmSession Open () {
    var error = OmmSession.TryOpen (this.Path, out var session);

    if (error is not OmmError.None) {
      throw new InvalidOperationException (
        $"测试根目录无法打开：{error}"
      );
    }

    return session;
  }

  /// <summary>
  /// Writes a configuration file that points at this root.
  /// </summary>
  public void WriteConfig () => File.WriteAllText (
    this.ConfigPath,
    "{\"root\": \""
    + this.Path.Replace ("\\", "/", StringComparison.Ordinal)
    + "\"}"
  );

  /// <inheritdoc/>
  public void Dispose () {
    if (Directory.Exists (this.Path)) {
      Directory.Delete (this.Path, true);
    }
  }
}
