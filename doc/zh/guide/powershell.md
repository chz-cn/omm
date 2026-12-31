---
title: PowerShell 模块
---

Omm 的 PowerShell 模块位于 `src/psmodule/`。它不导出任何函数：
安装后会把 `Omm.dll` 和一个小的模块清单放在一起，并注册三个类型
加速器，因此在 PowerShell 中可以直接用 `[Type]::Member` 调用 Omm
类型。模块需要 PowerShell 7.6 或更高版本，因为库的目标框架是
`net10.0`。安装时构建库需要 .NET 10 SDK；如果通过 `-DllPath` 传入
预编译的 `Omm.dll`，则不需要 SDK。

## 安装

在仓库的检出目录中运行安装脚本：

```sh
pwsh -NoProfile -File src/psmodule/install.ps1
```

安装脚本会读取 `src/Omm/x.csproj` 中的版本号，检查
`src/psmodule/Omm.psd1` 是否与之匹配，然后执行 `dotnet publish`
构建库，并把模块安装到 `<ModulesPath>/Omm/<Version>/`。安装目录
包含 `Omm.psd1`、`Omm.psm1`、`Omm.dll`（目标 DLL 被占用时改为
`Omm.<hash8>.dll`）以及 `omm-module.json`。安装脚本还会在选定的
profile 中写入一个位于 `# >>> omm module >>>` 与
`# <<< omm module <<<` 之间的 `Import-Module` 块。安装完成后请新开
一个 shell。

不要直接导入仓库中的副本：

- `Import-Module src/psmodule/Omm.psd1` 会失败，因为清单旁没有
  构建好的 `Omm.dll`。
- `Import-Module src/psmodule/Omm.psm1` 会失败，因为 Omm 类型尚未
  加载。

常用选项：

- `-ModulesPath <dir>`：安装到其他模块目录。
- `-ProfileScope CurrentUserAllHosts`：写入所有主机共用的
  profile（`profile.ps1`），而不是当前主机的 profile。
- `-ProfilePath <file>`：把块写入指定的 profile 文件。
- `-SkipProfile`：不添加也不保留 profile 块；已有安装记录了 profile
  时，会移除其中的 Omm 块。
- `-DllPath <file>`：安装预编译的 `Omm.dll` 并跳过构建。
- `-SkipBuild`：跳过构建，需要同时传入 `-DllPath`。
- `-Configuration <name>`：`dotnet publish` 使用的配置。
- `-Force`：覆盖不匹配的已有安装。
- `-WhatIf`：只做校验和预检查，不构建也不写入。

各选项的确切校验规则和选项冲突见 `src/psmodule/README.md`。

## 类型加速器

`Get-Command -Module Omm` 返回为空。这是正常的，因为模块不导出
任何函数。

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
$root = Join-Path ([IO.Path]::GetTempPath()) 'omm-demo'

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
  Remove-Item -LiteralPath $root -Recurse -Force
}
```

不带显式样式的 `CreateSliceAppend('alice')` 会读取
`<profile>/.config/omm/config.yml`，其中 `<profile>` 依次取 `HOME`
环境变量、`USERPROFILE` 环境变量和操作系统用户目录中第一个非空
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
默认值 `0`，它不同于显式的无后缀追加模式 `SliceAppend.None`。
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

在仓库的检出目录中运行卸载脚本：

```sh
pwsh -NoProfile -File src/psmodule/install.ps1 -Uninstall
```

卸载会删除 `<ModulesPath>/Omm` 下的所有已安装版本，以及每个版本
的 `omm-module.json` 标记中记录的 profile 块。请先关闭所有加载过
Omm 的 shell：如果有文件被占用或标记无效，卸载会以退出码 1 退出
且不做任何改动。卸载成功后再运行一次会成功且不产生任何变化。
卸载只接受 `-ModulesPath`、`-ProfilePath`、`-WhatIf` 和 `-Confirm`。

## 下一步

- [快速上手](start.md) 带你走完一个仓库的完整流程。
- [使用说明](usage.md) 详细说明格式和限制。
- [API 参考](../api/index.md) 列出每个公开类型和成员。
- [目录结构](directory-map.md) 描述仓库布局。
