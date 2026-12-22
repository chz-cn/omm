// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Globalization;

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
    ReadOnlySpan<byte> append_text = default;
    var append = this.Append;
    bool has_append = append.HasValue;

    if (append is SliceAppend value) {
      switch (value) {
        case SliceAppend.None:
          append_text = "None"u8;
          break;
        case SliceAppend.Divider:
          append_text = "divider"u8;
          break;
        case SliceAppend.Timestamp:
          append_text = "timestamp"u8;
          break;
        default:
          return 0;
      }
    }

    Span<byte> created = stackalloc byte[SliceHeaderFormat.TimestampLength];

    if (!SliceHeaderFormat.TryWriteTimestamp (
      this.Created, created, out int created_length
    )) {
      return 0;
    }

    int required = 4 + 10 + this.Identity.Length + 1
      + 9 + created_length + 1;

    if (has_append) {
      required += 8 + append_text.Length + 1;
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
      offset += SliceHeaderFormat.WriteLiteral (
        destination[offset..], "append: "u8
      );
      offset += SliceHeaderFormat.WriteLiteral (
        destination[offset..], append_text
      );
      destination[offset++] = (byte)'\n';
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
    Span<byte> created = stackalloc byte[SliceHeaderFormat.TimestampLength];
    Span<byte> archived = stackalloc byte[SliceHeaderFormat.TimestampLength];

    if (!SliceHeaderFormat.TryWriteTimestamp (
      this.Created, created, out int created_length
    ) || !SliceHeaderFormat.TryWriteTimestamp (
      this.Archived, archived, out int archived_length
    )) {
      return 0;
    }

    int required = 4 + 10 + this.Identity.Length + 1
      + 9 + created_length + 1
      + 10 + archived_length + 1;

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
  public const int TimestampLength = 20;

  private const string TimestampPattern = "yyyy-MM-dd'T'HH:mm:ss'Z'";

  public static bool TryWriteTimestamp (
    DateTime value, Span<byte> destination, out int length
  ) {
    length = 0;

    if (destination.Length < TimestampLength) {
      return false;
    }

    Span<char> chars = stackalloc char[TimestampLength];

    if (!value.TryFormat (
      chars, out int chars_written, TimestampPattern,
      CultureInfo.InvariantCulture
    ) || chars_written is not TimestampLength) {
      return false;
    }

    for (int index = 0; index < TimestampLength; index++) {
      destination[index] = (byte)chars[index];
    }

    length = TimestampLength;
    return true;
  }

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
