// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Slices;

public readonly struct SliceMeta : IEquatable<SliceMeta> {
  private readonly string _identity;
  private readonly string _created;

  public SliceMeta (
    SliceId id,
    string identity,
    string created,
    SliceAppend? append,
    string? archived
  ) {
    this.Id = id;
    this._identity = identity;
    this._created = created;
    this.Append = append;
    this.Archived = archived;
  }

  public SliceId Id { get; }

  public string Identity => this._identity;

  public string Created => this._created;

  public SliceAppend? Append { get; }

  public string? Archived { get; }

  public bool IsArchived => this.Archived is not null;

  public bool Equals (SliceMeta other)
    => this.Id.Equals (other.Id)
    && string.Equals (
      this.Identity, other.Identity, StringComparison.OrdinalIgnoreCase
    )
    && string.Equals (
      this.Created, other.Created, StringComparison.OrdinalIgnoreCase
    )
    && this.Append == other.Append
    && string.Equals (
      this.Archived, other.Archived, StringComparison.OrdinalIgnoreCase
    );

  public override bool Equals (object? obj)
    => obj is SliceMeta other && this.Equals (other);

  public override int GetHashCode () => HashCode.Combine (
    this.Id,
    StringComparer.OrdinalIgnoreCase.GetHashCode (this._identity),
    StringComparer.OrdinalIgnoreCase.GetHashCode (this._created),
    this.Append,
    this.Archived is null
      ? 0
      : StringComparer.OrdinalIgnoreCase.GetHashCode (this.Archived)
  );
}
