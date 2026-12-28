// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Slices;

public readonly struct SliceMeta (
  SliceId id,
  string identity,
  DateTime created,
  SliceAppend append
) : IEquatable<SliceMeta> {
  public SliceId Id { get; } = id;

  public string Identity { get; } = identity;

  public DateTime Created { get; } = created;

  public SliceAppend Append { get; } = append;

  public int TryFormatTo (Span<byte> destination) {
    Span<byte> append_text = stackalloc byte[SliceAppendText.MaxLength];
    int append_length = 0;
    bool has_append = this.Append != default;

    if (has_append) {
      append_length = SliceAppendText.TryFormatTo (this.Append, append_text);

      if (append_length is 0) {
        return 0;
      }
    }

    Span<byte> created_text = stackalloc byte[Timestamp.Size];

    int created_length = Timestamp.TryFormatTo (this.Created, created_text);

    if (created_length is 0) {
      return 0;
    }

    int required = SliceHeaderFormat.Fence.Length
      + SliceHeaderFormat.IdentityPrefix.Length
      + this.Identity.Length + 1
      + SliceHeaderFormat.CreatedPrefix.Length
      + created_length + 1;

    if (has_append) {
      required += SliceHeaderFormat.AppendPrefix.Length + append_length + 1;
    }

    if (destination.Length < required) {
      return 0;
    }

    int offset = 0;

    offset += SliceHeaderFormat.WriteLiteral (
      destination[offset..],
      SliceHeaderFormat.Fence
    );
    offset += SliceHeaderFormat.WriteAsciiField (
      destination[offset..],
      SliceHeaderFormat.IdentityPrefix,
      this.Identity
    );
    offset += SliceHeaderFormat.WriteBytesField (
      destination[offset..],
      SliceHeaderFormat.CreatedPrefix,
      created_text[..created_length]
    );

    if (has_append) {
      offset += SliceHeaderFormat.WriteBytesField (
        destination[offset..],
        SliceHeaderFormat.AppendPrefix,
        append_text[..append_length]
      );
    }

    return offset;
  }

  public bool Equals (SliceMeta other)
    => this.Id.Equals (other.Id)
    && string.Equals (this.Identity, other.Identity, StringComparison.Ordinal)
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

public readonly struct ArchivedSliceMeta (
  SliceId id,
  string identity,
  DateTime created,
  DateTime archived
) : IEquatable<ArchivedSliceMeta> {
  public SliceId Id { get; } = id;

  public string Identity { get; } = identity;

  public DateTime Created { get; } = created;

  public DateTime Archived { get; } = archived;

  public int TryFormatTo (Span<byte> destination) {
    Span<byte> created_text = stackalloc byte[Timestamp.Size];
    Span<byte> archived_text = stackalloc byte[Timestamp.Size];

    int created_length = Timestamp.TryFormatTo (this.Created, created_text);
    int archived_length = Timestamp.TryFormatTo (this.Archived, archived_text);

    if (created_length is 0 || archived_length is 0) {
      return 0;
    }

    int required = SliceHeaderFormat.Fence.Length
      + SliceHeaderFormat.IdentityPrefix.Length
      + this.Identity.Length + 1
      + SliceHeaderFormat.CreatedPrefix.Length
      + created_length + 1
      + SliceHeaderFormat.ArchivedPrefix.Length
      + archived_length + 1;

    if (destination.Length < required) {
      return 0;
    }

    int offset = 0;

    offset += SliceHeaderFormat.WriteLiteral (
      destination[offset..],
      SliceHeaderFormat.Fence
    );
    offset += SliceHeaderFormat.WriteAsciiField (
      destination[offset..],
      SliceHeaderFormat.IdentityPrefix,
      this.Identity
    );
    offset += SliceHeaderFormat.WriteBytesField (
      destination[offset..],
      SliceHeaderFormat.CreatedPrefix,
      created_text[..created_length]
    );
    offset += SliceHeaderFormat.WriteBytesField (
      destination[offset..],
      SliceHeaderFormat.ArchivedPrefix,
      archived_text[..archived_length]
    );

    return offset;
  }

  public bool Equals (ArchivedSliceMeta other)
    => this.Id.Equals (other.Id)
    && string.Equals (this.Identity, other.Identity, StringComparison.Ordinal)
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
  public static ReadOnlySpan<byte> Fence => "---\n"u8;

  public static ReadOnlySpan<byte> IdentityPrefix => "identity: "u8;

  public static ReadOnlySpan<byte> CreatedPrefix => "created: "u8;

  public static ReadOnlySpan<byte> AppendPrefix => "append: "u8;

  public static ReadOnlySpan<byte> ArchivedPrefix => "archived: "u8;

  public static int WriteAsciiField (
    Span<byte> destination,
    ReadOnlySpan<byte> prefix,
    string value
  ) {
    int offset = WriteLiteral (destination, prefix);

    for (int index = 0; index < value.Length; index += 1) {
      destination[offset] = (byte)value[index];
      offset += 1;
    }

    destination[offset] = (byte)'\n';
    offset += 1;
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
    destination[offset] = (byte)'\n';
    offset += 1;
    return offset;
  }

  public static int WriteLiteral (
    Span<byte> destination,
    ReadOnlySpan<byte> text
  ) {
    text.CopyTo (destination);
    return text.Length;
  }
}
