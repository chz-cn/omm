// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Slices;

public readonly struct SliceMeta : IEquatable<SliceMeta> {
  public SliceMeta (
    SliceId id,
    string identity,
    DateTime created
  ) {
    this.Id = id;
    this.Identity = identity;
    this.Created = created;
    this.Append = null;
  }

  public SliceMeta (
    SliceId id,
    string identity,
    DateTime created,
    SliceAppend append
  ) {
    this.Id = id;
    this.Identity = identity;
    this.Created = created;
    this.Append = append;
  }

  public SliceId Id { get; }

  public string Identity { get; }

  public DateTime Created { get; }

  public SliceAppend? Append { get; }

  public int TryFormatTo (Span<byte> destination) {
    Span<byte> append_text = stackalloc byte[SliceAppendText.MaxLength];
    int append_length = 0;
    bool has_append = this.Append.HasValue;

    if (has_append) {
      append_length = SliceAppendText.TryFormatTo (
        this.Append.GetValueOrDefault (), append_text
      );

      if (append_length is 0) {
        return 0;
      }
    }

    Span<byte> created = stackalloc byte[Timestamp.Size];

    int created_length = Timestamp.TryFormatTo (this.Created, created);

    if (created_length is 0) {
      return 0;
    }

    int required = "---\n"u8.Length
      + "identity: "u8.Length + this.Identity.Length + 1
      + "created: "u8.Length + created_length + 1;

    if (has_append) {
      required += "append: "u8.Length + append_length + 1;
    }

    if (destination.Length < required) {
      return 0;
    }

    int offset = 0;

    offset += SliceHeaderFormat.WriteLiteral (
      destination[offset..], "---\n"u8
    );
    offset += SliceHeaderFormat.WriteAsciiField (
      destination[offset..], "identity: "u8, this.Identity
    );
    offset += SliceHeaderFormat.WriteBytesField (
      destination[offset..], "created: "u8, created[..created_length]
    );

    if (has_append) {
      offset += SliceHeaderFormat.WriteBytesField (
        destination[offset..], "append: "u8, append_text[..append_length]
      );
    }

    return offset;
  }

  public bool Equals (SliceMeta other)
    => this.Id.Equals (other.Id)
    && string.Equals (
      this.Identity, other.Identity, StringComparison.Ordinal
    )
    && this.Created.Equals (other.Created)
    && this.Append == other.Append;

  public override bool Equals (object? obj)
    => obj is SliceMeta other && this.Equals (other);

  public override int GetHashCode () => HashCode.Combine (
    this.Id,
    this.Identity,
    this.Created,
    this.Append
  );
}

public readonly struct ArchivedSliceMeta : IEquatable<ArchivedSliceMeta> {
  public ArchivedSliceMeta (
    SliceId id,
    string identity,
    DateTime created,
    DateTime archived
  ) {
    this.Id = id;
    this.Identity = identity;
    this.Created = created;
    this.Archived = archived;
  }

  public SliceId Id { get; }

  public string Identity { get; }

  public DateTime Created { get; }

  public DateTime Archived { get; }

  public int TryFormatTo (Span<byte> destination) {
    Span<byte> created = stackalloc byte[Timestamp.Size];
    Span<byte> archived = stackalloc byte[Timestamp.Size];

    int created_length = Timestamp.TryFormatTo (this.Created, created);
    int archived_length = Timestamp.TryFormatTo (this.Archived, archived);

    if (created_length is 0 || archived_length is 0) {
      return 0;
    }

    int required = "---\n"u8.Length
      + "identity: "u8.Length + this.Identity.Length + 1
      + "created: "u8.Length + created_length + 1
      + "archived: "u8.Length + archived_length + 1;

    if (destination.Length < required) {
      return 0;
    }

    int offset = 0;

    offset += SliceHeaderFormat.WriteLiteral (
      destination[offset..], "---\n"u8
    );
    offset += SliceHeaderFormat.WriteAsciiField (
      destination[offset..], "identity: "u8, this.Identity
    );
    offset += SliceHeaderFormat.WriteBytesField (
      destination[offset..], "created: "u8, created[..created_length]
    );
    offset += SliceHeaderFormat.WriteBytesField (
      destination[offset..], "archived: "u8, archived[..archived_length]
    );

    return offset;
  }

  public bool Equals (ArchivedSliceMeta other)
    => this.Id.Equals (other.Id)
    && string.Equals (
      this.Identity, other.Identity, StringComparison.Ordinal
    )
    && this.Created.Equals (other.Created)
    && this.Archived.Equals (other.Archived);

  public override bool Equals (object? obj)
    => obj is ArchivedSliceMeta other && this.Equals (other);

  public override int GetHashCode () => HashCode.Combine (
    this.Id,
    this.Identity,
    this.Created,
    this.Archived
  );
}

file static class SliceHeaderFormat {
  public static int WriteAsciiField (
    Span<byte> destination,
    ReadOnlySpan<byte> prefix,
    string value
  ) {
    int offset = WriteLiteral (destination, prefix);

    for (int index = 0; index < value.Length; index++) {
      destination[offset++] = (byte)value[index];
    }

    destination[offset++] = (byte)'\n';
    return offset;
  }

  public static int WriteBytesField (
    Span<byte> destination,
    ReadOnlySpan<byte> prefix,
    ReadOnlySpan<byte> value
  ) {
    int offset = WriteLiteral (destination, prefix);

    value.CopyTo (destination[offset..]);
    offset += value.Length;
    destination[offset++] = (byte)'\n';
    return offset;
  }

  public static int WriteLiteral (
    Span<byte> destination, ReadOnlySpan<byte> text) {
    text.CopyTo (destination);
    return text.Length;
  }
}
