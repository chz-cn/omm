# 追加与归档错误（Append and archive errors）

[English](../../en/api/append-archive-errors.md) | 中文

命名空间：`Omm.Slices`。

## AppendSliceError

`Repository.Append` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 内容已追加。
- `RepositoryNotFound = 2` —— 为仓库缺失保留；当前没有任何
  `Repository` 方法返回它。
- `InvalidUuid = 3` —— `id.IsValid` 为 false。
- `SliceNotFound = 4` —— 打开时切片文件（或其目录）不存在。
- `IdentitiesMissing = 5` —— 查找传入身份期间 `identities/` 目录
  缺失。
- `FrontMatterMissing = 6` —— front matter 缺失或不完整，条件与
  `ReadSliceError.FrontMatterMissing` 相同。
- `IdentityInvalid = 7` —— 传入身份不符合身份语法，或 front matter
  身份无效。
- `IdentityNotDefined = 8` —— 传入身份在 `identities/` 下没有匹配
  目录。
- `IdentityMismatch = 9` —— 传入身份在 `identities/` 下存在，但与
  front matter 身份不同（序数比较）。
- `TimestampInvalid = 10` —— front matter 时间戳无效。
- `FrontMatterMalformed = 11` —— front matter 格式错误，条件与
  `ReadSliceError.FrontMatterMalformed` 相同。
- `DuplicateField = 12` —— 标准 front matter 键重复。
- `ArchivedEmpty = 13` —— `archived:` 行的值为空。
- `AppendInvalid = 14` —— `append:` 值无效。
- `ArchivedAppendPresent = 15` —— `append` 与 `archived` 键同时
  存在。
- `SliceArchived = 16` —— 切片样式为 `Archived`；已归档切片拒绝
  追加。
- `NotAppendMode = 17` —— 切片样式为 `Default`；普通切片拒绝追加。
- `LockTimeout = 18` —— 每切片锁在首次尝试加三次重试后仍然忙。
- `IoFailure = 19` —— 文件系统操作失败，包括加锁或打开 I/O 失败、
  无效目标路径、临时文件创建或写入失败、复制或重开失败、提交失败、
  身份查找 I/O 失败，或防御性的后缀格式化失败。
- `FileTooLarge = 20` —— 切片文件超过 2 MiB，或超过
  `uint.MaxValue` 字节。
- `LockDirectoryNotFound = 21` —— `lock/` 目录缺失。
- `TempDirectoryNotFound = 22` —— 创建临时文件时 `tmp/` 目录缺失。

## ArchiveSliceError

`Repository.Archive` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 切片已归档。
- `RepositoryNotFound = 2` —— 为仓库缺失保留；当前没有任何
  `Repository` 方法返回它。
- `InvalidUuid = 3` —— `id.IsValid` 为 false。
- `SliceNotFound = 4` —— 打开时切片文件（或其目录）不存在。
- `IdentitiesMissing = 5` —— front matter 身份查找期间
  `identities/` 目录缺失。
- `FrontMatterMissing = 6` —— front matter 缺失或不完整，条件与
  `ReadSliceError.FrontMatterMissing` 相同。
- `IdentityInvalid = 7` —— front matter 身份无效。
- `IdentityNotDefined = 8` —— front matter 身份在 `identities/` 下
  没有匹配目录。
- `TimestampInvalid = 9` —— front matter 时间戳无效。
- `FrontMatterMalformed = 10` —— front matter 格式错误，条件与
  `ReadSliceError.FrontMatterMalformed` 相同。
- `DuplicateField = 11` —— 标准 front matter 键重复。
- `ArchivedEmpty = 12` —— `archived:` 行的值为空。
- `AppendInvalid = 13` —— `append:` 值无效。
- `ArchivedAppendPresent = 14` —— `append` 与 `archived` 键同时
  存在。
- `SliceAlreadyArchived = 15` —— 切片样式已经是 `Archived`。
- `LockTimeout = 16` —— 每切片锁在首次尝试加三次重试后仍然忙。
- `IoFailure = 17` —— 文件系统操作失败，包括加锁或打开 I/O 失败、
  无效目标路径、临时文件创建或写入失败、区间复制失败、提交失败、
  身份查找 I/O 失败，或格式化失败。
- `FileTooLarge = 18` —— 切片文件超过 2 MiB，或超过
  `uint.MaxValue` 字节。
- `LockDirectoryNotFound = 19` —— `lock/` 目录缺失。
- `TempDirectoryNotFound = 20` —— 创建临时文件时 `tmp/` 目录缺失。
