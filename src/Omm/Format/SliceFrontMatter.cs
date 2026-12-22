// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;

using Omm.Paths;
using Omm.Slices;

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

public readonly struct SliceFrontMatterLineRange (int start, int end) {
  public int Start { get; } = start;

  public int End { get; } = end;

  public bool IsEmpty => this.Start == this.End;
}

public readonly struct SliceFrontMatterLayout (
  SliceFrontMatterFields fields,
  int bodyStart,
  int contentEnd,
  ReadSliceError error,
  SliceFrontMatterLineRange identityLine,
  SliceFrontMatterLineRange createdLine,
  SliceFrontMatterLineRange appendLine,
  SliceFrontMatterLineRange archivedLine
) {
  public SliceFrontMatterLayout (ReadSliceError error)
    : this (
      default,
      0,
      0,
      error,
      default,
      default,
      default,
      default
    ) {
  }

  public SliceFrontMatterFields Fields { get; } = fields;

  public int BodyStart { get; } = bodyStart;

  public int ContentEnd { get; } = contentEnd;

  public int FrontMatterEnd => this.ContentEnd;

  public ReadSliceError Error { get; } = error;

  public SliceFrontMatterLineRange IdentityLine { get; } = identityLine;

  public SliceFrontMatterLineRange CreatedLine { get; } = createdLine;

  public SliceFrontMatterLineRange AppendLine { get; } = appendLine;

  public SliceFrontMatterLineRange ArchivedLine { get; } = archivedLine;
}

public static partial class SliceFrontMatter {
  private const int ReadBufferSize = 4096;
  private const int MaxIdentityLength = 64;

  public static (
    SliceFrontMatterFields Fields, ReadSliceError Error
  ) ReadFile (string path)
    => ReadFileLayout (path) switch {
      { Fields: var fields, Error: ReadSliceError.None } => (fields, ReadSliceError.None),
      { Error: var err } => (default, err)
    };

  public static SliceFrontMatterLayout ReadFileLayout (string path) {
    Span<byte> buffer = stackalloc byte[ReadBufferSize];

    return ReadFileLayout (path, buffer);
  }

  public static SliceFrontMatterLayout ReadFileLayout (
    string path, Span<byte> buffer) {
    try {
      using var handle = File.OpenHandle (
        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
      );

      if (RandomAccess.GetLength (handle) is 0) {
        return ReadFailure (ReadSliceError.FrontMatterMissing);
      }

      Span<byte> valueBuffer = stackalloc byte[MaxIdentityLength];
      Parser parser = new (valueBuffer);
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
