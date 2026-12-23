// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security;

using Omm.Paths;
using Omm.Slices;
using Omm.Yaml;

namespace Omm.Format;

public readonly struct SliceFrontMatterFields () {
  public required string Identity { get; init; }

  public required DateTime Created { get; init; }

  public SliceAppend Append { get; init; } = (SliceAppend)(-1);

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
  ) ReadFile (string path)
    => ReadFileLayout (path) switch {
      {
        Error: ReadSliceError.None,
        Fields: var fields
      } => (fields, ReadSliceError.None),
      { Error: var err } => (default, err),
    };

  public static SliceFrontMatterLayout ReadFileLayout (string path) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadFileLayout (path, buffer);
  }

  public static SliceFrontMatterLayout ReadFileLayout (
    string path, Span<byte> buffer)
    => ReadFileLayoutCore (path, buffer, false);

  public static SliceFrontMatterLayout ReadLargeFileLayout (string path) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadLargeFileLayout (path, buffer);
  }

  public static SliceFrontMatterLayout ReadLargeFileLayout (
    string path, Span<byte> buffer)
    => ReadFileLayoutCore (path, buffer, true);

  private static SliceFrontMatterLayout ReadFileLayoutCore (
    string path, Span<byte> buffer, bool allow_large_file) {
    try {
      using var handle = File.OpenHandle (
        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
      );

      long file_len = RandomAccess.GetLength (handle);

      if (file_len is 0) {
        return Failure (ReadSliceError.FrontMatterMissing);
      }

      if (file_len > uint.MaxValue
        || (!allow_large_file && file_len > LargeFileLimit)) {
        return Failure (ReadSliceError.FileTooLarge);
      }

      Span<byte> key_buffer = stackalloc byte[MaxKeyLength];
      Span<byte> value_buffer = stackalloc byte[MaxIdentityLength];
      Parser parser = new (key_buffer, value_buffer);
      long offset = 0;

      while (parser.Status is ParserStatus.NeedMore) {
        int read = RandomAccess.Read (handle, buffer, offset);

        if (read is 0) {
          break;
        }

        offset += read;
        parser.Feed (buffer[..read]);
      }

      if (parser.Status is ParserStatus.NeedMore) {
        parser.Finish ();
      }

      return parser.ToLayout ();
    }
    catch (FileNotFoundException) {
      return Failure (ClassifyMissingPath (path));
    }
    catch (DirectoryNotFoundException) {
      return Failure (ClassifyMissingPath (path));
    }
    catch (PathTooLongException) {
      return Failure (ReadSliceError.IoFailure);
    }
    catch (IOException) {
      return Failure (ReadSliceError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return Failure (ReadSliceError.IoFailure);
    }
    catch (ArgumentException) {
      return Failure (ReadSliceError.IoFailure);
    }
    catch (NotSupportedException) {
      return Failure (ReadSliceError.IoFailure);
    }
    catch (SecurityException) {
      return Failure (ReadSliceError.IoFailure);
    }
  }

  private static SliceFrontMatterLayout Failure (ReadSliceError error)
    => new (error);

  private static ReadSliceError ClassifyMissingPath (string path)
    => PathRules.ClassifyNotFound (path) is PathEntryStatus.Missing
      ? ReadSliceError.SliceNotFound
      : ReadSliceError.IoFailure;
}
