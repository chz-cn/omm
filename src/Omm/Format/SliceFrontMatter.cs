// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;

using Microsoft.Win32.SafeHandles;

using Omm.Slices;
using Omm.Yaml;

namespace Omm.Format;

/// <summary>Holds the parsed front matter fields of a slice.</summary>
public readonly struct SliceFrontMatterFields () {
  /// <summary>Gets the maximum identity length in bytes.</summary>
  public const int MaxIdentityLength = 64;

  /// <summary>Gets or initializes the slice identity.</summary>
  public required string Identity { get; init; }

  /// <summary>Gets or initializes the UTC creation time.</summary>
  public required DateTime Created { get; init; }

  /// <summary>Gets or initializes the append style.</summary>
  public SliceAppend Append { get; init; }

  /// <summary>Gets or initializes the UTC archiving time.</summary>
  public DateTime Archived { get; init; }

  /// <summary>Validates the fields and classifies the slice style.</summary>
  /// <returns>The slice style and outcome of validation.</returns>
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

  /// <summary>Determines whether a string is a valid slice identity.</summary>
  /// <param name="identity">The identity text to validate.</param>
  public static bool IsValidIdentity (string identity) {
    bool invalid_identity = string.IsNullOrEmpty (identity)
      || identity.Length > MaxIdentityLength
      || identity is "."
      || identity.Contains ("..", StringComparison.Ordinal);

    if (invalid_identity) {
      return false;
    }

    foreach (char value in identity) {
      if (value is not (
        (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '.'
      )) {
        return false;
      }
    }

    return true;
  }

  /// <summary>Determines whether UTF-8 bytes form a valid identity.</summary>
  /// <param name="identity">The identity bytes to validate.</param>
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
        (>= (byte)'a' and <= (byte)'z')
        or (>= (byte)'0' and <= (byte)'9')
        or (byte)'-'
        or (byte)'.'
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

/// <summary>Holds the source line range of each front matter field.</summary>
public readonly struct SliceFrontMatterLines {
  /// <summary>Gets or initializes the identity field line range.</summary>
  public required LineRange Identity { get; init; }

  /// <summary>Gets or initializes the created field line range.</summary>
  public required LineRange Created { get; init; }

  /// <summary>Gets or initializes the append field line range.</summary>
  public required LineRange Append { get; init; }

  /// <summary>Gets or initializes the archived field line range.</summary>
  public required LineRange Archived { get; init; }
}

/// <summary>Describes parsed slice front matter layout and fields.</summary>
public readonly struct SliceFrontMatterLayout {
  private const uint FrontMatterContentStart = 4;

  /// <summary>Gets the maximum number of preserved content ranges.</summary>
  public const int PreservedRangeCapacity = 5;

  /// <summary>Initializes a layout for parsed front matter.</summary>
  /// <param name="body_start">The offset where the slice body starts.</param>
  /// <param name="content_end">The offset where the front matter ends.</param>
  public SliceFrontMatterLayout (uint body_start, uint content_end) {
    this.BodyStart = body_start;
    this.ContentEnd = content_end;
    this.Error = ReadSliceError.None;
  }

  /// <summary>Initializes a failed layout with the given error.</summary>
  /// <param name="error">The error that describes the outcome.</param>
  [SetsRequiredMembers]
  public SliceFrontMatterLayout (ReadSliceError error) {
    this.Error = error;
  }

  /// <summary>Gets the byte offset where the slice body starts.</summary>
  public readonly uint BodyStart;

  /// <summary>Gets the byte offset where the content ends.</summary>
  public readonly uint ContentEnd;

  /// <summary>Gets or initializes the parsed front matter fields.</summary>
  public required SliceFrontMatterFields Fields { get; init; }

  /// <summary>Gets or initializes the field line ranges.</summary>
  public required SliceFrontMatterLines Lines { get; init; }

  /// <summary>Gets the outcome of reading the front matter.</summary>
  public readonly ReadSliceError Error;

  /// <summary>Collects front matter ranges outside standard fields.</summary>
  /// <param name="destination">The buffer for the preserved ranges.</param>
  /// <returns>The number of ranges written to the destination.</returns>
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

/// <summary>Reads and parses slice front matter from open files.</summary>
public static partial class SliceFrontMatter {
  private const int ReadBufferSize = 4096;
  private const long LargeFileLimit = 2 * 1024 * 1024;

  /// <summary>Reads the front matter layout from an open slice file.</summary>
  /// <param name="handle">The open handle of the slice file.</param>
  public static SliceFrontMatterLayout ReadFileLayout (SafeFileHandle handle) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadFileLayout (handle, buffer);
  }

  /// <summary>Reads the layout using a caller-provided buffer.</summary>
  /// <param name="handle">The open handle of the slice file.</param>
  /// <param name="buffer">The scratch buffer used to read file bytes.</param>
  public static SliceFrontMatterLayout ReadFileLayout (
    SafeFileHandle handle,
    Span<byte> buffer
  ) => ReadFileLayoutCore (handle, buffer, false);

  /// <summary>Reads a layout without the standard file size limit.</summary>
  /// <param name="handle">The open handle of the slice file.</param>
  public static SliceFrontMatterLayout ReadLargeFileLayout (
    SafeFileHandle handle
  ) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadLargeFileLayout (handle, buffer);
  }

  /// <summary>Reads a large file layout using the given buffer.</summary>
  /// <param name="handle">The open handle of the slice file.</param>
  /// <param name="buffer">The scratch buffer used to read file bytes.</param>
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
    > uint.MaxValue => new SliceFrontMatterLayout (
      ReadSliceError.FileTooLarge
    ),
    > LargeFileLimit when !allow_large_file
      => new SliceFrontMatterLayout (ReadSliceError.FileTooLarge),
    _ => ReadFrontMatter (handle, buffer),
  };
}
