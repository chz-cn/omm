# 仓库（Repository）

[English](../../en/api/repository.md) | 中文

命名空间：`Omm.Storage`。

表示已打开仓库目录的 `readonly struct`。它的构造函数为私有；请通过
`TryOpen` 获取实例。`default(Repository)` 不可用。各方法会校验输入、
协调文件操作，并返回错误枚举。

- `string Root { get; }` —— 仓库根目录解析后的绝对路径。
- `static (Repository Repository, OpenRepositoryError Error) TryOpen (
  string path)` —— 用 `PathRules.TryGetFullPath` 解析 `path`；解析
  返回 `null` 时返回 `(default, InvalidPath)`。用
  `Directory.CreateDirectory` 创建根目录、`lock/` 和 `tmp/` 目录；
  已存在的目录会被接受。创建目录时出现 `PathTooLongException` 或
  `NotSupportedException` 返回 `InvalidPath`；出现 `IOException`、
  `UnauthorizedAccessException` 或 `SecurityException` 返回
  `IoFailure`（例如根路径指向一个已存在的文件）。失败前已创建的
  目录会留在磁盘上。成功时返回的仓库其 `Root` 为解析后的路径。
- `CreateSliceResult CreateSlice (string identity)` —— 创建普通切片。
  用 `SliceFrontMatterFields.IsValidIdentity` 校验 `identity`（失败为
  `IdentityInvalid`），并在 `identities/` 下查找它
  （`IdentitiesMissing`、`IdentityNotDefined`、`IoFailure`）。生成新
  的 `SliceId`，把 `identity` 和 `created`（无 `append`）写成 front
  matter，并以 `overwrite: false` 提交。不读取配置，也不加锁。还
  可能返回 `TempDirectoryNotFound`、`SliceAlreadyExists`（提交冲突）
  或 `IoFailure`（切片目录创建、目标路径、临时文件创建/写入、
  格式化或提交失败）。成功时 `Meta` 为新的元数据，`Path` 为切片
  文件的绝对路径。
- `CreateSliceResult CreateSliceAppend (string identity)` —— 用
  `ConfigFile.TryLoadDefaultAppend` 加载配置的默认样式。配置失败
  返回 `ConfigMalformed`、`ConfigTooLarge`、`ConfigPathInvalid` 或
  `IoFailure`。返回已定义样式时，用该样式创建追加模式切片；未配置
  样式（文件缺失或没有 `append` 键）时，行为与
  `CreateSlice (identity)` 相同，创建普通切片。
- `CreateSliceResult CreateSliceAppend (string identity,
  SliceAppend append)` —— 创建追加模式切片，并把 `append` 写入
  front matter。未定义的值（包括 `default(SliceAppend)` 和未知的
  强制转换值）返回 `AppendInvalid`。不读取配置。身份查找、临时
  文件、提交与 I/O 处理和 `CreateSlice` 相同。成功时
  `Meta.Append` 为 `append`，`Path` 为 `null`。
- `ReadSliceResult ReadSliceMeta (SliceId id)` —— 读取元数据，不加
  锁。对 `!id.IsValid` 以 `InvalidUuid` 拒绝；用 `Atomic.TryOpen`
  打开切片文件（缺失为 `SliceNotFound`，其他打开错误为
  `IoFailure`）；以 2 MiB 上限读取并校验 front matter
  （`FrontMatterMissing`、`FrontMatterMalformed`、`DuplicateField`、
  `IdentityInvalid`、`TimestampInvalid`、`AppendInvalid`、
  `ArchivedEmpty`、`ArchivedAppendPresent` 或 `FileTooLarge`）；检查
  front matter 中的身份在 `identities/` 下存在
  （`IdentitiesMissing`、`IdentityNotDefined`、`IoFailure`）；并判定
  切片样式。`IoFailure` 涵盖无效切片路径、打开失败和身份查找的
  I/O 失败。成功时 `Error` 为 `None`；已归档切片 `IsArchived` 为
  true 且带 `ArchivedMeta`，普通或追加模式切片 `IsArchived` 为
  false 且带 `Meta`。
- `ReadSliceResult ReadSliceMetaLarge (SliceId id)` —— 与
  `ReadSliceMeta` 相同，但不设 2 MiB 上限。大于 `uint.MaxValue`
  字节的文件仍返回 `FileTooLarge`。
- `AppendSliceError Append (SliceId id, string identity,
  ReadOnlySpan<byte> content)` —— 向追加模式切片追加 `content`，只
  返回错误枚举。拒绝 `!id.IsValid`（`InvalidUuid`）和语法无效的
  `identity`（`IdentityInvalid`）。获取每切片锁（`LockTimeout`、
  `LockDirectoryNotFound`、`IoFailure`）；打开切片（`SliceNotFound`、
  `IoFailure`）；以 2 MiB 上限读取并校验 front matter（front matter
  错误映射到本枚举，包括超过 2 MiB 或超过 `uint.MaxValue` 字节时的
  `FileTooLarge`）；在 `identities/` 下查找传入的 `identity`
  （`IdentitiesMissing`、`IdentityNotDefined`、`IoFailure`）；要求
  它等于 front matter 身份（`IdentityMismatch`）；并要求样式为
  `Append`（已归档为 `SliceArchived`，普通为 `NotAppendMode`）。切片
  自身的 front matter 身份不单独查找。向 `tmp/` 下的临时文件写入
  `\n\n`、原样的 `content` 以及该 front matter 追加样式对应的后缀
  （`TempDirectoryNotFound`、`IoFailure`），刷新它，并以
  `overwrite: true` 提交。其他复制、重开、写入或提交失败返回
  `IoFailure`；最后一次刷新抛出的异常不会被捕获。
- `ArchiveSliceError Archive (SliceId id)` —— 归档活动切片，只返回
  错误枚举。拒绝 `!id.IsValid`（`InvalidUuid`）；获取每切片锁
  （`LockTimeout`、`LockDirectoryNotFound`、`IoFailure`）；打开切片
  （`SliceNotFound`、`IoFailure`）；以 2 MiB 上限读取并校验 front
  matter；检查 front matter 身份在 `identities/` 下存在；对已归档
  切片返回 `SliceAlreadyArchived`。用 `id`、`identity`、`created`
  和当前 UTC 时间作为 `archived` 构造 `ArchivedSliceMeta`；将这份
  front matter、保留的非标准 front matter 范围，然后 `---` 与从
  `BodyStart` 开始的字节写入临时文件；刷新它并以 `overwrite: true`
  提交。临时目录错误返回 `TempDirectoryNotFound`；其他格式化、写入、
  复制或提交失败返回 `IoFailure`；最后一次刷新抛出的异常不会被捕获。
- `override string ToString ()` —— 返回 `Root`。

`CreateSlice`、`Append` 和 `Archive` 失败时不会改动目标切片文件。
部分提交失败会删除临时文件；流程更早处的失败可能在 `tmp/` 下遗留
临时文件。锁文件会留在磁盘上。每个写流程中最后一次刷新都没有
异常包装；`RandomAccess.FlushToDisk` 抛出的异常可能向外传播。
