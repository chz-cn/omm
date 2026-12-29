---
title: .NET CLI practices
---

## Clean code standard

Use `dotnet format Omm.slnx --severity info --verify-no-changes` as the
standard for a clean tree. It checks whitespace, code style, and analyzer
diagnostics at `info` severity and exits non-zero when any file would
change.

## Filtering noisy diagnostics

`dotnet format` accepts `--diagnostics <ids>` to focus on specific rules and
`--exclude-diagnostics CS1591` to leave out high-volume diagnostics such as
missing XML comments. These switches belong to `dotnet format` only.

For `dotnet build` and `dotnet test`, pass the MSBuild property
`-p:NoWarn=CS1591` to suppress the same compiler warning and keep the
remaining warnings visible. Combine several IDs with a semicolon when needed,
for example `-p:NoWarn="CS1591;CA1062"`. Filtering shapes the report; the
clean standard stays the same.
