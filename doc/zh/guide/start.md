---
title: 快速上手
---

本教程从一个空目录开始，完整走完一个仓库的操作：直到归档一个
slice 并生成一个链接。Omm 把每个 slice 存为一个 Markdown 文件，
对预期内的失败返回错误枚举而不是抛出异常。

## 准备仓库

Omm 可以打开任意目录。开始前先创建仓库目录和一个身份目录：

```sh
mkdir -p /home/you/omm-demo/identities/alice
```

身份（identity）是 `identities/` 下的一个目录名。它只能使用小写
ASCII 字母、数字 `0-9`、`-` 和 `.`，长度不超过 64 字节，不能是 `.`，
也不能包含 `..`。Omm 在打开仓库时会创建 `lock/` 和 `tmp/` 目录。

## 可选配置

`CreateSliceAppend (identity)` 会读取 `~/.config/omm/config.yml`，
或者当环境变量 `OMM_CONFIG` 非空时读取它指定的文件：

```yaml
append: divider
```

取值为 `None`、`divider` 或 `timestamp`。如果文件不存在或没有
`append` 键，该重载会创建普通 slice。其他重载不读取配置文件。

## 打开仓库

```csharp
using Omm.Slices;
using Omm.Storage;

var (repository, open_error) = Repository.TryOpen ("/home/you/omm-demo");

if (open_error is not OpenRepositoryError.None) {
  Console.WriteLine (open_error);
  return;
}
```

`TryOpen` 校验路径，并创建根目录、`lock/` 和 `tmp/` 目录。它不会
创建 `identities/`。

## 创建 slice

使用显式追加样式的 `CreateSliceAppend`，或者用 `CreateSlice`
创建不接受追加的普通 slice：

```csharp
var created = repository.CreateSliceAppend ("alice", SliceAppend.Divider);

if (created.Error is not CreateSliceError.None) {
  Console.WriteLine (created.Error);
  return;
}

SliceId id = created.Meta.Id;
```

当 `identities/` 不存在时调用会以 `IdentitiesMissing` 失败，当
`identities/alice` 不存在时以 `IdentityNotDefined` 失败。使用
`CreateSliceAppend ("alice")` 可从配置文件读取样式。

## 追加内容

```csharp
var append_error = repository.Append (id, "alice", "first note"u8);

if (append_error is not AppendSliceError.None) {
  Console.WriteLine (append_error);
}
```

`Append` 接收原始字节，并在内容前加上 `\n\n`。`divider` slice 会在
内容后加上 `\n\n---`；`timestamp` slice 会在分隔线前加上一行 UTC
引用。只有追加模式的 slice 接受追加。身份必须与 slice 的 front
matter 一致。

## 读取元数据

```csharp
var read = repository.ReadSliceMeta (id);

if (read.Error is not ReadSliceError.None) {
  Console.WriteLine (read.Error);
  return;
}

if (read.IsArchived) {
  Console.WriteLine (read.ArchivedMeta.Archived);
}
else {
  Console.WriteLine ($"{read.Meta.Identity} {read.Meta.Created:O}");
}
```

`ReadSliceMeta` 只返回元数据，不返回正文。要读取正文，请直接打开
`src/` 下的 slice 文件。超过 2 MiB 的文件请使用 `ReadSliceMetaLarge`。

## 归档 slice

```csharp
var archive_error = repository.Archive (id);

if (archive_error is not ArchiveSliceError.None) {
  Console.WriteLine (archive_error);
}
```

归档是最终操作。front matter 会增加 `archived` 时间戳并去掉任何
`append` 字段；正文保持不变。之后的追加会返回 `SliceArchived`，
再次归档会返回 `SliceAlreadyArchived`。

## 生成链接

```csharp
var (link, link_error) = Link.Generate ("demo", id);

if (link_error is not GenerateLinkError.None) {
  Console.WriteLine (link_error);
  return;
}

Console.WriteLine (link); // omm://demo/s/<uuid>
```

要把仓库标识符映射到路径，请在仓库根目录的 `omm.map` 中为每个
仓库写一行：

```text
demo /home/you/notes/demo
```

然后用 `Link.GetMapInfo ("/home/you/omm-demo", "demo")` 读取，或用
`Link.ReadMap ("/home/you/omm-demo")` 列出所有条目。

## 处理错误

每个错误枚举都有 `None = 1`。用 `None` 比较错误，例如
`open_error is not OpenRepositoryError.None`。仅当错误为 `None` 时
才使用值槽，因为失败时槽位是 `null!` 或 `default`。预期内的失败
通过返回值报告，绝不抛出异常。

当一个操作有多种预期失败时使用 switch。显式列出所有已知成员，
最后用一个 `_` 分支把未知值报告为 `(AppendSliceError)(-1)`：

```csharp
switch (append_error) {
  case AppendSliceError.None:
    break;
  case AppendSliceError.SliceArchived:
  case AppendSliceError.NotAppendMode:
    Console.WriteLine ("this slice cannot take appends");
    break;
  case AppendSliceError.LockTimeout:
    Console.WriteLine ("the slice lock is busy; try again");
    break;
  case AppendSliceError.RepositoryNotFound:
  case AppendSliceError.InvalidUuid:
  case AppendSliceError.SliceNotFound:
  case AppendSliceError.IdentitiesMissing:
  case AppendSliceError.FrontMatterMissing:
  case AppendSliceError.IdentityInvalid:
  case AppendSliceError.IdentityNotDefined:
  case AppendSliceError.IdentityMismatch:
  case AppendSliceError.TimestampInvalid:
  case AppendSliceError.FrontMatterMalformed:
  case AppendSliceError.DuplicateField:
  case AppendSliceError.ArchivedEmpty:
  case AppendSliceError.AppendInvalid:
  case AppendSliceError.ArchivedAppendPresent:
  case AppendSliceError.IoFailure:
  case AppendSliceError.FileTooLarge:
  case AppendSliceError.LockDirectoryNotFound:
  case AppendSliceError.TempDirectoryNotFound:
    Console.WriteLine ($"append failed: {append_error}");
    break;
  case _:
    return (AppendSliceError)(-1);
}
```

## 下一步

- [使用](usage.md) 详细说明格式和限制。
- [PowerShell 模块](powershell.md) 说明如何安装模块并在 PowerShell
  中调用 Omm 类型。
- [API 参考](../api/index.md) 列出每个公开类型和成员。
