---
title: 目录结构
---

本页描述仓库的目录布局。

## 源码

- `src/` 存放生产项目。
  - `src/Omm/x.csproj` 构建 .NET 10 的 `Omm` 库。该库把 slice 以
    Markdown 文件的形式存放在仓库目录中。
  - 源码文件夹与命名空间对应：
    - `Storage/` —— `Repository`（仓库操作）、`Atomic`（临时文件、
      锁、提交、句柄原语）以及 `Link`（链接和 `omm.map`）。
    - `Slices/` —— `SliceId`、`SliceMeta`、`ArchivedSliceMeta`、
      `SliceAppend`、`SliceAppendText`、`SliceStyle`、`Timestamp`，
      以及 `Result.cs`，其中包含除两个 Link 枚举以外的错误枚举、
      `CreateSliceResult` 和 `ReadSliceResult`。
    - `Format/` —— `SliceFrontMatter` 及其解析器，以及
      `SliceFrontMatterFields`、`SliceFrontMatterLines` 和
      `SliceFrontMatterLayout` 值类型。
    - `Configuration/` —— `ConfigFile`，负责解析配置路径并加载
      默认追加样式。
    - `Paths/` —— `PathRules`，路径校验与规范化。
    - `Yaml/` —— 供 front matter 解析器和配置解析器使用的底层增量
      解析协议类型。
  - 库不会为预期内的失败抛出异常；操作返回错误枚举。所有错误枚举
    都位于 `Slices/Result.cs`，但 `Storage/Link.cs` 中的
    `GenerateLinkError` 和 `ReadMapError` 除外。
  - `src/psmodule/` 存放 PowerShell 模块。`Omm.psd1` 是加载
    `Omm.dll` 的模块清单；`Omm.psm1` 注册三个类型加速器，不导出
    函数；`install.ps1` 把模块安装到 `<ModulesPath>/Omm/<Version>`
    并维护 profile 块；`test/psmodule/run-tests.ps1` 是测试脚本；`README.md`
    说明模块。
- `test/` 存放测试项目。
  - `test/Omm/x.csproj` 是使用 xUnit v3 的 Microsoft Testing Platform
    可执行项目，并引用库项目。
  - 测试文件夹按覆盖领域分组：`Configuration/`、`Format/`、
    `Slices/` 和 `Storage/`。库的 `Paths/` 和 `Yaml/` 文件夹没有
    专门的测试文件夹。共享辅助代码和程序集初始化位于项目根目录。

## 构建文件

- `Omm.slnx` 把库项目和测试项目组织起来，用于根目录构建。
- 每个项目文件都命名为 `x.csproj`；目录名标识项目。
- `Directory.Build.props` 设置目标框架、语言版本、分析器、XML 文档
  生成以及产物输出。构建产物进入系统临时目录的 `build/` 文件夹，
  名称由项目路径派生，因此 `x.csproj` 项目不会冲突。
- `global.json` 为测试选择 Microsoft Testing Platform 运行器。

## 文档

- `doc/` 存放手工编写的文档站点源码。
  - `index.md` 是语言入口页；它链接英文和中文，并列出共享的格式和
    实践入口。它不列出站点所有页面。根 `doc/toc.yml` 只列出
    `format/` 和 `practice/`。
  - `en/` 存放英文站点。
    - `en/index.md` 是包含指南和 API 地图的概览。
    - `en/guide/start.md` 是端到端教程。
    - `en/guide/usage.md` 介绍概念、格式和行为限制。
    - `en/guide/powershell.md` 介绍 PowerShell 模块。
    - `en/guide/directory-map.md` 是本页。
    - `en/api/` 存放手写的 API 参考，共 11 页：`en/api/index.md`
      是概览，其余 `en/api/*.md` 页面按领域记录公开类型。
  - `zh/` 存放中文翻译。
    - `zh/index.md` 是包含指南和 API 地图的概览译文。
    - `zh/guide/start.md` 是教程译文。
    - `zh/guide/usage.md` 是概念、格式和行为限制的译文。
    - `zh/guide/powershell.md` 是 PowerShell 模块指南的译文。
    - `zh/guide/directory-map.md` 是本页的中文版。
    - `zh/api/` 存放 API 参考译文，共 11 页：`zh/api/index.md` 是
      概览，其余 `zh/api/*.md` 页面按领域记录公开类型。
  - `README.md` 存放本文件夹的站点维护说明，不发布。
  - `format/` 存放文档、Markdown、README 和 C# 的共享格式规则。
  - `practice/` 存放共享的实现实践笔记。
  - `toc.yml` 文件定义站点导航。根 `doc/toc.yml` 只列出 `format/`
    和 `practice/`；语言树在 `doc/en/`、`doc/en/guide/`、
    `doc/en/api/`、`doc/zh/`、`doc/zh/guide/`、`doc/zh/api/` 下各有
    自己的 `toc.yml`；共享树在 `doc/format/`、`doc/practice/` 和
    `doc/practice/csharp/` 下也有。
  - `docfx.json` 配置 DocFX 站点；构建和预览命令见
    `doc/README.md`。它不提取 API 元数据；API 参考在
    `doc/en/api/` 和 `doc/zh/api/` 下手写。
  - `_site/` 是生成产物，已被 git 忽略。
- 每个文档页面和 `toc.yml` 文件都是手工编写的 Markdown 或 YAML；
  没有生成的 API 输出。

## 其他文件

- `.agents/` 存放面向 agent 的技能和任务笔记。
- `.editorconfig` 配置格式化和分析器严重级别。
- `.gitattributes` 设置换行符。
- `.gitignore` 排除生成产物（`doc/_site/`、`**/obj/`、
  `TestResults/`）。
- `LICENSE` 声明 Apache-2.0。
- `README.md` 是仓库入口。
