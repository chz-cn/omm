// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.IO;

namespace Omm;

/// <summary>
/// Maps sessions to files under a memory root and enumerates them.
/// </summary>
/// <remarks>
/// Sessions live in a single shared pool. Ownership is recorded in the
/// front-matter, never in the path, so two identities can hold sessions in
/// the same directory tree. Each identifier is bucketed by its first two
/// hexadecimal characters, which spreads files across 256 directories.
/// </remarks>
public sealed class SessionStore {
  /// <summary>
  /// Initializes a new instance of the <see cref="SessionStore"/> class.
  /// </summary>
  /// <param name="root">The memory root directory.</param>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="root"/> is <see langword="null"/>.
  /// </exception>
  public SessionStore (string root) {
    ArgumentNullException.ThrowIfNull (root);

    this.Root = root;
  }

  /// <summary>
  /// Gets the memory root directory.
  /// </summary>
  /// <value>An absolute directory path.</value>
  public string Root { get; }

  /// <summary>
  /// Gets the directory that holds every session bucket.
  /// </summary>
  /// <value>An absolute directory path.</value>
  public string SessionsDirectory => Path.Combine (this.Root, "sessions");

  /// <summary>
  /// Gets the path of a session file.
  /// </summary>
  /// <param name="id">The session identifier.</param>
  /// <returns>The absolute path the identifier maps to.</returns>
  public string GetPath (SessionId id) {
    string text = id.ToString ();
    string bucket = text[..2];
    string leaf = text[2..];

    return Path.Combine (
      Path.Combine (this.SessionsDirectory, bucket), leaf + ".md");
  }

  /// <summary>
  /// Enumerates every session file under the root.
  /// </summary>
  /// <returns>Absolute paths, in no particular order.</returns>
  public IEnumerable<string> EnumeratePaths () {
    if (!Directory.Exists (this.SessionsDirectory)) {
      yield break;
    }

    foreach (string bucket in Directory.EnumerateDirectories (
      this.SessionsDirectory)) {
      foreach (string file in Directory.EnumerateFiles (
        bucket, "*.md")) {
        yield return file;
      }
    }
  }

  /// <summary>
  /// Recovers the identifier encoded by a session file path.
  /// </summary>
  /// <param name="path">A path produced by <see cref="GetPath"/>.</param>
  /// <returns>The encoded identifier.</returns>
  /// <exception cref="InvalidOperationException">
  /// The path does not encode a valid identifier.
  /// </exception>
  public static SessionId GetIdFromPath (string path) {
    ArgumentNullException.ThrowIfNull (path);

    string leaf = Path.GetFileNameWithoutExtension (path);
    string? bucket = Path.GetFileName (Path.GetDirectoryName (path));

    string text = (bucket ?? "") + leaf;

    return !SessionId.TryParse (text, out var id)
      ? throw new InvalidOperationException (
        $"会话文件名不是合法 id：{path}")
      : id;
  }
}
