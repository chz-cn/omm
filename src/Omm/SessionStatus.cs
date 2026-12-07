// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm;

/// <summary>
/// Describes the configured memory root and the sessions it holds.
/// </summary>
public readonly struct SessionStatus : IEquatable<SessionStatus> {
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
    => this.Total == other.Total
    && this.Active == other.Active
    && string.Equals (this.Root, other.Root, StringComparison.Ordinal)
    && string.Equals (
      this.ConfigPath, other.ConfigPath, StringComparison.Ordinal)
    && string.Equals (
      this.SessionsDirectory,
      other.SessionsDirectory,
      StringComparison.Ordinal);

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

  /// <summary>
  /// Compares two status reports for equality.
  /// </summary>
  /// <param name="left">The left operand.</param>
  /// <param name="right">The right operand.</param>
  /// <returns><see langword="true"/> when every field matches.</returns>
  public static bool operator == (SessionStatus left, SessionStatus right)
    => left.Equals (right);

  /// <summary>
  /// Compares two status reports for inequality.
  /// </summary>
  /// <param name="left">The left operand.</param>
  /// <param name="right">The right operand.</param>
  /// <returns><see langword="true"/> when any field differs.</returns>
  public static bool operator != (SessionStatus left, SessionStatus right)
    => !left.Equals (right);
}
