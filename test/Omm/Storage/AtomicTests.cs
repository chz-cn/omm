// Copyright (c) 2026 chz-cn
// SPDX-License-Identifier: Apache-2.0

using System;
using System.IO;

using Omm.Slices;
using Omm.Storage;

using Xunit;

namespace Test.Storage;

public sealed class AtomicTests {
  [Fact]
  public void TryOpen_ReadsExistingFileAndReportsMissingPaths () {
    using var context = new SliceTestContext ();
    string file_path = Path.Combine (context.Path, "data.bin");
    File.WriteAllBytes (file_path, [0x41, 0x42]);

    var (atomic, create_error) = Atomic.TryCreate (file_path);

    Assert.Equal (AtomicCreateError.None, create_error);

    var (handle, error) = atomic.TryOpen ();

    Assert.Equal (AtomicOpenError.None, error);
    Assert.NotNull (handle);

    using (var opened = handle) {
      Span<byte> buffer = stackalloc byte[2];

      Assert.Equal (2, RandomAccess.Read (opened, buffer, 0));
      Assert.Equal ([0x41, 0x42], buffer.ToArray ());
    }

    var (missing_atomic, missing_create_error) = Atomic.TryCreate (
      Path.Combine (context.Path, "missing.bin")
    );

    Assert.Equal (AtomicCreateError.None, missing_create_error);

    var (missing_handle, missing_error) = missing_atomic.TryOpen ();

    Assert.Equal (AtomicOpenError.NotFound, missing_error);
    Assert.Null (missing_handle);

    var (dir_atomic, dir_create_error) = Atomic.TryCreate (
      Path.Combine (context.Path, "missing-dir", "file.bin")
    );

    Assert.Equal (AtomicCreateError.None, dir_create_error);

    var (dir_handle, dir_error) = dir_atomic.TryOpen ();

    Assert.Equal (AtomicOpenError.NotFound, dir_error);
    Assert.Null (dir_handle);

    var (invalid_atomic, invalid_error) = Atomic.TryCreate ("");

    Assert.Equal (AtomicCreateError.InvalidPath, invalid_error);
    Assert.Equal (default, invalid_atomic);
  }

  [Fact]
  public void TryLock_CreatesPersistentFileAndReportsBusyWhileHeld () {
    using var context = new SliceTestContext ();
    string lock_directory = Path.Combine (context.Path, "lock");
    _ = Directory.CreateDirectory (lock_directory);
    string lock_path = Path.Combine (lock_directory, "owner.lock");

    var (first, first_error) = Atomic.TryLock (lock_path);

    Assert.Equal (LockError.None, first_error);
    Assert.NotNull (first);

    using (var held = first) {
      Assert.True (File.Exists (lock_path));

      var (second, second_error) = Atomic.TryLock (lock_path);

      Assert.Equal (LockError.Busy, second_error);
      Assert.Null (second);
    }

    Assert.True (File.Exists (lock_path));

    var (third, third_error) = Atomic.TryLock (lock_path);

    Assert.Equal (LockError.None, third_error);
    Assert.NotNull (third);
    third.Dispose ();

    var (missing_handle, missing_error) = Atomic.TryLock (
      Path.Combine (context.Path, "missing-dir", "owner.lock")
    );

    Assert.Equal (LockError.LockDirectoryNotFound, missing_error);
    Assert.Null (missing_handle);

    var (invalid_handle, invalid_error) = Atomic.TryLock ("");

    Assert.Equal (LockError.InvalidPath, invalid_error);
    Assert.Null (invalid_handle);
  }

  [Fact]
  public void Lock_RetriesWhileBusyAndGivesUpWithBusy () {
    using var context = new SliceTestContext ();
    string lock_directory = Path.Combine (context.Path, "lock");
    _ = Directory.CreateDirectory (lock_directory);
    string lock_path = Path.Combine (lock_directory, "owner.lock");
    var (held, held_error) = Atomic.TryLock (lock_path);

    Assert.Equal (LockError.None, held_error);

    using (var guard = held) {
      var (handle, error) = Atomic.Lock (lock_path);

      Assert.Equal (LockError.Busy, error);
      Assert.Null (handle);
    }

    var (acquired, acquired_error) = Atomic.Lock (lock_path);

    Assert.Equal (LockError.None, acquired_error);
    Assert.NotNull (acquired);
    acquired.Dispose ();

    var (missing_handle, missing_error) = Atomic.Lock (
      Path.Combine (context.Path, "missing-dir", "owner.lock")
    );

    Assert.Equal (LockError.LockDirectoryNotFound, missing_error);
    Assert.Null (missing_handle);
  }

  [Fact]
  public void CreateTemp_CreatesNewFileAndRejectsExistingOrMissingPath () {
    using var context = new SliceTestContext ();
    string temp_directory = Path.Combine (context.Path, "tmp");
    _ = Directory.CreateDirectory (temp_directory);
    string temp_path = Path.Combine (temp_directory, "temp-id");

    var (handle, error) = Atomic.CreateTemp (temp_path);

    Assert.Equal (TempError.None, error);
    Assert.NotNull (handle);

    using (var created = handle) {
      RandomAccess.Write (created, [0x41], 0);
    }

    Assert.Equal ([0x41], File.ReadAllBytes (temp_path));

    var (duplicate, duplicate_error) = Atomic.CreateTemp (temp_path);

    Assert.Equal (TempError.IoFailure, duplicate_error);
    Assert.Null (duplicate);

    var (missing, missing_error) = Atomic.CreateTemp (
      Path.Combine (context.Path, "missing-dir", "temp-id")
    );

    Assert.Equal (TempError.TempDirectoryNotFound, missing_error);
    Assert.Null (missing);

    var (invalid, invalid_error) = Atomic.CreateTemp ("");

    Assert.Equal (TempError.InvalidPath, invalid_error);
    Assert.Null (invalid);
  }

  [Fact]
  public void Commit_MovesTempAndMapsOverwriteConflicts () {
    using var context = new SliceTestContext ();
    string directory = Path.Combine (context.Path, "commit");
    _ = Directory.CreateDirectory (directory);
    string temp_path = Path.Combine (directory, "temp-id");
    string target_path = Path.Combine (directory, "target.md");

    File.WriteAllBytes (temp_path, [0x01]);

    var (atomic, create_error) = Atomic.TryCreate (target_path);

    Assert.Equal (AtomicCreateError.None, create_error);
    Assert.Equal (
      CommitError.None,
      atomic.Commit (temp_path, overwrite: false)
    );
    Assert.False (File.Exists (temp_path));
    Assert.Equal ([0x01], File.ReadAllBytes (target_path));

    File.WriteAllBytes (temp_path, [0x02]);

    Assert.Equal (
      CommitError.AlreadyExists,
      atomic.Commit (temp_path, overwrite: false)
    );
    Assert.True (File.Exists (temp_path));
    Assert.Equal ([0x01], File.ReadAllBytes (target_path));

    Assert.Equal (
      CommitError.None,
      atomic.Commit (temp_path, overwrite: true)
    );
    Assert.False (File.Exists (temp_path));
    Assert.Equal ([0x02], File.ReadAllBytes (target_path));

    Assert.Equal (
      CommitError.InvalidPath,
      atomic.Commit ("", overwrite: true)
    );
    Assert.Equal (
      CommitError.IoFailure,
      atomic.Commit (
        Path.Combine (directory, "missing-temp"),
        overwrite: true
      )
    );

    File.WriteAllBytes (temp_path, [0x03]);

    var (missing_directory, missing_create_error) = Atomic.TryCreate (
      Path.Combine (directory, "missing", "target.md")
    );

    Assert.Equal (AtomicCreateError.None, missing_create_error);
    Assert.Equal (
      CommitError.IoFailure,
      missing_directory.Commit (temp_path, overwrite: true)
    );
    Assert.True (File.Exists (temp_path));
  }

  [Fact]
  public void WritePrimitives_UpdateLengthAndRejectOverflowingPositions () {
    using var context = new SliceTestContext ();
    string path = Path.Combine (context.Path, "data.bin");
    using var handle = File.OpenHandle (
      path,
      FileMode.CreateNew,
      FileAccess.ReadWrite,
      FileShare.None
    );
    uint position = 0;

    Assert.True (Atomic.TryWrite (handle, "abc"u8, ref position));
    Assert.Equal (3u, position);
    Assert.Equal (3u, Atomic.TryGetLength (handle));

    position = uint.MaxValue;

    Assert.False (Atomic.TryWrite (handle, [0x41], ref position));
    Assert.Equal (uint.MaxValue, position);
  }

  [Fact]
  public void TryGetLength_ReturnsZeroForEmptyFile () {
    using var context = new SliceTestContext ();
    string path = Path.Combine (context.Path, "empty.bin");
    using var handle = File.OpenHandle (
      path,
      FileMode.CreateNew,
      FileAccess.ReadWrite,
      FileShare.None
    );

    Assert.Equal (0u, Atomic.TryGetLength (handle));
  }

  [Fact]
  public void TryCopyRange_CopiesRangesAndFailsPastEnd () {
    using var context = new SliceTestContext ();
    string source_path = Path.Combine (context.Path, "source.bin");
    string dest_path = Path.Combine (context.Path, "dest.bin");

    File.WriteAllBytes (source_path, "abcdef"u8.ToArray ());

    using var source = File.OpenHandle (
      source_path,
      FileMode.Open,
      FileAccess.Read,
      FileShare.Read
    );
    using var dest = File.OpenHandle (
      dest_path,
      FileMode.CreateNew,
      FileAccess.ReadWrite,
      FileShare.None
    );
    Span<byte> buffer = stackalloc byte[2];
    uint position = 1;

    Assert.True (
      Atomic.TryCopyRange (source, 2, 3, dest, buffer, ref position)
    );
    Assert.Equal (4u, position);
    Assert.True (
      Atomic.TryCopyRange (source, 0, 0, dest, buffer, ref position)
    );
    Assert.Equal (4u, position);
    Assert.False (
      Atomic.TryCopyRange (source, 4, 3, dest, buffer, ref position)
    );
    Assert.Equal (6u, position);

    position = uint.MaxValue;

    Assert.False (
      Atomic.TryCopyRange (source, 0, 1, dest, buffer, ref position)
    );
    Assert.Equal (uint.MaxValue, position);

    Span<byte> actual = stackalloc byte[6];

    Assert.Equal (6, RandomAccess.Read (dest, actual, 0));
    byte[] expected = [
      0x00,
      (byte)'c',
      (byte)'d',
      (byte)'e',
      (byte)'e',
      (byte)'f',
    ];

    Assert.Equal (expected, actual.ToArray ());
  }
}
