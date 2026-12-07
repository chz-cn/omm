// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm;

/// <summary>
/// Describes the configured memory root and the sessions it holds.
/// </summary>
public sealed class SessionStatus {
  internal SessionStatus (
    string root,
    string configPath,
    int total,
    int active,
    string sessionsDirectory) {
    this.Root = root;
    this.ConfigPath = configPath;
    this.Total = total;
    this.Active = active;
    this.SessionsDirectory = sessionsDirectory;
  }

  /// <summary>
  /// Gets the memory root directory.
  /// </summary>
  /// <value>An absolute directory path.</value>
  public string Root { get; }

  /// <summary>
  /// Gets the path of the configuration file that was read.
  /// </summary>
  /// <value>An absolute file path.</value>
  public string ConfigPath { get; }

  /// <summary>
  /// Gets the number of sessions, including archived ones.
  /// </summary>
  /// <value>A non-negative count.</value>
  public int Total { get; }

  /// <summary>
  /// Gets the number of sessions that are not archived.
  /// </summary>
  /// <value>A non-negative count.</value>
  public int Active { get; }

  /// <summary>
  /// Gets the directory that holds every session bucket.
  /// </summary>
  /// <value>An absolute directory path.</value>
  public string SessionsDirectory { get; }
}
