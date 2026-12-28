// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;
using System.Threading;

using Microsoft.Win32.SafeHandles;

using Omm.Paths;
using Omm.Slices;

namespace Omm.Storage;

/// <summary>Provides atomic file operations for one target path.</summary>
public readonly struct Atomic {
  private const int MaxLockRetries = 3;
  private const int BaseLockDelayMilliseconds = 10;

  private readonly string _path;

  private Atomic (string path) {
    this._path = path;
  }

  /// <summary>Creates an atomic file target for the given path.</summary>
  /// <param name="path">The target file path.</param>
  /// <returns>The target and creation outcome.</returns>
  public static (Atomic Atomic, AtomicCreateError Error) TryCreate (
    string path
  ) => PathRules.IsUsablePath (path) switch {
    true => (new Atomic (path), AtomicCreateError.None),
    false => (default, AtomicCreateError.InvalidPath),
  };

  /// <summary>Opens the target file for shared reading.</summary>
  /// <returns>The opened file handle and open outcome.</returns>
  public (SafeFileHandle Handler, AtomicOpenError Error) TryOpen () {
    try {
      var handle = File.OpenHandle (
        this._path,
        FileMode.Open,
        FileAccess.Read,
        FileShare.Read
      );

      return (handle, AtomicOpenError.None);
    }
    catch (FileNotFoundException) {
      return (null!, AtomicOpenError.NotFound);
    }
    catch (DirectoryNotFoundException) {
      return (null!, AtomicOpenError.NotFound);
    }
    catch (PathTooLongException) {
      return (null!, AtomicOpenError.IoFailure);
    }
    catch (IOException) {
      return (null!, AtomicOpenError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (null!, AtomicOpenError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null!, AtomicOpenError.IoFailure);
    }
    catch (SecurityException) {
      return (null!, AtomicOpenError.IoFailure);
    }
  }

  /// <summary>Tries once to acquire an exclusive lock file.</summary>
  /// <param name="lock_path">The path of the lock file.</param>
  /// <returns>The lock handle and lock outcome.</returns>
  public static (SafeFileHandle Handle, LockError Error) TryLock (
    string lock_path
  ) {
    if (!PathRules.IsUsablePath (lock_path)) {
      return (null!, LockError.InvalidPath);
    }

    try {
      var handle = File.OpenHandle (
        lock_path,
        FileMode.OpenOrCreate,
        FileAccess.ReadWrite,
        FileShare.None
      );

      return (handle, LockError.None);
    }
    catch (DirectoryNotFoundException) {
      return (null!, LockError.LockDirectoryNotFound);
    }
    catch (IOException exception) when (IsLockContention (exception)) {
      return (null!, LockError.Busy);
    }
    catch (PathTooLongException) {
      return (null!, LockError.IoFailure);
    }
    catch (IOException) {
      return (null!, LockError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (null!, LockError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null!, LockError.IoFailure);
    }
    catch (SecurityException) {
      return (null!, LockError.IoFailure);
    }

    static bool IsLockContention (IOException exception) {
      int code = exception.HResult & 0xFFFF;

      return OperatingSystem.IsWindows () switch {
        true => code is 0x20 or 0x21,
        false => code is 0x0B,
      };
    }
  }

  /// <summary>Acquires an exclusive lock file with retry backoff.</summary>
  /// <param name="lock_path">The path of the lock file.</param>
  /// <returns>The lock handle and lock outcome.</returns>
  public static (SafeFileHandle Handle, LockError Error) Lock (
    string lock_path
  ) {
    int attempt = 0;

    while (true) {
      var (handle, error) = TryLock (lock_path);

      if (error is not LockError.Busy || attempt >= MaxLockRetries) {
        return (handle, error);
      }

      var delay = TimeSpan.FromMilliseconds (
        BaseLockDelayMilliseconds << attempt
      );

      Thread.Sleep (delay);
      attempt += 1;
    }
  }

  /// <summary>Creates a new exclusive temporary file.</summary>
  /// <param name="temp_path">The path of the temporary file.</param>
  /// <returns>The temporary file handle and creation outcome.</returns>
  public static (SafeFileHandle Handle, TempError Error) CreateTemp (
    string temp_path
  ) {
    if (!PathRules.IsUsablePath (temp_path)) {
      return (null!, TempError.InvalidPath);
    }

    try {
      var handle = File.OpenHandle (
        temp_path,
        FileMode.CreateNew,
        FileAccess.Write,
        FileShare.None
      );

      return (handle, TempError.None);
    }
    catch (DirectoryNotFoundException) {
      return (null!, TempError.TempDirectoryNotFound);
    }
    catch (PathTooLongException) {
      return (null!, TempError.IoFailure);
    }
    catch (IOException) {
      return (null!, TempError.IoFailure);
    }
    catch (UnauthorizedAccessException) {
      return (null!, TempError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null!, TempError.IoFailure);
    }
    catch (SecurityException) {
      return (null!, TempError.IoFailure);
    }
  }

  /// <summary>Moves a temporary file onto the target path.</summary>
  /// <param name="temp_path">The path of the temporary file to move.</param>
  /// <param name="overwrite">Whether an existing file may be replaced.</param>
  /// <returns>The commit outcome.</returns>
  public CommitError Commit (string temp_path, bool overwrite) {
    if (!PathRules.IsUsablePath (temp_path)) {
      return CommitError.InvalidPath;
    }

    try {
      File.Move (temp_path, this._path, overwrite);
      return CommitError.None;
    }
    catch (IOException ex) when (!overwrite && IsAlreadyExists (ex)) {
      return CommitError.AlreadyExists;
    }
    catch (PathTooLongException) {
      return CommitError.IoFailure;
    }
    catch (IOException) {
      return CommitError.IoFailure;
    }
    catch (UnauthorizedAccessException) {
      return CommitError.IoFailure;
    }
    catch (NotSupportedException) {
      return CommitError.IoFailure;
    }
    catch (SecurityException) {
      return CommitError.IoFailure;
    }

    static bool IsAlreadyExists (IOException ex) {
      int code = ex.HResult & 0xFFFF;

      return OperatingSystem.IsWindows () switch {
        true => code is 0x50 or 0xB7,
        false => code is 0x11,
      };
    }
  }

  /// <summary>Reads the file length as an unsigned byte count.</summary>
  /// <param name="handle">The handle of the file to measure.</param>
  public static uint TryGetLength (SafeFileHandle handle)
    => RandomAccess.GetLength (handle) switch {
      < 0 => 0,
      >= uint.MaxValue => 0,
      var len => (uint)len,
    };

  /// <summary>Writes bytes at the given position and advances it.</summary>
  /// <param name="handle">The handle to write to.</param>
  /// <param name="data">The bytes to write.</param>
  /// <param name="position">Offset to write at, advanced on return.</param>
  /// <returns>True when the data was written; otherwise, false.</returns>
  public static bool TryWrite (
    SafeFileHandle handle,
    ReadOnlySpan<byte> data,
    ref uint position
  ) {
    if (data.Length > uint.MaxValue - position) {
      return false;
    }

    RandomAccess.Write (handle, data, position);
    position += (uint)data.Length;
    return true;
  }

  /// <summary>Copies a byte range from source to destination.</summary>
  /// <param name="source">The handle to read from.</param>
  /// <param name="start">Byte offset where the source range starts.</param>
  /// <param name="length">The number of bytes to copy.</param>
  /// <param name="destination">The handle to write to.</param>
  /// <param name="buffer">The caller-provided scratch buffer.</param>
  /// <param name="position">Destination offset, advanced on return.</param>
  /// <returns>True when the full range was copied; otherwise, false.</returns>
  public static bool TryCopyRange (
    SafeFileHandle source,
    uint start,
    uint length,
    SafeFileHandle destination,
    Span<byte> buffer,
    ref uint position
  ) {
    if (length is 0) {
      return true;
    }

    if (length > uint.MaxValue - position) {
      return false;
    }

    uint read_position = start;
    uint remaining = length;

    while (remaining > 0) {
      int wanted = (int)Math.Min (remaining, (uint)buffer.Length);
      int read = RandomAccess.Read (source, buffer[..wanted], read_position);

      if (read is 0) {
        return false;
      }

      RandomAccess.Write (destination, buffer[..read], position);
      read_position += (uint)read;
      position += (uint)read;
      remaining -= (uint)read;
    }

    return true;
  }
}
