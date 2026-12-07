// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

namespace Omm;

/// <summary>
/// Describes a session without exposing its section bodies.
/// </summary>
/// <remarks>
/// This is the shape returned by listing, so it never carries a section
/// field that would always be empty.
/// </remarks>
public sealed class SessionMeta {
  internal SessionMeta (
    SessionId id,
    string identity,
    string? title,
    string created,
    string updated,
    string? archived) {
    this.Id = id;
    this.Identity = identity;
    this.Title = title;
    this.Created = created;
    this.Updated = updated;
    this.Archived = archived;
  }

  /// <summary>
  /// Gets the session identifier.
  /// </summary>
  /// <value>A lowercase UUIDv4 identifier.</value>
  public SessionId Id { get; }

  /// <summary>
  /// Gets the identity that owns the session.
  /// </summary>
  /// <value>The <c>identity</c> front-matter value.</value>
  public string Identity { get; }

  /// <summary>
  /// Gets the session title, or <see langword="null"/> when there is none.
  /// </summary>
  /// <value>The H1 text without the heading marker.</value>
  public string? Title { get; }

  /// <summary>
  /// Gets the creation timestamp.
  /// </summary>
  /// <value>A UTC timestamp with second precision.</value>
  public string Created { get; }

  /// <summary>
  /// Gets the last-update timestamp.
  /// </summary>
  /// <value>A UTC timestamp with second precision.</value>
  public string Updated { get; }

  /// <summary>
  /// Gets the archive timestamp, or <see langword="null"/> when the
  /// session is active.
  /// </summary>
  /// <value>A UTC timestamp with second precision, or
  /// <see langword="null"/>.</value>
  public string? Archived { get; }

  /// <summary>
  /// Gets a value indicating whether the session is archived.
  /// </summary>
  /// <value><see langword="true"/> when an archive stamp is present.</value>
  public bool IsArchived
    => !string.IsNullOrEmpty (this.Archived);
}
