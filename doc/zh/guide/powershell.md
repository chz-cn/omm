---
title: PowerShell 模块
---

Omm 的 PowerShell 模块位于 `src/psmodule/`。它由模块清单
`Omm.psd1`、模块脚本 `Omm.psm1` 以及放在二者旁边的构建产物
`Omm.dll` 组成。加载模块会加载 `Omm.dll` 并注册三个类型加速器，
因此在 PowerShell 中可以直接用 `[Type]::Member` 调用 Omm 类型。
模块唯一导出的函数是 `Import-Omm`：它不接受参数，也不做任何事；
调用它只是用来触发 PowerShell 自动加载模块并注册类型加速器。模块
需要 PowerShell 7.6 或更高版本，因为库的目标框架是 `net10.0`。
构建 `Omm.dll` 需要 .NET 10 SDK。

## 安装

在仓库的检出目录中发布库：

```sh
dotnet publish src/Omm/x.csproj -c Release -o /tmp/omm-publish
```

把三个文件复制到 `PSModulePath` 下某个模块目录的
`Omm/0.1.0/` 中。版本目录与 `Omm.psd1` 中的 `ModuleVersion`
一致。

Windows（PowerShell）：

```powershell
$dest = Join-Path $HOME 'Documents/PowerShell/Modules/Omm/0.1.0'
dotnet publish src/Omm/x.csproj -c Release -o "$env:TEMP\omm-publish"
$null = New-Item -ItemType Directory -Force -Path $dest
Copy-Item "$env:TEMP\omm-publish\Omm.dll", `
  src/psmodule/Omm.psd1, src/psmodule/Omm.psm1 -Destination $dest
```

Linux（sh）：

```sh
dest="$HOME/.local/share/powershell/Modules/Omm/0.1.0"
dotnet publish src/Omm/x.csproj -c Release -o /tmp/omm-publish
mkdir -p "$dest"
cp /tmp/omm-publish/Omm.dll src/psmodule/Omm.psd1 \
  src/psmodule/Omm.psm1 "$dest"
```

不要直接导入仓库中的副本：`Import-Module src/psmodule/Omm.psd1`
会失败，因为清单旁没有构建好的 `Omm.dll`。

## 加载

在每个需要 Omm 的 shell 中调用一次 `Import-Omm`：

```powershell
Import-Omm
```

该函数由模块导出，因此调用它会从 `PSModulePath` 加载模块并注册
类型加速器。在同一会话中再次调用不会产生任何效果。

如果希望每个新 shell 都自动加载 Omm，可以把 `Import-Omm` 加入
profile（`$PROFILE`）：

```powershell
Add-Content -Path $PROFILE -Value 'Import-Omm'
```

## 类型加速器

`Get-Command -Module Omm` 只列出 `Import-Omm`。这是正常的。

模块注册三个类型加速器：

- `[OmmRepository]` 是 `[Omm.Storage.Repository]`。
- `[OmmSliceId]` 是 `[Omm.Slices.SliceId]`。
- `[OmmSliceAppend]` 是 `[Omm.Slices.SliceAppend]`。

`Remove-Module Omm` 不会移除已加载的类型和类型加速器；由于程序集
仍处于加载状态，它们会一直可用，直到 PowerShell 进程退出。

## 创建、追加和读取 slice

身份（identity）是 `identities/` 下的一个目录名。它只能使用小写
ASCII 字母、`-` 和 `.`，长度不超过 64 字节，不能是 `.`，也不能
包含 `..`。为某个身份创建 slice 前必须先创建对应目录。`TryOpen`
只创建仓库根目录、`lock/` 和 `tmp/`，不创建 `identities/`。
返回元组值的方法通过 `.Item1` 和 `.Item2` 成员读取结果，而不是
解构。

`Append` 按原样写入字节，因此请传入不带 BOM 的 UTF-8 `byte[]`；
BOM 会成为 slice 正文的一部分。只有追加模式的 slice 接受追加，并且
传给 `Append` 的身份必须与 slice 的 front matter 一致。由
`CreateSlice` 创建的普通 slice 会拒绝追加。

```powershell
$root = Join-Path ([IO.Path]::GetTempPath()) (
  'omm-demo-' + [Guid]::NewGuid().ToString('N')
)

try {
  $null = [IO.Directory]::CreateDirectory(
    (Join-Path $root 'identities/alice')
  )

  $open = [OmmRepository]::TryOpen($root)
  if ($open.Item2 -ne [Omm.Slices.OpenRepositoryError]::None) {
    throw "open failed: $($open.Item2)"
  }
  $repository = $open.Item1

  $created = $repository.CreateSliceAppend(
    'alice', [OmmSliceAppend]::Divider
  )
  if ($created.Error -ne [Omm.Slices.CreateSliceError]::None) {
    throw "create failed: $($created.Error)"
  }

  $id = $created.Meta.Id
  $content = [Text.UTF8Encoding]::new($false).GetBytes('first note')
  $appendError = $repository.Append($id, 'alice', $content)

  $read = $repository.ReadSliceMeta($id)
  "append: $appendError; identity: $($read.Meta.Identity)"
}
finally {
  Remove-Item -LiteralPath $root -Recurse -Force `
    -ErrorAction SilentlyContinue
}
```

不带显式样式的 `CreateSliceAppend('alice')` 会读取
`<profile>/.config/omm/config.yml`，其中 `<profile>` 依次取 `HOME`
环境变量、`USERPROFILE` 环境变量和操作系统用户目录中第一个非空白
的值。在 Windows 上只有 `USERPROFILE` 时，文件路径是
`$env:USERPROFILE\.config\omm\config.yml`。设置 `OMM_CONFIG` 可以
改用其他文件，也可以在配置文件中写 `append: divider`、
`append: timestamp` 或 `append: None`。文件或 `append` 键不存在时，
该调用创建普通 slice。

`CreateSliceAppend(identity, append)` 创建显式追加模式的 slice，
返回的 `Path` 是 `$null`；`CreateSliceAppend('alice')` 在配置文件
提供了有效 `append` 样式时也是如此。当文件或 `append` 键不存在时，
`CreateSliceAppend('alice')` 会回退到 `CreateSlice`，此时 `Path`
是 slice 文件路径而不是 `$null`。普通 slice 的 `Meta.Append` 是
默认值 `0`，它不同于显式的无后缀追加模式
`[OmmSliceAppend]::None`。
`Archive($id)` 归档 slice 后该 slice 变为只读，操作返回
`ArchiveSliceError`；用 `ReadSliceMeta` 的 `IsArchived` 和
`ArchivedMeta` 判断是否已归档。`ReadSliceMeta` 只读取元数据，不返回
正文；要读取正文，请直接打开 `src/` 下的 slice 文件。格式细节见
[使用说明](usage.md)。

## slice 标识符

`[OmmSliceId]::New.Invoke()` 调用静态的 `New` 方法，生成一个随机
的版本 4 标识符。请写成 `::New.Invoke()`，不要写 `::New()`：后者
会被解析成构造函数调用，并静默返回默认标识符。`TryParse` 接收
小写 UUID 的字节。

```powershell
$newId = [OmmSliceId]::New.Invoke()
"new id valid: $($newId.IsValid)"
$text = [Text.Encoding]::ASCII.GetBytes($newId.ToString())
$parsed = [OmmSliceId]::TryParse($text)
"parsed matches: $($parsed.Equals($newId))"
```

## 卸载

先关闭所有加载过 Omm 的 shell，再删除 `<ModulesPath>` 下的 `Omm`
模块目录；如果曾在 profile 中加入 `Import-Omm`，把它一并删掉。

Windows（PowerShell）：

```powershell
Remove-Item -Recurse -Force (
  Join-Path $HOME 'Documents/PowerShell/Modules/Omm'
)
```

Linux（sh）：

```sh
rm -rf "$HOME/.local/share/powershell/Modules/Omm"
```

在 Windows 上，已加载的 `Omm.dll` 会锁住目录，所以要先关闭这些
shell。卸载不会触碰其他目录或模块。

## 下一步

- [快速上手](start.md) 带你走完一个仓库的完整流程。
- [使用说明](usage.md) 详细说明格式和限制。
- [API 参考](../api/index.md) 列出每个公开类型和成员。
- [目录结构](directory-map.md) 描述仓库布局。
