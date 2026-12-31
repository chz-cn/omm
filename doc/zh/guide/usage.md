---
title: Omm 使用说明
---

Omm 把 agent 记忆以 Markdown slice 文件的形式存放在一个仓库目录
中。仓库就是磁盘上的普通目录；文件就是契约，因此普通的读取或
grep 就能恢复 Omm 所知道的一切。Omm 在其上提供校验、安全写入
和链接。

预期内的失败通过返回值而不是异常报告。大多数操作返回错误枚举，
成功值为 `None = 1`；解析器和格式化器失败时使用 `default`、`0`、
`false` 或 `null`，具体见 [API 参考](../api/index.md) 中每个成员的
说明。调用方检查返回值，而不是捕获异常。

## 仓库布局

```text
<root>/
  identities/
    <identity>/       # must exist before creating a slice
  lock/
    <uuid>            # persistent lock file for one slice
  tmp/
    <uuid>            # temporary file while a write is in progress
  src/
    <first 2>/        # first two characters of the slice UUID
      <last 34>.md    # slice file
  omm.map             # optional repository map for links
```

`Repository.TryOpen (path)` 校验路径并创建根目录、`lock/` 和
`tmp/` 目录。它不会创建 `identities/`。每个身份是 `identities/`
下的一个子目录名；见下文“身份”一节。

## Slice 文件

slice 文件以 `---` 行之间的 front matter 块开始，后面是 Omm 不解析
的正文：

```markdown
---
identity: alice
created: 2026-12-07T05:43:14Z
append: divider
---
```

front matter 的键有：

- `identity` —— 必填；slice 的所有者。
- `created` —— 必填；`YYYY-MM-DDTHH:MM:SSZ` 格式的 UTC 时间。
- `append` —— 可选；`None`、`divider` 或 `timestamp`。
- `archived` —— 可选；slice 被归档时的 UTC 时间。

`append` 和 `archived` 不能同时出现。带 `archived` 的 slice 是只读
的；带 `append` 的 slice 接受追加内容；其他只有两个必填字段的
slice 是普通 slice。读取时，带合法 `key: value` 键的未知
front matter 行会被忽略（不校验其值），归档时会保留；注释和格式
错误的行返回 `FrontMatterMalformed`。

front matter 的解析是严格的：

- 行以 `\n` 结尾。出现 `\r` 或非法 UTF-8 返回 `FrontMatterMalformed`。
- 文件不以 `---\n` 开头时返回 `FrontMatterMissing`，除非第一个不
  匹配的字节是 `\r` 或非法 UTF-8 首字节，此时返回
  `FrontMatterMalformed`。
- 重复的标准字段返回 `DuplicateField`。
- 非法的身份、时间戳或 append 值返回 `IdentityInvalid`、
  `TimestampInvalid` 或 `AppendInvalid`。
- 空的 `archived:` 值返回 `ArchivedEmpty`；空的 `identity:` 或
  `created:` 值返回 `FrontMatterMissing`。
- `0001-01-01T00:00:00Z` 会被拒绝，因为它与 `default` 冲突。
- 结束的 `---` 必须独占一行；文件末尾的换行可选。
- front matter 内允许空行。

## 身份

身份是 `identities/` 下的一个目录名。合法身份长度为 1 到 64 字节，
只使用小写 ASCII 字母、数字 `0-9`、`-` 和 `.`，不能是 `.`，也不包含 `..`。
目录必须已经存在：创建 slice 时，`identities/` 不存在返回
`IdentitiesMissing`，指定目录不存在返回 `IdentityNotDefined`。
名称精确匹配且区分大小写。

`Append` 还要求传入的身份存在于 `identities/` 下，并且与 slice
front matter 中的身份相等；传入另一个已存在的身份返回
`IdentityMismatch`。使用非法身份创建 slice 返回 `IdentityInvalid`。

## 创建 slice

- `CreateSlice (identity)` 创建普通 slice。写入的 front matter 只有
  `identity` 和 `created`。
- `CreateSliceAppend (identity, append)` 创建带指定追加样式的追加
  模式 slice。未定义的值（包括 `default(SliceAppend)`）返回
  `AppendInvalid`。
- `CreateSliceAppend (identity)` 读取配置的默认追加样式。显式的
  `None` 会创建追加模式 slice，其 front matter 中为
  `append: None`，因此追加会成功且不带后缀。未配置样式时，它创建
  普通 slice。

`CreateSliceResult.Path` 对普通 slice 是 slice 文件路径，对追加模式
slice 是 `null`。文件写入 `src/<first 2>/<last 34>.md`，需要时会
创建桶目录。校验、提交冲突以及所有失败情况见
[Repository](../api/repository.md)。

### 配置文件

配置文件为 `~/.config/omm/config.yml`，或当环境变量 `OMM_CONFIG`
非空时为其指定的路径。用户主目录依次取自 `HOME`、`USERPROFILE`，
最后是用户配置文件夹。

```yaml
append: divider
```

只使用 `append` 键；其他语法合法的键会被忽略，其值不检查。键和值
区分大小写，文件使用严格 UTF-8 和 `\n` 换行。`append` 接受
`None`、`divider` 或 `timestamp`，最多出现一次，且不能为空。允许
空行。文件或目录不存在表示未配置样式，不算错误。2 MiB 及以上的
文件会被拒绝。失败以 [`CreateSliceError`](../api/slice-errors.md)
报告；每个错误情况见
[`ConfigFile`](../api/configuration-and-paths.md)。

## 追加

`Append (id, identity, content)` 把原始字节追加到追加模式的 slice。
它写入 `\n\n`，然后原样写入 `content`，最后写入由 slice 的
`append` 字段选择的后缀：

- `None` —— 无后缀。
- `Divider` —— `\n\n---`。
- `Timestamp` —— `\n\n> <UTC time>\n\n---`。

时间戳使用相同的 `YYYY-MM-DDTHH:MM:SSZ` 格式和 `Timestamp.Now` 中
缓存的时钟。传入的身份必须合法、存在于 `identities/` 下，并与
slice front matter 一致。只有追加模式的 slice 接受追加；已归档的
slice 是只读的，普通 slice 返回 `NotAppendMode`。确切的错误和锁
行为见 [Repository 参考](../api/repository.md) 中的
`Repository.Append`。

## 归档

`Archive (id)` 为活动 slice 重写 front matter。新块保留 `identity`
和 `created`，增加当前 UTC 时间的 `archived`，去掉任何 `append` 行，
并在标准字段之后按原始相对顺序保留未知 front matter 行。正文
字节原样复制。

归档是最终操作；没有取消归档操作。已归档的 slice 是只读的。
`ReadSliceMeta` 通过 `ReadSliceResult.IsArchived` 和 `ArchivedMeta`
报告已归档的 slice。`Archive` 使用与 `Append` 相同的加锁和临时
文件流程；所有失败情况见
[Repository 参考](../api/repository.md) 中的 `Repository.Archive`。

## 读取元数据

`ReadSliceMeta (id)` 只返回元数据，不返回正文。要读取正文，请直接
打开 `src/` 下的 slice 文件。它校验 id，打开文件，解析并校验
front matter，并检查该 slice 的身份是否仍存在于 `identities/`；
结果槽位和错误见 [Slices](../api/slices.md) 中的 `ReadSliceResult`。

超过 2 MiB 的 slice 文件返回 `FileTooLarge`；这类文件请使用
`ReadSliceMetaLarge`。它跳过 2 MiB 限制，但仍拒绝超过
`uint.MaxValue` 字节的文件。两个方法都不加锁。

## 链接与 `omm.map`

`Link.Generate (repository_id, id)` 返回不带末尾换行的
`omm://{repository_id}/s/{uuid}`。仓库 id 长度为 1 到 50 个字符，
使用小写 ASCII 字母、数字 `0-9`、`-`、`.` 和 `:`；非法仓库 id 返回
`RepositoryIdInvalid`，非法 slice id 返回 `InvalidUuid`。

`omm.map` 按每行一个仓库列出仓库：仓库 id、一个空格、然后是非空
的映射信息（可包含空格）：

```text
demo /home/you/notes/demo
```

空行会被忽略，最后一行可以省略换行。映射文件使用严格 UTF-8：开头
的 BOM、`\r`、非法 UTF-8、行尾空格或格式错误的行返回
`MapMalformed`；非法仓库 id 返回 `RepositoryIdInvalid`；重复 id
返回 `DuplicateRepositoryId`。

`Link.ReadMap (root)` 返回包含所有条目的冻结字典。
`Link.GetMapInfo (root, repository_id)` 返回一个条目的映射信息，
不存在时返回 `RepositoryIdNotFound`。根目录缺失或不可用返回
`RepositoryNotFound`；根目录存在但没有 `omm.map` 返回
`MapNotFound`；根目录是文件以及其他 I/O 错误（路径过长、访问被拒、
不支持的路径）返回 `IoFailure`。使用非法仓库 id 查询返回
`RepositoryIdInvalid`。详情见 [Link](../api/links.md)。

## 限制

- 读取、追加、归档和元数据的普通路径遇到超过 2 MiB 的 slice 文件
  返回 `FileTooLarge`；`ReadSliceMetaLarge` 跳过 2 MiB 限制。
- 超过 `uint.MaxValue` 字节（约 4 GiB）的 slice 文件在所有 slice
  路径上（包括 `ReadSliceMetaLarge`）都返回 `FileTooLarge`。
- `omm.map` 使用 64 位偏移流式读取，没有显式大小限制。
- 2 MiB 及以上的配置文件返回 `ConfigTooLarge`。
- 身份最长 64 字节。
- 时间戳是 20 字节的 UTC 值，精度为秒。
- 传给 `Atomic.TryCopyRange` 的缓冲区由调用方提供；`Atomic` 不
  分配临时缓冲区。

## 写入与加锁

slice 写入遵循同一流程：先以新的 UUID 名称写入 `tmp/` 下的临时
文件，刷新它，然后通过 `Atomic.Commit (temp_path, overwrite)` 移动
到目标位置。`CreateSlice` 以 `overwrite: false` 提交且不加锁；
`Append` 和 `Archive` 在 `lock/` 下获取按 slice 的锁，以
`overwrite: true` 提交，并保留磁盘上的锁文件。`Atomic` 从不创建
目录；`Repository.TryOpen` 创建根目录、`lock/` 和 `tmp/` 目录。

锁是以 slice UUID 命名的 `lock/` 下的文件。`Atomic.TryLock` 只尝试
一次，`Atomic.Lock` 以 10、20 和 40 ms 的延迟重试。确切的重试和
错误行为见 [Atomic](../api/atomic.md) 和
[Repository](../api/repository.md)。

## 错误与结果

每个领域有自己的错误枚举：`OpenRepositoryError`、`CreateSliceError`、
`ReadSliceError`、`AppendSliceError`、`ArchiveSliceError`、
`AtomicCreateError`、`AtomicOpenError`、`LockError`、`TempError`、
`CommitError`、`GenerateLinkError` 和 `ReadMapError`。每个公开枚举
（错误、值和解析器状态）都使用 `: sbyte`、显式值，且不使用 `0`；
每个错误枚举都从 `None = 1` 开始。

检查 `error is not ErrorType.None`，失败时忽略值槽：引用槽为
`null!`，值槽为 `default`。例如：

```csharp
var (repository, open_error) = Repository.TryOpen (path);

if (open_error is not OpenRepositoryError.None) {
  return;
}
```

并非每个可能失败的调用都返回错误枚举：`SliceId.TryParse`、
`Timestamp.TryParse` 和 `SliceAppendText.TryParse` 失败时返回
`default`，格式化器返回 `0`，像 `IsUsablePath` 这样的探测返回
`false`。每个成员的约定见 [API 参考](../api/index.md)，枚举和元组
返回的规则见
[错误与相等性](../../practice/csharp/errors-and-equality.md)。

`CreateSliceResult` 和 `ReadSliceResult` 把值和错误打包在一个
结构体中。在 `ReadSliceResult` 中先检查 `Error`，`IsArchived` 为
false 时使用 `Meta`，为 true 时使用 `ArchivedMeta`。对每个已知枚举
成员进行 switch，最后的 `_` 分支对未知值返回 `(ErrorType)(-1)`；
完整成员列表见上文链接的实践页面以及
[slice 错误](../api/slice-errors.md) 和
[追加与归档错误](../api/append-archive-errors.md) 页面。

## 下一步

- [快速上手](start.md) 是简短的端到端教程。
- [PowerShell 模块](powershell.md) 说明如何安装模块并在 PowerShell
  中调用 Omm 类型。
- [API 参考](../api/index.md) 覆盖每个公开类型和成员。
- [目录结构](directory-map.md) 描述仓库布局。
