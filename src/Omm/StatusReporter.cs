// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm;

/// <summary>
/// Reports where sessions are stored and how many there are.
/// </summary>
public sealed class StatusReporter {
  private readonly OmmConfiguration _configuration;
  private readonly SessionStore _store;
  private readonly SessionReader _reader;

  /// <summary>
  /// Initializes a new instance of the <see cref="StatusReporter"/> class.
  /// </summary>
  /// <param name="configuration">The loaded configuration.</param>
  /// <param name="store">The store that owns the sessions.</param>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="configuration"/> or <paramref name="store"/> is
  /// <see langword="null"/>.
  /// </exception>
  public StatusReporter (
    OmmConfiguration configuration,
    SessionStore store) {
    ArgumentNullException.ThrowIfNull (configuration);
    ArgumentNullException.ThrowIfNull (store);

    this._configuration = configuration;
    this._store = store;
    this._reader = new SessionReader (store);
  }

  /// <summary>
  /// Counts the sessions under the memory root.
  /// </summary>
  /// <returns>The current status.</returns>
  public SessionStatus GetStatus () {
    var sessions = this._reader.List ();
    int active = 0;

    foreach (var meta in sessions) {
      if (!meta.IsArchived) {
        active++;
      }
    }

    return new SessionStatus (
      this._configuration.Root,
      this._configuration.ConfigPath,
      sessions.Count,
      active,
      this._store.SessionsDirectory);
  }
}
