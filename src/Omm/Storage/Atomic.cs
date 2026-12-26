// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;
using System.Threading;

using Microsoft.Win32.SafeHandles;

using Omm.Format;
using Omm.Slices;
using Omm.Yaml;

namespace Omm.Storage;

public enum LockResult {
  Acquired = 0,
  Busy = 1,
  IoFailure = 2,
}

public enum AtomicWriteKind {
  Create = 0,
  Append = 1,
  Archive = 2,
}

public enum AtomicWriteResult {
  Success = 0,
  AlreadyExists = 1,
  IoFailure = 2,
}

public static class Atomic {
  private const int MaxRetries = 3;
  private const int BaseDelayMilliseconds = 10;
  private const int FrontMatterContentStart = 4;

  public static LockResult Acquire (string lockPath) {
    for (int attempt = 0; attempt <= MaxRetries; attempt++) {
      try {
        using var stream = new FileStream (
          lockPath,
          FileMode.CreateNew,
          FileAccess.Write,
          FileShare.None
        );

        return LockResult.Acquired;
      }
      catch (UnauthorizedAccessException) {
        return LockResult.IoFailure;
      }
      catch (IOException exception) when (
        IsLockContention (lockPath, exception)) {
        if (!WaitBeforeRetry (attempt)) {
          return LockResult.Busy;
        }
      }
      catch (IOException) {
        return LockResult.IoFailure;
      }
      catch (ArgumentException) {
        return LockResult.IoFailure;
      }
      catch (NotSupportedException) {
        return LockResult.IoFailure;
      }
      catch (SecurityException) {
        return LockResult.IoFailure;
      }
    }

    return LockResult.Busy;
  }

  public static void Release (string lockPath) {
    try {
      File.Delete (lockPath);
    }
    catch (IOException) {
      // A failed release leaves the lock for manual removal.
    }
    catch (UnauthorizedAccessException) {
      // A failed release leaves the lock for manual removal.
    }
    catch (ArgumentException) {
      // A failed release leaves the lock for manual removal.
    }
    catch (NotSupportedException) {
      // A failed release leaves the lock for manual removal.
    }
    catch (SecurityException) {
      // A failed release leaves the lock for manual removal.
    }
  }

  private static bool IsLockContention (
    string lockPath, IOException exception) {
    int code = exception.HResult & 0xFFFF;
    bool isContentionCode = OperatingSystem.IsWindows ()
      ? code is 0x20 or 0x21 or 0x50 or 0xB7
      : code is 0x11;

    if (!isContentionCode) {
      return false;
    }

    if (OperatingSystem.IsWindows () && code is (0x20 or 0x21)) {
      return true;
    }

    try {
      var attributes = File.GetAttributes (lockPath);

      if ((attributes & FileAttributes.Directory) != 0) {
        return false;
      }
    }
    catch (FileNotFoundException) {
      // The lock file existed when creation failed and is now gone.
    }
    catch (DirectoryNotFoundException) {
      return false;
    }
    catch (UnauthorizedAccessException) {
      return false;
    }
    catch (PathTooLongException) {
      return false;
    }
    catch (IOException) {
      return false;
    }
    catch (ArgumentException) {
      return false;
    }
    catch (NotSupportedException) {
      return false;
    }
    catch (SecurityException) {
      return false;
    }

    return CanCreateInDirectory (lockPath);
  }

  private static bool CanCreateInDirectory (string path) {
    string directory = Path.GetDirectoryName (path) ?? "";
    string probePath = Path.Combine (
      directory, ".omm-lock-probe-" + CreateFileToken ()
    );

    try {
      using var probe = new FileStream (
        probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None
      );

      return true;
    }
    catch (PathTooLongException) {
      return false;
    }
    catch (IOException) {
      return false;
    }
    catch (UnauthorizedAccessException) {
      return false;
    }
    catch (ArgumentException) {
      return false;
    }
    catch (NotSupportedException) {
      return false;
    }
    catch (SecurityException) {
      return false;
    }
    finally {
      try {
        File.Delete (probePath);
      }
      catch (IOException) {
        // Best effort cleanup of the contention probe.
      }
      catch (UnauthorizedAccessException) {
        // Best effort cleanup of the contention probe.
      }
      catch (ArgumentException) {
        // Best effort cleanup of the contention probe.
      }
      catch (NotSupportedException) {
        // Best effort cleanup of the contention probe.
      }
      catch (SecurityException) {
        // Best effort cleanup of the contention probe.
      }
    }
  }

  private static bool WaitBeforeRetry (int attempt) {
    if (attempt >= MaxRetries) {
      return false;
    }

    TimeSpan delay = TimeSpan.FromMilliseconds (
      BaseDelayMilliseconds * (1 << attempt)
    );

    Thread.Sleep (delay);
    return true;
  }

  private static string CreateFileToken () {
    Span<char> chars = stackalloc char[32];
    _ = Guid.NewGuid ().TryFormat (chars, out int written, "N");

    return new string (chars[..written]);
  }

  public static AtomicWriteResult Write (
    string targetPath,
    bool overwrite,
    AtomicWriteKind kind,
    SliceMeta meta,
    ArchivedSliceMeta archivedMeta,
    DateTime timestamp,
    ReadOnlySpan<byte> content,
    SliceFrontMatterLayout layout,
    byte[] buffer
  ) {
    string? tempPath = null;

    try {
      string directory = Path.GetDirectoryName (targetPath) ?? "";
      string temp = Path.Combine (
        directory,
        "." + Path.GetFileName (targetPath) + "."
          + CreateFileToken () + ".tmp"
      );

      tempPath = temp;

      using (var destination = File.OpenHandle (
        temp, FileMode.CreateNew, FileAccess.Write, FileShare.None
      )) {
        long position = 0;

        switch (kind) {
          case AtomicWriteKind.Create:
            if (!TryWriteHeader (destination, ref position, buffer, meta)) {
              return AtomicWriteResult.IoFailure;
            }

            WriteLiteral (destination, ref position, "---"u8);
            break;
          case AtomicWriteKind.Append:
            if (meta.Append is not SliceAppend append) {
              return AtomicWriteResult.IoFailure;
            }

            if (!TryCopyExistingFile (
              targetPath, destination, ref position, buffer
            )) {
              return AtomicWriteResult.IoFailure;
            }

            if (!TryWriteAppendContent (
              destination,
              ref position,
              buffer,
              append,
              timestamp,
              content
            )) {
              return AtomicWriteResult.IoFailure;
            }

            break;
          case AtomicWriteKind.Archive:
            if (!TryWriteArchiveContent (
              targetPath,
              destination,
              ref position,
              archivedMeta,
              layout,
              buffer
            )) {
              return AtomicWriteResult.IoFailure;
            }

            break;
          default:
            return AtomicWriteResult.IoFailure;
        }

        RandomAccess.FlushToDisk (destination);
      }

      try {
        File.Move (temp, targetPath, overwrite);
      }
      catch (IOException) when (
        !overwrite && EntryExists (targetPath)) {
        return AtomicWriteResult.AlreadyExists;
      }
      catch (UnauthorizedAccessException) when (
        !overwrite && EntryExists (targetPath)) {
        return AtomicWriteResult.AlreadyExists;
      }

      tempPath = null;
      return AtomicWriteResult.Success;
    }
    catch (PathTooLongException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (IOException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (ArgumentException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (NotSupportedException) {
      return AtomicWriteResult.IoFailure;
    }
    catch (SecurityException) {
      return AtomicWriteResult.IoFailure;
    }
    finally {
      if (tempPath is not null) {
        try {
          File.Delete (tempPath);
        }
        catch (IOException) {
          // Best effort cleanup; the target file is never modified.
        }
        catch (UnauthorizedAccessException) {
          // Best effort cleanup; the target file is never modified.
        }
        catch (ArgumentException) {
          // Best effort cleanup; the target file is never modified.
        }
        catch (NotSupportedException) {
          // Best effort cleanup; the target file is never modified.
        }
        catch (SecurityException) {
          // Best effort cleanup; the target file is never modified.
        }
      }
    }
  }

  private static bool TryWriteAppendContent (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    SliceAppend append,
    DateTime timestamp,
    ReadOnlySpan<byte> content
  ) {
    WriteLiteral (destination, ref position, "\n\n"u8);
    WriteBytes (destination, ref position, buffer, content);

    switch (append) {
      case SliceAppend.None:
        return true;
      case SliceAppend.Divider:
        WriteLiteral (destination, ref position, "\n\n---"u8);
        return true;
      case SliceAppend.Timestamp:
        Span<byte> timestamp_bytes = stackalloc byte[20];

        if (Timestamp.TryFormatTo (timestamp, timestamp_bytes) is 0) {
          return false;
        }

        WriteLiteral (destination, ref position, "\n\n> "u8);
        WriteLiteral (destination, ref position, timestamp_bytes);
        WriteLiteral (destination, ref position, "\n\n---"u8);
        return true;
      default:
        return false;
    }
  }

  private static void WriteLiteral (
    SafeFileHandle destination,
    ref long position,
    ReadOnlySpan<byte> data
  ) {
    RandomAccess.Write (destination, data, position);
    position += data.Length;
  }

  private static bool TryWriteHeader (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    SliceMeta meta
  ) {
    int written = meta.TryFormatTo (buffer);

    if (written is 0) {
      return false;
    }

    RandomAccess.Write (destination, buffer[..written], position);
    position += written;
    return true;
  }

  private static bool TryWriteHeader (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    ArchivedSliceMeta meta
  ) {
    int written = meta.TryFormatTo (buffer);

    if (written is 0) {
      return false;
    }

    RandomAccess.Write (destination, buffer[..written], position);
    position += written;
    return true;
  }

  private static void WriteBytes (
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer,
    ReadOnlySpan<byte> data
  ) {
    while (!data.IsEmpty) {
      int count = Math.Min (data.Length, buffer.Length);
      data[..count].CopyTo (buffer);
      RandomAccess.Write (destination, buffer[..count], position);
      position += count;
      data = data[count..];
    }
  }

  private static bool TryCopyRange (
    SafeFileHandle source,
    long sourceLength,
    SafeFileHandle destination,
    ref long position,
    long start,
    long length,
    Span<byte> buffer
  ) {
    if (start < 0 || length < 0 || start > sourceLength - length) {
      return false;
    }

    long readPosition = start;
    long remaining = length;

    while (remaining > 0) {
      int wanted = (int)Math.Min (remaining, buffer.Length);
      int read = RandomAccess.Read (
        source, buffer[..wanted], readPosition
      );

      if (read is 0) {
        return false;
      }

      RandomAccess.Write (destination, buffer[..read], position);
      readPosition += read;
      position += read;
      remaining -= read;
    }

    return true;
  }

  private static bool TryCopyExistingFile (
    string path,
    SafeFileHandle destination,
    ref long position,
    Span<byte> buffer
  ) {
    using var source = File.OpenHandle (
      path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    long sourceLength = RandomAccess.GetLength (source);

    return TryCopyRange (
      source, sourceLength, destination, ref position,
      0, sourceLength, buffer
    );
  }

  private static bool TryWriteArchiveContent (
    string sourcePath,
    SafeFileHandle destination,
    ref long position,
    ArchivedSliceMeta meta,
    SliceFrontMatterLayout layout,
    Span<byte> buffer
  ) {
    if (!TryWriteHeader (destination, ref position, buffer, meta)) {
      return false;
    }

    using var source = File.OpenHandle (
      sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite
    );
    long sourceLength = RandomAccess.GetLength (source);

    if (!TryCopyUncoveredFrontMatter (
      source, sourceLength, destination, ref position, layout, buffer
    )) {
      return false;
    }

    WriteLiteral (destination, ref position, "---"u8);
    return TryCopyRange (
      source,
      sourceLength,
      destination,
      ref position,
      layout.BodyStart,
      sourceLength - (long)layout.BodyStart,
      buffer
    );
  }

  private static bool TryCopyUncoveredFrontMatter (
    SafeFileHandle source,
    long sourceLength,
    SafeFileHandle destination,
    ref long position,
    SliceFrontMatterLayout layout,
    Span<byte> buffer
  ) {
    Span<uint> starts = stackalloc uint[4];
    Span<uint> ends = stackalloc uint[4];
    int count = 0;

    AddLineRange (layout.Lines.Identity, starts, ends, ref count);
    AddLineRange (layout.Lines.Created, starts, ends, ref count);
    AddLineRange (layout.Lines.Append, starts, ends, ref count);
    AddLineRange (layout.Lines.Archived, starts, ends, ref count);

    for (int index = 1; index < count; index++) {
      uint start = starts[index];
      uint end = ends[index];
      int target = index - 1;

      while (target >= 0 && starts[target] > start) {
        starts[target + 1] = starts[target];
        ends[target + 1] = ends[target];
        target--;
      }

      starts[target + 1] = start;
      ends[target + 1] = end;
    }

    long cursor = FrontMatterContentStart;
    long contentEnd = layout.ContentEnd;

    for (int index = 0; index < count; index++) {
      long start = starts[index];
      long end = ends[index];

      if (start > cursor && !TryCopyRange (
        source, sourceLength, destination, ref position,
        cursor, start - cursor, buffer
      )) {
        return false;
      }

      if (end > cursor) {
        cursor = end;
      }
    }

    if (cursor < contentEnd) {
      return TryCopyRange (
        source, sourceLength, destination, ref position,
        cursor, contentEnd - cursor, buffer
      );
    }

    return true;
  }

  private static void AddLineRange (
    LineRange line,
    Span<uint> starts,
    Span<uint> ends,
    ref int count
  ) {
    if (line.IsEmpty) {
      return;
    }

    starts[count] = line.Start;
    ends[count] = line.End;
    count++;
  }

  private static bool EntryExists (string path) {
    try {
      _ = File.GetAttributes (path);

      return true;
    }
    catch (FileNotFoundException) {
      return false;
    }
    catch (DirectoryNotFoundException) {
      return false;
    }
    catch (UnauthorizedAccessException) {
      return false;
    }
    catch (PathTooLongException) {
      return false;
    }
    catch (IOException) {
      return false;
    }
    catch (ArgumentException) {
      return false;
    }
    catch (NotSupportedException) {
      return false;
    }
    catch (SecurityException) {
      return false;
    }
  }
}
