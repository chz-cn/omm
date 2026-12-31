---
title: Omm documentation
---

Omm is a .NET 10 library that stores agent memory as plain Markdown slice
files in one repository directory. The files are the source of truth.
Omm adds validated front matter, atomic writes, locks, and links on top.

## Start here

- [Getting started](guide/start.md): a tutorial that walks through one
  repository from an empty directory to an archived slice and a link.
- [Usage](guide/usage.md): concepts, file formats, append styles,
  archiving, limits, and failure handling.
- [PowerShell module](guide/powershell.md): install the module and call
  Omm types from PowerShell.
- [Directory map](guide/directory-map.md): how the source tree, build
  files, and documentation are laid out.

## API map

Start with the [API reference overview](api/index.md) for conventions
that apply to every page.

Storage:

- [Repository](api/repository.md): open, create, append, archive, read.
- [Atomic](api/atomic.md): temp files, locks, commits, handle helpers.
- [Link](api/links.md): link generation and `omm.map` reading.

Slices:

- [Slices](api/slices.md): ids, metadata, style, time, result structs.
- [Slice append](api/slice-append.md): `SliceAppend`, `SliceAppendText`.
- [Slice errors](api/slice-errors.md): open, create, and read errors.
- [Append and archive errors](api/append-archive-errors.md): append and
  archive errors.

Format and input:

- [Front matter](api/front-matter.md): fields, lines, layout, file reads.
- [Configuration and paths](api/configuration-and-paths.md): `ConfigFile`
  and `PathRules`.
- [YAML](api/yaml.md): low-level parser protocol types.

## Contributor references

Format rules:

- [Markdown conventions](../format/markdown.md)
- [C# formatting conventions](../format/csharp.md)
- [Documentation standards](../format/documentation.md)
- [README conventions](../format/readme.md)

Practice notes:

- [Test practices](../practice/tests.md)
- [.NET CLI practices](../practice/dotnet-cli.md)
- [C# type design](../practice/csharp/type-design.md)
