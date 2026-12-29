# 切片错误（Slice errors）

[English](../../en/api/slice-errors.md) | 中文

命名空间：`Omm.Slices`。

## OpenRepositoryError

`Repository.TryOpen` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 仓库已打开且其目录存在。
- `InvalidPath = 2` —— `PathRules.TryGetFullPath` 返回 `null`，或
  创建根目录、`lock/`、`tmp/` 目录时出现 `PathTooLongException` 或
  `NotSupportedException`。
- `IoFailure = 3` —— 创建上述某个目录时出现 `IOException`、
  `UnauthorizedAccessException` 或 `SecurityException`。

## CreateSliceError

`CreateSlice`、`CreateSliceAppend` 和
`ConfigFile.TryLoadDefaultAppend` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 切片已创建。
- `RepositoryNotFound = 2` —— 为仓库缺失保留；当前没有任何
  `Repository` 方法返回它。
- `IdentitiesMissing = 3` —— 身份查找期间 `identities/` 目录缺失。
- `IdentityInvalid = 4` —— 传入的身份未通过
  `SliceFrontMatterFields.IsValidIdentity`。
- `IdentityNotDefined = 5` —— `identities/` 下不存在名称恰好为
  `identity` 的目录。
- `AppendInvalid = 6` —— `CreateSliceAppend (identity, append)` 中
  显式的 `append` 参数未定义（`0` 或未知值）。
- `SliceAlreadyExists = 7` —— 以 `overwrite: false` 提交时目标切片
  路径已存在。
- `ConfigMalformed = 8` —— 配置文件格式错误：键/值行语法错误、重复
  的 `append` 键、无效或过长的 `append` 值、出现 `\r`、无效 UTF-8，
  或文件末尾有不完整的 UTF-8 序列。
- `IoFailure = 9` —— 文件系统操作失败，包括身份查找 I/O 错误、
  切片目录创建、临时文件创建/写入，或提交失败。
- `ConfigPathInvalid = 10` —— 配置路径不可用：
  `PathRules.TryGetFullPath` 返回 `null`，或打开时出现
  `PathTooLongException` 或 `NotSupportedException`。
- `ConfigTooLarge = 11` —— 配置文件不小于 2 MiB
  （`2 * 1024 * 1024` 字节）。
- `TempDirectoryNotFound = 12` —— 因 `tmp/` 缺失，创建临时文件以
  `TempError.TempDirectoryNotFound` 失败。

## ReadSliceError

`Repository.ReadSliceMeta`、`Repository.ReadSliceMetaLarge`、
`SliceFrontMatterLayout.Error` 和 `SliceFrontMatterFields.Validate`
使用的 `: sbyte` 错误枚举。

- `None = 1` —— 切片元数据已读取，或字段有效。
- `RepositoryNotFound = 2` —— 为仓库缺失保留；当前没有任何
  `Repository` 方法返回它。
- `InvalidUuid = 3` —— `id.IsValid` 为 false。
- `SliceNotFound = 4` —— 打开时切片文件（或其目录）不存在。
- `IdentitiesMissing = 5` —— 身份查找期间 `identities/` 目录缺失。
- `FrontMatterMissing = 6` —— 文件为空、不以 `---\n` 开头（第一个
  不匹配字节为 `\r` 或无效 UTF-8 前导字节时除外）、在结束围栏前
  结束、缺少 `identity` 或 `created`，或 `identity:` 与 `created:`
  的值为空。`Validate` 遇到空身份时也返回它。
- `IdentityInvalid = 7` —— 身份值不符合身份语法，或溢出值缓冲区。
- `IdentityNotDefined = 8` —— front matter 中的身份在
  `identities/` 下没有匹配目录。
- `TimestampInvalid = 9` —— `created` 或 `archived` 值不是有效的
  UTC 时间戳，包括长度或数字错误、不可能的日历日期、年份 `0000`、
  `0001-01-01T00:00:00Z` 时刻，或溢出值缓冲区的值。
- `FrontMatterMalformed = 10` —— front matter 包含 `\r`、无效
  UTF-8 或文件末尾不完整的 UTF-8 序列、格式错误的键或没有映射
  冒号的行、以 `\r` 或无效 UTF-8 前导字节开头的起始围栏不匹配，
  或在结束 `---` 之后、其换行之前有多余字符（位于文件末尾的结束
  `---` 是有效的）。
- `DuplicateField = 11` —— 标准键（`identity`、`created`、
  `append`、`archived`）出现多次。
- `ArchivedEmpty = 12` —— `archived:` 行的值为空。
- `AppendInvalid = 13` —— `append:` 值不是恰好 `None`、`divider`
  或 `timestamp`，或溢出值缓冲区。
- `ArchivedAppendPresent = 14` —— `append` 与 `archived` 键同时
  存在。
- `IoFailure = 15` —— 上述情况之外的文件系统操作失败：打开切片、
  创建其原子目标，或查找身份。
- `FileTooLarge = 16` —— 普通读取时切片文件超过 2 MiB，或任何读取
  时超过 `uint.MaxValue` 字节。
