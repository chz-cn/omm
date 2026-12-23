// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;

using Omm.Paths;
using Omm.Slices;
using Omm.Yaml;

namespace Omm.Format;

public readonly struct SliceFrontMatterFields (
  string identity,
  DateTime created,
  SliceAppend? append,
  DateTime? archived
) {
  public string Identity { get; } = identity;

  public DateTime Created { get; } = created;

  public SliceAppend? Append { get; } = append;

  public DateTime? Archived { get; } = archived;
}

public readonly struct SliceFrontMatterLayout (
  SliceFrontMatterFields fields,
  uint bodyStart,
  uint contentEnd,
  ReadSliceError error,
  ReadSliceWarning warning,
  LineRange identityLine,
  LineRange createdLine,
  LineRange appendLine,
  LineRange archivedLine
) {
  public SliceFrontMatterLayout (ReadSliceError error)
    : this (
      default,
      0,
      0,
      error,
      ReadSliceWarning.None,
      default,
      default,
      default,
      default
    ) {
  }

  public SliceFrontMatterFields Fields { get; } = fields;

  public uint BodyStart { get; } = bodyStart;

  public uint ContentEnd { get; } = contentEnd;

  public uint FrontMatterEnd => this.ContentEnd;

  public ReadSliceError Error { get; } = error;

  public ReadSliceWarning Warning { get; } = warning;

  public LineRange IdentityLine { get; } = identityLine;

  public LineRange CreatedLine { get; } = createdLine;

  public LineRange AppendLine { get; } = appendLine;

  public LineRange ArchivedLine { get; } = archivedLine;
}

public static partial class SliceFrontMatter {
  private const int ReadBufferSize = 4096;
  private const int MaxIdentityLength = 64;
  private const long LargeFileWarningThreshold = 2 * 1024 * 1024;

  public static (
    SliceFrontMatterFields Fields,
    ReadSliceWarning Warning,
    ReadSliceError Error
  ) ReadFile (string path)
    => ReadFileLayout (path) switch {
      {
        Fields: var fields,
        Warning: var warning,
        Error: ReadSliceError.None
      } => (fields, warning, ReadSliceError.None),
      { Error: var err } => (default, ReadSliceWarning.None, err)
    };

  public static SliceFrontMatterLayout ReadFileLayout (string path) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadFileLayout (path, buffer);
  }

  public static SliceFrontMatterLayout ReadFileLayout (
    string path, Span<byte> buffer)
    => ReadFileLayoutCore (path, buffer, suppressLargeFileWarning: false);

  public static SliceFrontMatterLayout ReadLargeFileLayout (string path) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadLargeFileLayout (path, buffer);
  }

  public static SliceFrontMatterLayout ReadLargeFileLayout (
    string path, Span<byte> buffer)
    => ReadFileLayoutCore (path, buffer, suppressLargeFileWarning: true);

  private static SliceFrontMatterLayout ReadFileLayoutCore (
    string path, Span<byte> buffer, bool suppressLargeFileWarning) {
    try {
      using var handle = File.OpenHandle (
        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
      );

      long fileLength = RandomAccess.GetLength (handle);

      if (fileLength is 0) {
        return ReadFailure (ReadSliceError.FrontMatterMissing);
      }

      if (fileLength > uint.MaxValue) {
        return ReadFailure (ReadSliceError.FileTooLarge);
      }

      ReadSliceWarning warning =
        !suppressLargeFileWarning
        && fileLength > LargeFileWarningThreshold
          ? ReadSliceWarning.LargeFile
          : ReadSliceWarning.None;
      Span<byte> keyBuffer = stackalloc byte[MaxKeyLength];
      Span<byte> valueBuffer = stackalloc byte[MaxIdentityLength];
      Parser parser = new (keyBuffer, valueBuffer);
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

      return parser.ToLayout (warning);
    }
    catch (FileNotFoundException) {
      return ReadFailure (ClassifyMissingPath (path));
    }
    catch (DirectoryNotFoundException) {
      return ReadFailure (ClassifyMissingPath (path));
    }
    catch (PathTooLongException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (IOException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (ArgumentException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (NotSupportedException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
    catch (SecurityException) {
      return ReadFailure (ReadSliceError.IoFailure);
    }
  }

  private static SliceFrontMatterLayout ReadFailure (ReadSliceError error)
    => new (error);

  private static ReadSliceError ClassifyMissingPath (string path)
    => PathRules.ClassifyNotFound (path) is PathEntryStatus.Missing
      ? ReadSliceError.SliceNotFound
      : ReadSliceError.IoFailure;
}
