// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Sections;

/// <summary>
/// Describes a session without exposing its section bodies.
/// </summary>
/// <remarks>
/// This is the shape returned by listing, so it never carries a section
/// field that would always be empty.
/// <para>
/// Compare two descriptions with <see cref="Equals(SessionMeta)"/>; this
/// type defines no equality operator.
/// </para>
/// </remarks>
public readonly struct SessionMeta : IEquatable<SessionMeta> {
  internal SessionMeta (
    SessionId id,
    string identity,
    string? title,
    string created,
    string updated,
    string? archived
  ) {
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
  public bool IsArchived => !string.IsNullOrEmpty (this.Archived);

  /// <inheritdoc/>
  public bool Equals (SessionMeta other)
    => this.Id.Equals (other.Id)
    && this.Identity.AsSpan ().SequenceEqual (other.Identity)
    && this.Title.AsSpan ().SequenceEqual (other.Title)
    && this.Created.AsSpan ().SequenceEqual (other.Created)
    && this.Updated.AsSpan ().SequenceEqual (other.Updated)
    && this.Archived.AsSpan ().SequenceEqual (other.Archived);

  /// <inheritdoc/>
  public override bool Equals (object? obj)
    => obj is SessionMeta other && this.Equals (other);

  /// <inheritdoc/>
  public override int GetHashCode () => HashCode.Combine (
    this.Id,
    this.Identity,
    this.Title,
    this.Created,
    this.Updated,
    this.Archived
  );
}
