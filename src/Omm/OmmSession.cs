// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;

namespace Omm;

/// <summary>
/// The entry point that groups every session operation.
/// </summary>
/// <remarks>
/// This is the single object a consumer needs. It mirrors the four
/// commands of the reference implementation: add, get, set, and status.
/// </remarks>
public sealed class OmmSession {
  /// <summary>
  /// Initializes a new instance of the <see cref="OmmSession"/> class.
  /// </summary>
  /// <param name="configuration">The configuration to use.</param>
  /// <exception cref="ArgumentNullException">
  /// <paramref name="configuration"/> is <see langword="null"/>.
  /// </exception>
  public OmmSession (OmmConfiguration configuration) {
    ArgumentNullException.ThrowIfNull (configuration);

    this.Configuration = configuration;
    this.Store = new SessionStore (configuration.Root);
    this.Reader = new SessionReader (this.Store);
    this.Writer = new SessionWriter (this.Store);
    this.Editor = new SessionEditor (this.Store);
  }

  /// <summary>
  /// Opens the memory root named by the configuration file.
  /// </summary>
  /// <returns>A session facade bound to the configured root.</returns>
  /// <exception cref="InvalidOperationException">
  /// The configuration is missing, empty, malformed, or names a root that
  /// does not exist.
  /// </exception>
  public static OmmSession Open ()
    => new (OmmConfiguration.Load ());

  /// <summary>
  /// Gets the configuration in use.
  /// </summary>
  /// <value>The loaded configuration.</value>
  public OmmConfiguration Configuration { get; }

  /// <summary>
  /// Gets the store that maps sessions to files.
  /// </summary>
  /// <value>A store bound to the configured root.</value>
  public SessionStore Store { get; }

  /// <summary>
  /// Gets the reader.
  /// </summary>
  /// <value>A reader bound to <see cref="Store"/>.</value>
  public SessionReader Reader { get; }

  /// <summary>
  /// Gets the writer.
  /// </summary>
  /// <value>A writer bound to <see cref="Store"/>.</value>
  public SessionWriter Writer { get; }

  /// <summary>
  /// Gets the editor.
  /// </summary>
  /// <value>An editor bound to <see cref="Store"/>.</value>
  public SessionEditor Editor { get; }

  /// <summary>
  /// Lists every session, including archived ones.
  /// </summary>
  /// <returns>The metadata of every session found.</returns>
  public IReadOnlyList<SessionMeta> List () => this.Reader.List ();

  /// <summary>
  /// Counts the sessions under the memory root.
  /// </summary>
  /// <returns>The current status.</returns>
  public SessionStatus GetStatus ()
    => new StatusReporter (this.Configuration, this.Store).GetStatus ();
}
