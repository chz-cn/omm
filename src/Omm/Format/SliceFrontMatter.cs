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
  public required string Identity { get; init; }

  public required DateTime Created { get; init; }

  public SliceAppend Append { get; init; }

  public DateTime Archived { get; init; }
}

public readonly struct SliceFrontMatterLines {
  public required LineRange Identity { get; init; }

  public required LineRange Created { get; init; }

  public required LineRange Append { get; init; }

  public required LineRange Archived { get; init; }
}

public readonly struct SliceFrontMatterLayout {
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
}

public static partial class SliceFrontMatter {
  private const int ReadBufferSize = 4096;
  private const int MaxIdentityLength = 64;
  private const long LargeFileLimit = 2 * 1024 * 1024;

  public static (
    SliceFrontMatterFields Fields,
    ReadSliceError Error
  ) ReadFile (SafeFileHandle handle)
    => ReadFileLayout (handle) switch {
      {
        Error: ReadSliceError.None,
        Fields: var fields
      } => (fields, ReadSliceError.None),
      { Error: var err } => (default, err),
    };

  public static SliceFrontMatterLayout ReadFileLayout (
    SafeFileHandle handle) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadFileLayout (handle, buffer);
  }

  public static SliceFrontMatterLayout ReadFileLayout (
    SafeFileHandle handle, Span<byte> buffer)
    => ReadFileLayoutCore (handle, buffer, false);

  public static SliceFrontMatterLayout ReadLargeFileLayout (
    SafeFileHandle handle) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadLargeFileLayout (handle, buffer);
  }

  public static SliceFrontMatterLayout ReadLargeFileLayout (
    SafeFileHandle handle, Span<byte> buffer)
    => ReadFileLayoutCore (handle, buffer, true);

  private static SliceFrontMatterLayout ReadFileLayoutCore (
    SafeFileHandle handle, Span<byte> buffer, bool allow_large_file) {
    long file_len = RandomAccess.GetLength (handle);

    if (file_len is 0) {
      return new (ReadSliceError.FrontMatterMissing);
    }

    if (file_len > uint.MaxValue
      || (!allow_large_file && file_len > LargeFileLimit)) {
      return new (ReadSliceError.FileTooLarge);
    }

    return ReadFrontMatter (handle, buffer);
  }
}
