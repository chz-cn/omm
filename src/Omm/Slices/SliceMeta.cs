// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;

namespace Omm.Slices;

/// <summary>Describes an active slice, optionally in append mode.</summary>
/// <param name="id">The slice identifier.</param>
/// <param name="identity">The identity that owns the slice.</param>
/// <param name="created">The UTC creation time.</param>
/// <param name="append">The append style, or default when absent.</param>
public readonly struct SliceMeta (
  SliceId id,
  string identity,
  DateTime created,
  SliceAppend append
) : IEquatable<SliceMeta> {
  /// <summary>Gets the slice identifier.</summary>
  public SliceId Id { get; } = id;

  /// <summary>Gets the identity that owns the slice.</summary>
  public string Identity { get; } = identity;

  /// <summary>Gets the UTC creation time.</summary>
  public DateTime Created { get; } = created;

  /// <summary>Gets the append style, or default when absent.</summary>
  public SliceAppend Append { get; } = append;

  /// <summary>Formats the slice metadata as front matter lines.</summary>
  /// <param name="destination">The buffer for the front matter.</param>
  /// <returns>The number of bytes written.</returns>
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

  /// <summary>Determines whether this metadata equals another.</summary>
  /// <param name="other">The metadata to compare with.</param>
  public bool Equals (SliceMeta other)
    => this.Id.Equals (other.Id)
    && string.Equals (this.Identity, other.Identity, StringComparison.Ordinal)
    && this.Created.Equals (other.Created)
    && this.Append == other.Append;

  /// <summary>Determines whether this metadata equals a boxed one.</summary>
  /// <param name="obj">The object to compare with.</param>
  public override bool Equals (object? obj)
    => obj is SliceMeta other && this.Equals (other);

  /// <summary>Returns a hash code for the slice metadata.</summary>
  public override int GetHashCode () => HashCode.Combine (
    this.Id,
    this.Identity,
    this.Created,
    this.Append
  );
}

/// <summary>Describes a slice that has been archived.</summary>
/// <param name="id">The slice identifier.</param>
/// <param name="identity">The identity that owns the slice.</param>
/// <param name="created">The UTC creation time.</param>
/// <param name="archived">The UTC archiving time.</param>
public readonly struct ArchivedSliceMeta (
  SliceId id,
  string identity,
  DateTime created,
  DateTime archived
) : IEquatable<ArchivedSliceMeta> {
  /// <summary>Gets the slice identifier.</summary>
  public SliceId Id { get; } = id;

  /// <summary>Gets the identity that owns the slice.</summary>
  public string Identity { get; } = identity;

  /// <summary>Gets the UTC creation time.</summary>
  public DateTime Created { get; } = created;

  /// <summary>Gets the UTC archiving time.</summary>
  public DateTime Archived { get; } = archived;

  /// <summary>Formats the archived metadata as front matter lines.</summary>
  /// <param name="destination">The buffer for the front matter.</param>
  /// <returns>The number of bytes written.</returns>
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

  /// <summary>Determines whether this metadata equals another.</summary>
  /// <param name="other">The metadata to compare with.</param>
  public bool Equals (ArchivedSliceMeta other)
    => this.Id.Equals (other.Id)
    && string.Equals (this.Identity, other.Identity, StringComparison.Ordinal)
    && this.Created.Equals (other.Created)
    && this.Archived.Equals (other.Archived);

  /// <summary>Determines whether this metadata equals a boxed one.</summary>
  /// <param name="obj">The object to compare with.</param>
  public override bool Equals (object? obj)
    => obj is ArchivedSliceMeta other && this.Equals (other);

  /// <summary>Returns a hash code for the archived slice metadata.</summary>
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
