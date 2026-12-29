# 配置与路径（Configuration and paths）

[English](../../en/api/configuration-and-paths.md) | 中文

命名空间：`Omm.Configuration`（`ConfigFile`）与 `Omm.Paths`
（`PathRules`）。

## ConfigFile

解析配置路径并加载默认追加样式的 `static class`。

- `static (SliceAppend Append, CreateSliceError Error)
  TryLoadDefaultAppend ()` —— 用
  `PathRules.TryGetFullPath (GetConfigPath ())` 解析路径；结果为
  null 返回 `(default, ConfigPathInvalid)`。以 `FileMode.Open`、
  `FileAccess.Read` 和 `FileShare.ReadWrite` 打开文件。文件或目录
  缺失返回 `(default, None)`，表示没有配置样式。文件不小于 2 MiB
  返回 `(default, ConfigTooLarge)`。将文件按严格 UTF-8、以 `\n`
  分隔的行读取。允许空行；非空行必须是共享 YAML 子集中语法有效的
  `key: value` 行，否则结果为 `ConfigMalformed`。只使用完全小写的
  `append` 键；其他语法有效的键会被忽略（不检查其值）。`append`
  至多出现一次，其值必须恰好为 `None`、`divider` 或 `timestamp`
  （区分大小写，且在值缓冲区内）；否则结果为 `ConfigMalformed`。
  缺少 `append` 键返回 `(default, None)`。`IOException`、
  `UnauthorizedAccessException` 和 `SecurityException` 返回
  `IoFailure`；`PathTooLongException` 和 `NotSupportedException`
  返回 `ConfigPathInvalid`。
- `static string GetConfigPath ()` —— 当 `OMM_CONFIG` 环境变量非空
  时返回它；否则返回 `<profile>/.config/omm/config.yml`，其中
  `<profile>` 取 `HOME`、`USERPROFILE` 和用户配置文件目录中第一
  个非空白项。不校验也不解析该路径。

## PathRules

用于路径校验和规范化的 `static class`。

- `static string? TryGetFullPath (string path)` —— 当
  `IsUsablePath (path)` 为 false、`Path.GetFullPath` 抛出
  `NotSupportedException`、`PathTooLongException`、
  `SecurityException` 或 `IOException`，或解析后的路径违反平台
  限制时返回 `null`。在 Windows 上，完整路径至多 32767 个字符，
  每个组成部分至多 255 个字符，且 `:` 仅允许作为驱动器分隔符
  （`X:\` 或 `X:/`）。在其他系统上，UTF-8 字节长度必须小于 4096，
  每个组成部分至多 255 个 UTF-8 字节。否则返回绝对路径。
- `static bool IsUsablePath (string path)` —— 当 `path` 非 null、
  非空白且不含无效的路径字符时返回 true。除
  `Path.GetInvalidPathChars` 外，在 Windows 上还拒绝作为驱动器
  分隔符以外出现的 `:`，并拒绝除 `\` 和 `/` 之外的
  `Path.GetInvalidFileNameChars`。不检查存在性、长度或组成部分
  限制。
