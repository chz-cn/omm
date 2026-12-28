// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;

using Microsoft.Win32.SafeHandles;

using Omm.Slices;
using Omm.Yaml;

namespace Omm.Format;

public readonly struct SliceFrontMatterFields () {
  public const int MaxIdentityLength = 64;

  public required string Identity { get; init; }

  public required DateTime Created { get; init; }

  public SliceAppend Append { get; init; }

  public DateTime Archived { get; init; }

  public (SliceStyle Style, ReadSliceError Error) Validate () {
    if (string.IsNullOrEmpty (this.Identity)) {
      return (default, ReadSliceError.FrontMatterMissing);
    }

    bool has_archived = this.Archived != default;
    bool has_append = SliceAppendText.IsDefined (this.Append);

    if (has_archived && this.Append != default) {
      return (default, ReadSliceError.ArchivedAppendPresent);
    }

    if (this.Append != default && !has_append) {
      return (default, ReadSliceError.AppendInvalid);
    }

    if (!IsValidIdentity (this.Identity)) {
      return (default, ReadSliceError.IdentityInvalid);
    }

    return has_archived switch {
      true => (SliceStyle.Archived, ReadSliceError.None),
      false => has_append switch {
        true => (SliceStyle.Append, ReadSliceError.None),
        false => (SliceStyle.Default, ReadSliceError.None),
      },
    };
  }

  public static bool IsValidIdentity (string identity) {
    bool invalid_identity = string.IsNullOrEmpty (identity)
      || identity.Length > MaxIdentityLength
      || identity is "."
      || identity.Contains ("..", StringComparison.Ordinal);

    if (invalid_identity) {
      return false;
    }

    foreach (char value in identity) {
      if (value is not ((>= 'a' and <= 'z') or '-' or '.')) {
        return false;
      }
    }

    return true;
  }

  public static bool IsValidIdentity (ReadOnlySpan<byte> identity) {
    if (identity.IsEmpty || identity.Length > MaxIdentityLength) {
      return false;
    }

    if (identity.Length is 1 && identity[0] is (byte)'.') {
      return false;
    }

    for (int index = 0; index < identity.Length; index += 1) {
      byte current = identity[index];
      bool invalid_char = current is not (
        (>= (byte)'a' and <= (byte)'z') or (byte)'-' or (byte)'.'
      );

      if (invalid_char) {
        return false;
      }

      bool repeated_dot = current is (byte)'.'
        && index > 0
        && identity[index - 1] is (byte)'.';

      if (repeated_dot) {
        return false;
      }
    }

    return true;
  }
}

public readonly struct SliceFrontMatterLines {
  public required LineRange Identity { get; init; }

  public required LineRange Created { get; init; }

  public required LineRange Append { get; init; }

  public required LineRange Archived { get; init; }
}

public readonly struct SliceFrontMatterLayout {
  private const uint FrontMatterContentStart = 4;

  public const int PreservedRangeCapacity = 5;

  public SliceFrontMatterLayout (uint body_start, uint content_end) {
    this.BodyStart = body_start;
    this.ContentEnd = content_end;
    this.Error = ReadSliceError.None;
  }

  [SetsRequiredMembers]
  public SliceFrontMatterLayout (ReadSliceError error) {
    this.Error = error;
  }

  public readonly uint BodyStart;

  public readonly uint ContentEnd;

  public required SliceFrontMatterFields Fields { get; init; }

  public required SliceFrontMatterLines Lines { get; init; }

  public readonly ReadSliceError Error;

  public int CollectPreservedRanges (Span<LineRange> destination) {
    if (destination.Length < PreservedRangeCapacity) {
      return 0;
    }

    Span<LineRange> lines = stackalloc LineRange[4];
    int line_count = 0;

    AddLine (this.Lines.Identity, lines, ref line_count);
    AddLine (this.Lines.Created, lines, ref line_count);
    AddLine (this.Lines.Append, lines, ref line_count);
    AddLine (this.Lines.Archived, lines, ref line_count);

    for (int index = 1; index < line_count; index += 1) {
      var current = lines[index];
      int target = index - 1;

      while (target >= 0 && lines[target].Start > current.Start) {
        lines[target + 1] = lines[target];
        target -= 1;
      }

      lines[target + 1] = current;
    }

    uint cursor = FrontMatterContentStart;
    int count = 0;

    for (int index = 0; index < line_count; index += 1) {
      var line = lines[index];

      if (line.Start > cursor) {
        destination[count] = new LineRange (cursor, line.Start);
        count += 1;
      }

      if (line.End > cursor) {
        cursor = line.End;
      }
    }

    if (cursor < this.ContentEnd) {
      destination[count] = new LineRange (cursor, this.ContentEnd);
      count += 1;
    }

    return count;
  }

  private static void AddLine (
    LineRange line,
    Span<LineRange> lines,
    ref int count
  ) {
    if (line.IsEmpty) {
      return;
    }

    lines[count] = line;
    count += 1;
  }
}

public static partial class SliceFrontMatter {
  private const int ReadBufferSize = 4096;
  private const long LargeFileLimit = 2 * 1024 * 1024;

  public static SliceFrontMatterLayout ReadFileLayout (SafeFileHandle handle) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadFileLayout (handle, buffer);
  }

  public static SliceFrontMatterLayout ReadFileLayout (
    SafeFileHandle handle,
    Span<byte> buffer
  ) => ReadFileLayoutCore (handle, buffer, false);

  public static SliceFrontMatterLayout ReadLargeFileLayout (
    SafeFileHandle handle
  ) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadLargeFileLayout (handle, buffer);
  }

  public static SliceFrontMatterLayout ReadLargeFileLayout (
    SafeFileHandle handle,
    Span<byte> buffer
  ) => ReadFileLayoutCore (handle, buffer, true);

  private static SliceFrontMatterLayout ReadFileLayoutCore (
    SafeFileHandle handle,
    Span<byte> buffer,
    bool allow_large_file
  ) => RandomAccess.GetLength (handle) switch {
    0 => new SliceFrontMatterLayout (ReadSliceError.FrontMatterMissing),
    > uint.MaxValue => new SliceFrontMatterLayout (ReadSliceError.FileTooLarge),
    > LargeFileLimit when !allow_large_file
      => new SliceFrontMatterLayout (ReadSliceError.FileTooLarge),
    _ => ReadFrontMatter (handle, buffer),
  };
}
