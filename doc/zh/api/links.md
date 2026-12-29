# 链接（Link）

[English](../../en/api/links.md) | 中文

命名空间：`Omm.Storage`。

用于构建切片链接，并从仓库根目录读取 `omm.map` 文件的
`static class`。

- `static (string Link, GenerateLinkError Error) Generate (
  string? repository_id, SliceId id)` —— 先校验 `repository_id`，
  再校验 `id`，返回 `omm://{repository_id}/s/{uuid}`，其中 UUID 为
  小写、带连字符形式，且不含换行。仓库 id 必须为 1 到 50 个字符，
  每个字符为小写 ASCII 字母、`-`、`.` 或 `:`。仓库 id 为 null 或
  无效时返回 `(null!, RepositoryIdInvalid)`，切片 id 无效时返回
  `(null!, InvalidUuid)`。
- `static (FrozenDictionary<string, string> Entries, ReadMapError Error)
  ReadMap (string root)` —— 以 `FileShare.ReadWrite` 读取
  `<root>/omm.map`，返回使用序数比较的 `FrozenDictionary`。映射文件
  以 4 KiB 分块流式读取，使用 64 位文件偏移，不设大小上限。行以
  `\n` 结尾；空行被跳过，最后一行可以省略换行符。非空行为
  `repository_id`、一个空格、然后是非空的映射信息；映射信息可以
  包含空格，并在第一个空格之后原样保留。内容必须是严格的 UTF-8；
  首字符为 BOM、出现 `\r`、无效 UTF-8、行尾有空格，或行中没有有效
  分隔符时返回 `MapMalformed`。仓库 id 不是 1 到 50 个由小写字母、
  `-`、`.` 和 `:` 组成的字符时返回 `RepositoryIdInvalid`；id 重复
  时返回 `DuplicateRepositoryId`。根路径不可用或根目录缺失返回
  `RepositoryNotFound`；根目录存在但没有 `omm.map` 返回
  `MapNotFound`；根路径以文件形式存在以及其他 I/O 失败
  （`PathTooLongException`、`IOException`、
  `UnauthorizedAccessException`、`NotSupportedException`、
  `SecurityException`）返回 `IoFailure`。
- `static (string MapInfo, ReadMapError Error) GetMapInfo (
  string root, string? repository_id)` —— 先校验 `repository_id`
  （`RepositoryIdInvalid`），读取映射，透传映射错误，并返回匹配的
  映射信息；id 不存在时返回 `(null!, RepositoryIdNotFound)`。

失败时值槽位为 `null!`。

## GenerateLinkError

`Link.Generate` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 链接已生成。
- `RepositoryIdInvalid = 2` —— `repository_id` 为 null，或不是 1 到
  50 个来自 `a-z`、`-`、`.` 和 `:` 的字符。
- `InvalidUuid = 3` —— `id.IsValid` 为 false（版本位或变体位不正确）。

## ReadMapError

`Link.ReadMap` 与 `Link.GetMapInfo` 使用的 `: sbyte` 错误枚举。

- `None = 1` —— 映射已读取，或找到了请求的条目。
- `RepositoryNotFound = 2` —— `root` 为 null、空白或包含无效的
  路径字符，或根目录不存在。
- `MapNotFound = 3` —— 根目录存在，但 `omm.map` 不存在。
- `MapMalformed = 4` —— 映射包含无效 UTF-8、前导 BOM、`\r`、行尾
  空格，或存在缺少“一个空格分隔的仓库 id 和非空映射信息”的非空行。
- `RepositoryIdInvalid = 5` —— 映射某行的仓库 id，或 `GetMapInfo`
  的 `repository_id` 参数，不符合仓库 id 语法。
- `DuplicateRepositoryId = 6` —— 映射中同一仓库 id 出现多次（序数
  比较）。
- `RepositoryIdNotFound = 7` —— 请求的 id 不在有效映射中；仅由
  `Link.GetMapInfo` 返回。
- `IoFailure = 8` —— 上述情况之外的 I/O 失败，包括根路径以文件
  形式存在、路径过长、拒绝访问、不支持的路径或其他文件系统错误。
