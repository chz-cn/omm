# Atomic

English | [中文](../../zh/api/atomic.md)

Namespace: `Omm.Storage`.

`readonly struct` for atomic file operations on one target path. It has a
private constructor and is obtained with `TryCreate`; it stores the path
without opening a handle, allocates no buffers, and never creates
directories. `default(Atomic)` is not usable.

- `static (Atomic Atomic, AtomicCreateError Error) TryCreate (
  string path)` — checks `PathRules.IsUsablePath (path)`. Returns
  `(default, InvalidPath)` when unusable; otherwise returns a new
  `Atomic` with error `None`. Does not resolve the path, check lengths,
  or touch the file system.
- `(SafeFileHandle Handler, AtomicOpenError Error) TryOpen ()` — opens
  the target with `FileMode.Open`, `FileAccess.Read`, and
  `FileShare.Read`. Returns `(null!, NotFound)` when the target or its
  directory is missing and `(null!, IoFailure)` for other open failures
  (`PathTooLongException`, other `IOException`,
  `UnauthorizedAccessException`, `NotSupportedException`, or
  `SecurityException`).
- `static (SafeFileHandle Handle, LockError Error) TryLock (
  string lock_path)` — makes one attempt to open or create `lock_path`
  with `FileMode.OpenOrCreate`, `FileAccess.ReadWrite`, and
  `FileShare.None`. The lock file is left on disk after the handle is
  closed. Returns `InvalidPath` for an unusable path,
  `LockDirectoryNotFound` when the parent directory is missing, `Busy`
  when another handle holds the file, or `IoFailure` for other failures.
- `static (SafeFileHandle Handle, LockError Error) Lock (
  string lock_path)` — calls `TryLock`; when the result is `Busy`, waits
  10, 20, and 40 ms and retries, for at most three retries (four
  attempts). Returns the first non-`Busy` result or the final `Busy`.
- `static (SafeFileHandle Handle, TempError Error) CreateTemp (
  string temp_path)` — creates a new file with `FileMode.CreateNew`,
  `FileAccess.Write`, and `FileShare.None`. Returns `InvalidPath` for an
  unusable path, `TempDirectoryNotFound` when the parent directory is
  missing, or `IoFailure` for other failures, including an existing file
  (which `CreateNew` reports as `IOException`).
- `CommitError Commit (string temp_path, bool overwrite)` — moves
  `temp_path` onto the target path with
  `File.Move (temp_path, this._path, overwrite)`. Returns `InvalidPath`
  for an unusable temporary path (the target path is not revalidated),
  `AlreadyExists` when `overwrite` is false and the target exists, or
  `IoFailure` for other file-system failures.
- `static uint TryGetLength (SafeFileHandle handle)` — returns the file
  length as `uint`, or `0` when the length is negative or at least
  `uint.MaxValue`. The handle must be valid.
- `static bool TryWrite (SafeFileHandle handle, ReadOnlySpan<byte> data,
  ref uint position)` — writes `data` at `position` and advances
  `position` by the data length. Returns false without writing when
  `data.Length > uint.MaxValue - position`; otherwise returns true.
  `RandomAccess` I/O exceptions are not caught.
- `static bool TryCopyRange (SafeFileHandle source, uint start,
  uint length, SafeFileHandle destination, Span<byte> buffer,
  ref uint position)` — copies `length` bytes starting at `start` in
  `source` to `destination` at `position`, using `buffer` as scratch,
  and advances `position`. A zero `length` returns true immediately
  without moving `position`. Returns false when
  `length > uint.MaxValue - position` or when the source ends before
  `length` bytes are read; on a short source, already copied bytes stay
  written and `position` includes them. For a positive length `buffer`
  must be non-empty. `RandomAccess` I/O exceptions are not caught.

## AtomicCreateError

`: sbyte` error enum for `Atomic.TryCreate`.

- `None = 1` — the target path is usable and the `Atomic` value is
  created.
- `InvalidPath = 2` — `PathRules.IsUsablePath` returned false: the path
  is null or whitespace, or contains an invalid path character.

## AtomicOpenError

`: sbyte` error enum for `Atomic.TryOpen`.

- `None = 1` — the target file was opened for reading.
- `NotFound = 2` — `FileNotFoundException` or
  `DirectoryNotFoundException`: the target file or its directory is
  missing.
- `IoFailure = 3` — `PathTooLongException`, other `IOException`,
  `UnauthorizedAccessException`, `NotSupportedException`, or
  `SecurityException`.

## LockError

`: sbyte` error enum for `Atomic.TryLock` and `Atomic.Lock`.

- `None = 1` — the lock handle was acquired.
- `Busy = 2` — opening with `FileShare.None` failed because another
  handle holds the lock file (Windows HResult `0x20` or `0x21`, Unix
  `0x0B`).
- `LockDirectoryNotFound = 3` — `DirectoryNotFoundException`: the
  parent directory is missing.
- `IoFailure = 4` — `PathTooLongException`, other `IOException`,
  `UnauthorizedAccessException`, `NotSupportedException`, or
  `SecurityException`.
- `InvalidPath = 5` — `PathRules.IsUsablePath (lock_path)` is false;
  checked before opening the file.

## TempError

`: sbyte` error enum for `Atomic.CreateTemp`.

- `None = 1` — the temporary file was created.
- `TempDirectoryNotFound = 2` — `DirectoryNotFoundException`: the
  parent directory is missing.
- `IoFailure = 3` — `PathTooLongException`, `IOException` (including an
  existing file because `CreateNew` is used), `UnauthorizedAccessException`,
  `NotSupportedException`, or `SecurityException`.
- `InvalidPath = 4` — `PathRules.IsUsablePath (temp_path)` is false;
  checked before opening the file.

## CommitError

`: sbyte` error enum for `Atomic.Commit`.

- `None = 1` — the temporary file was moved onto the target path.
- `AlreadyExists = 2` — `overwrite` is false and moving failed because
  the target exists (Windows HResult `0x50` or `0xB7`, Unix `0x11`).
- `IoFailure = 3` — `PathTooLongException`, other `IOException`
  (including a missing source file or missing target directory),
  `UnauthorizedAccessException`, `NotSupportedException`, or
  `SecurityException`.
- `InvalidPath = 4` — `PathRules.IsUsablePath (temp_path)` is false. The
  target path is not revalidated.
