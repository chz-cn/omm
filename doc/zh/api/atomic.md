# 原子操作（Atomic）

[English](../../en/api/atomic.md) | 中文

命名空间：`Omm.Storage`。

针对单个目标路径执行原子文件操作的 `readonly struct`。它拥有私有
构造函数，通过 `TryCreate` 获取；只保存路径，不打开句柄，不分配
缓冲区，也绝不创建目录。`default(Atomic)` 不可用。

- `static (Atomic Atomic, AtomicCreateError Error) TryCreate (
  string path)` —— 检查 `PathRules.IsUsablePath (path)`。不可用时
  返回 `(default, InvalidPath)`；否则返回错误为 `None` 的新
  `Atomic`。不解析路径、不检查长度，也不访问文件系统。
- `(SafeFileHandle Handler, AtomicOpenError Error) TryOpen ()` —— 以
  `FileMode.Open`、`FileAccess.Read` 和 `FileShare.Read` 打开目标。
  目标或其目录缺失时返回 `(null!, NotFound)`；其他打开失败
  （`PathTooLongException`、其他 `IOException`、
  `UnauthorizedAccessException`、`NotSupportedException` 或
  `SecurityException`）返回 `(null!, IoFailure)`。
- `static (SafeFileHandle Handle, LockError Error) TryLock (
  string lock_path)` —— 以 `FileMode.OpenOrCreate`、
  `FileAccess.ReadWrite` 和 `FileShare.None` 对 `lock_path` 做一次
  打开或创建尝试。句柄关闭后锁文件仍留在磁盘上。路径不可用返回
  `InvalidPath`，父目录缺失返回 `LockDirectoryNotFound`，另一个
  句柄持有该文件返回 `Busy`，其他失败返回 `IoFailure`。
- `static (SafeFileHandle Handle, LockError Error) Lock (
  string lock_path)` —— 调用 `TryLock`；结果为 `Busy` 时依次等待
  10、20 和 40 ms 后重试，最多重试三次（共四次尝试）。返回第一个
  非 `Busy` 的结果，或最后一次的 `Busy`。
- `static (SafeFileHandle Handle, TempError Error) CreateTemp (
  string temp_path)` —— 以 `FileMode.CreateNew`、`FileAccess.Write`
  和 `FileShare.None` 创建新文件。路径不可用返回 `InvalidPath`，
  父目录缺失返回 `TempDirectoryNotFound`，其他失败返回
  `IoFailure`，其中包括文件已存在（`CreateNew` 报告为
  `IOException`）。
- `CommitError Commit (string temp_path, bool overwrite)` —— 用
  `File.Move (temp_path, this._path, overwrite)` 将 `temp_path`
  移动到目标路径。临时路径不可用返回 `InvalidPath`（目标路径不
  重新校验），`overwrite` 为 false 且目标已存在时返回
  `AlreadyExists`，其他文件系统失败返回 `IoFailure`。
- `static uint TryGetLength (SafeFileHandle handle)` —— 以 `uint`
  返回文件长度；长度为负或不小于 `uint.MaxValue` 时返回 `0`。
  句柄必须有效。
- `static bool TryWrite (SafeFileHandle handle, ReadOnlySpan<byte> data,
  ref uint position)` —— 在 `position` 处写入 `data`，并将
  `position` 前进数据长度。`data.Length > uint.MaxValue - position`
  时不写入并返回 false；否则返回 true。不捕获 `RandomAccess` 的
  I/O 异常。
- `static bool TryCopyRange (SafeFileHandle source, uint start,
  uint length, SafeFileHandle destination, Span<byte> buffer,
  ref uint position)` —— 从 `source` 的 `start` 处复制 `length` 字节
  到 `destination` 的 `position` 处，使用 `buffer` 作为暂存，并前进
  `position`。`length` 为零时立即返回 true 且不移动 `position`。
  `length > uint.MaxValue - position` 或源在读到 `length` 字节前
  结束均返回 false；源不足时，已复制的字节会保留写入，`position`
  也包含它们。`length` 为正时 `buffer` 必须非空。不捕获
  `RandomAccess` 的 I/O 异常。

## AtomicCreateError

`Atomic.TryCreate` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 目标路径可用，已创建 `Atomic` 值。
- `InvalidPath = 2` —— `PathRules.IsUsablePath` 返回 false：路径为
  null 或空白，或包含无效的路径字符。

## AtomicOpenError

`Atomic.TryOpen` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 目标文件已打开以供读取。
- `NotFound = 2` —— `FileNotFoundException` 或
  `DirectoryNotFoundException`：目标文件或其目录缺失。
- `IoFailure = 3` —— `PathTooLongException`、其他 `IOException`、
  `UnauthorizedAccessException`、`NotSupportedException` 或
  `SecurityException`。

## LockError

`Atomic.TryLock` 与 `Atomic.Lock` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 已获取锁句柄。
- `Busy = 2` —— 因另一个句柄持有锁文件，以 `FileShare.None` 打开
  失败（Windows HResult `0x20` 或 `0x21`，Unix `0x0B`）。
- `LockDirectoryNotFound = 3` —— `DirectoryNotFoundException`：父
  目录缺失。
- `IoFailure = 4` —— `PathTooLongException`、其他 `IOException`、
  `UnauthorizedAccessException`、`NotSupportedException` 或
  `SecurityException`。
- `InvalidPath = 5` —— `PathRules.IsUsablePath (lock_path)` 为
  false；在打开文件之前检查。

## TempError

`Atomic.CreateTemp` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 临时文件已创建。
- `TempDirectoryNotFound = 2` —— `DirectoryNotFoundException`：父
  目录缺失。
- `IoFailure = 3` —— `PathTooLongException`、`IOException`（包括因
  使用 `CreateNew` 而文件已存在的情况）、
  `UnauthorizedAccessException`、`NotSupportedException` 或
  `SecurityException`。
- `InvalidPath = 4` —— `PathRules.IsUsablePath (temp_path)` 为
  false；在打开文件之前检查。

## CommitError

`Atomic.Commit` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 临时文件已移动到目标路径。
- `AlreadyExists = 2` —— `overwrite` 为 false，且因目标已存在导致
  移动失败（Windows HResult `0x50` 或 `0xB7`，Unix `0x11`）。
- `IoFailure = 3` —— `PathTooLongException`、其他 `IOException`
  （包括源文件缺失或目标目录缺失）、`UnauthorizedAccessException`、
  `NotSupportedException` 或 `SecurityException`。
- `InvalidPath = 4` —— `PathRules.IsUsablePath (temp_path)` 为
  false。目标路径不重新校验。
