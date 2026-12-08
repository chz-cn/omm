// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Sections;

/// <summary>
/// Describes the configured memory root and the sessions it holds.
/// </summary>
/// <remarks>
/// Compare two reports with <see cref="Equals(SessionStatus)"/>; this type
/// defines no equality operator.
/// </remarks>
public readonly struct SessionStatus : IEquatable<SessionStatus> {
  internal SessionStatus (
    string root,
    string configPath,
    int total,
    int active,
    string sessionsDirectory
  ) {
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
  /// Gets the configuration file that supplied the root, or an empty
  /// string when the root was passed in directly.
  /// </summary>
  /// <value>An absolute file path, or <see cref="string.Empty"/>.</value>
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

  /// <inheritdoc/>
  public bool Equals (SessionStatus other)
    => this.Total.Equals (other.Total)
    && this.Active.Equals (other.Active)
    && this.Root.AsSpan ().SequenceEqual (other.Root)
    && this.ConfigPath.AsSpan ().SequenceEqual (other.ConfigPath)
    && this.SessionsDirectory.AsSpan ().SequenceEqual (
      other.SessionsDirectory);

  /// <inheritdoc/>
  public override bool Equals (object? obj)
    => obj is SessionStatus other && this.Equals (other);

  /// <inheritdoc/>
  public override int GetHashCode () => HashCode.Combine (
    this.Root,
    this.ConfigPath,
    this.Total,
    this.Active,
    this.SessionsDirectory
  );
}
