// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm.Sections;

/// <summary>
/// Describes one session together with its section bodies.
/// </summary>
/// <remarks>
/// The section collection is a value type, so it is reachable through the
/// result without an extra allocation. Read it through <see cref="Section"/>;
/// do not copy the collection out and mutate it, because changes would not
/// reach the document.
/// </remarks>
public readonly struct SessionResult {
  internal SessionResult (
    OmmError error,
    SessionMeta meta,
    Section sections
  ) {
    this.Error = error;
    this.Meta = meta;
    this.Sections = sections;
  }

  /// <summary>
  /// Gets the outcome.
  /// </summary>
  /// <value>
  /// <see cref="OmmError.None"/> when the operation succeeded; otherwise
  /// the reason it failed.
  /// </value>
  public OmmError Error { get; }

  /// <summary>
  /// Gets the session description.
  /// </summary>
  /// <value>
  /// A populated <see cref="SessionMeta"/>, or <see langword="default"/>
  /// when <see cref="Error"/> is not <see cref="OmmError.None"/>.
  /// </value>
  public SessionMeta Meta { get; }

  /// <summary>
  /// Gets the section bodies.
  /// </summary>
  /// <value>
  /// An ordered map from section name to body, holding either every
  /// section or the single section that was requested. Empty when
  /// <see cref="Error"/> is not <see cref="OmmError.None"/>.
  /// </value>
  public Section Sections { get; }
}
