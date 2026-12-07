// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm;

/// <summary>
/// Describes one session together with its section bodies.
/// </summary>
public sealed class SessionResult {
  internal SessionResult (SessionMeta meta, SectionCollection sections) {
    this.Meta = meta;
    this.Sections = sections;
  }

  /// <summary>
  /// Gets the session description.
  /// </summary>
  /// <value>A populated <see cref="SessionMeta"/>.</value>
  public SessionMeta Meta { get; }

  /// <summary>
  /// Gets the section bodies.
  /// </summary>
  /// <value>
  /// An ordered map from section name to body, holding either every
  /// section or the single section that was requested.
  /// </value>
  public SectionCollection Sections { get; }
}
