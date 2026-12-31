---
title: Omm 文档
---

Omm 是一个 .NET 10 库，用于把 agent 记忆以纯 Markdown slice 文件的
形式保存在一个仓库目录中。文件本身就是事实来源。Omm 在其上提供
经过校验的 front matter、原子写入、锁以及链接。

## 从这里开始

- [快速上手](guide/start.md)：从空目录开始，逐步完成一个仓库的教程，
  直到归档一个 slice 并生成一个链接。
- [使用](guide/usage.md)：概念、文件格式、追加样式、归档、限制以及
  失败处理。
- [PowerShell 模块](guide/powershell.md)：安装模块并在 PowerShell 中
  调用 Omm 类型。
- [目录结构](guide/directory-map.md)：源码树、构建文件和文档的布局。

## API 一览

请先阅读 [API 参考概览](api/index.md)，了解适用于每一页的约定。

存储：

- [Repository](api/repository.md)：打开、创建、追加、归档、读取。
- [Atomic](api/atomic.md)：临时文件、锁、提交以及句柄辅助方法。
- [Link](api/links.md)：链接生成以及读取 `omm.map`。

切片：

- [Slices](api/slices.md)：id、元数据、样式、时间以及结果结构体。
- [Slice append](api/slice-append.md)：`SliceAppend`、`SliceAppendText`。
- [Slice errors](api/slice-errors.md)：打开、创建和读取错误。
- [Append and archive errors](api/append-archive-errors.md)：追加和
  归档错误。

格式与输入：

- [Front matter](api/front-matter.md)：字段、行、布局以及文件读取。
- [Configuration and paths](api/configuration-and-paths.md)：`ConfigFile`
  和 `PathRules`。
- [YAML](api/yaml.md)：底层解析器协议类型。

## 贡献者参考

格式规则：

- [Markdown 规范](../format/markdown.md)
- [C# 格式规范](../format/csharp.md)
- [文档规范](../format/documentation.md)
- [README 规范](../format/readme.md)

实践笔记：

- [测试实践](../practice/tests.md)
- [.NET CLI 实践](../practice/dotnet-cli.md)
- [C# 类型设计](../practice/csharp/type-design.md)
