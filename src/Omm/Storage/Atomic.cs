// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;
using System.Security;
using System.Threading;

using Microsoft.Win32.SafeHandles;

using Omm.Slices;

namespace Omm.Storage;

public readonly struct Atomic {
  private const int MaxLockRetries = 3;
  private const int BaseLockDelayMilliseconds = 10;
  private const int CopyBufferSize = 4096;

  private readonly string _path;

  public Atomic (string path) {
    this._path = path;
  }

  public (SafeFileHandle Handler, AtomicOpenError Error) TryOpen () {
    try {
      var handle = File.OpenHandle (
        this._path, FileMode.Open, FileAccess.Read, FileShare.Read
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
    catch (ArgumentException) {
      return (null!, AtomicOpenError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null!, AtomicOpenError.IoFailure);
    }
    catch (SecurityException) {
      return (null!, AtomicOpenError.IoFailure);
    }
  }

  public static (SafeFileHandle Handle, LockError Error) TryLock (
    string lock_path) {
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
    catch (ArgumentException) {
      return (null!, LockError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null!, LockError.IoFailure);
    }
    catch (SecurityException) {
      return (null!, LockError.IoFailure);
    }
  }

  public static (SafeFileHandle Handle, LockError Error) Lock (
    string lock_path) {
    int attempt = 0;

    while (true) {
      var (handle, error) = TryLock (lock_path);

      if (error is not LockError.Busy || attempt >= MaxLockRetries) {
        return (handle, error);
      }

      TimeSpan delay = TimeSpan.FromMilliseconds (
        BaseLockDelayMilliseconds << attempt
      );

      Thread.Sleep (delay);
      attempt++;
    }
  }

  public static (SafeFileHandle Handle, TempError Error) CreateTemp (
    string temp_path) {
    try {
      var handle = File.OpenHandle (
        temp_path, FileMode.CreateNew, FileAccess.Write, FileShare.None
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
    catch (ArgumentException) {
      return (null!, TempError.IoFailure);
    }
    catch (NotSupportedException) {
      return (null!, TempError.IoFailure);
    }
    catch (SecurityException) {
      return (null!, TempError.IoFailure);
    }
  }

  public CommitError Commit (string temp_path, bool overwrite) {
    try {
      File.Move (temp_path, this._path, overwrite);
      return CommitError.None;
    }
    catch (IOException exception) when (
      !overwrite && IsAlreadyExists (exception)
    ) {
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
    catch (ArgumentException) {
      return CommitError.IoFailure;
    }
    catch (NotSupportedException) {
      return CommitError.IoFailure;
    }
    catch (SecurityException) {
      return CommitError.IoFailure;
    }
  }

  public static void DeleteTemp (string temp_path)
    => File.Delete (temp_path);

  public static uint TryGetLength (SafeFileHandle handle) {
    try {
      long length = RandomAccess.GetLength (handle);

      return length is > 0 and <= uint.MaxValue ? (uint)length : 0;
    }
    catch (IOException) {
      return 0;
    }
    catch (UnauthorizedAccessException) {
      return 0;
    }
    catch (ArgumentException) {
      return 0;
    }
    catch (NotSupportedException) {
      return 0;
    }
    catch (SecurityException) {
      return 0;
    }
  }

  public static bool TryWrite (
    SafeFileHandle handle, ReadOnlySpan<byte> data, ref uint position) {
    if (data.Length > uint.MaxValue - position) {
      return false;
    }

    try {
      RandomAccess.Write (handle, data, position);
      position += (uint)data.Length;
      return true;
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
  }

  public static bool TryCopyRange (
    SafeFileHandle source,
    uint start,
    uint length,
    SafeFileHandle destination,
    ref uint position
  ) {
    if (length is 0) {
      return true;
    }

    if (length > uint.MaxValue - position) {
      return false;
    }

    Span<byte> buffer = stackalloc byte[CopyBufferSize];
    uint read_position = start;
    uint remaining = length;

    try {
      while (remaining > 0) {
        int wanted = (int)Math.Min (remaining, (uint)buffer.Length);
        int read = RandomAccess.Read (
          source, buffer[..wanted], read_position
        );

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
  }

  public static bool TryFlush (SafeFileHandle handle) {
    try {
      RandomAccess.FlushToDisk (handle);
      return true;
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
  }

  private static bool IsLockContention (IOException exception) {
    int code = exception.HResult & 0xFFFF;

    return OperatingSystem.IsWindows ()
      ? code is 0x20 or 0x21
      : code is 0x0B;
  }

  private static bool IsAlreadyExists (IOException exception) {
    int code = exception.HResult & 0xFFFF;

    return OperatingSystem.IsWindows ()
      ? code is 0x50 or 0xB7
      : code is 0x11;
  }
}
