# src/Omm/Sections Agent Guide

## Directory map

- Architecture map:
  - `OmmSession` is the single entry point and the only type that touches
    the file system. It holds the root path and creates, reads, edits,
    archives, and reports on sessions directly.
  - `OmmConfiguration` resolves the memory root from a JSON file;
    `SessionDocument` parses and writes one Markdown file.
  - `OmmError` is the error vocabulary every operation returns.
  - `SessionMeta`, `SessionResult`, and `SessionStatus` are the value types
    the operations return.
  - `Section` lives in the parent `Omm` namespace, not here, so this folder
    imports it with `using Omm;`.
- `OmmSession.cs` implements every operation on sessions; preserve the file
  format because the Markdown file, not this library, is the source of
  truth.
- `OmmConfiguration.cs` locates and reads the configuration; keep the
  failure paths explicit rather than guessing a root.
- `OmmTimestamp.cs` produces and parses the UTC second-precision stamp used
  in front-matter; preserve the exact layout.
- `OmmError.cs` is the error vocabulary; add a member rather than folding a
  new failure into an existing one, because callers branch on it.
- `SessionId.cs` validates lowercase UUIDv4 identifiers and pins the version
  and variant positions.
- `SessionDocument.cs` is internal and parses or writes a single file;
  writes always replace the file through a temporary file and a rename.
- `SessionMetaFactory.cs` is internal and projects front-matter onto
  `SessionMeta`.

## Coordination

- Coordinate public API changes with the owners of `test/Omm` and
  `docfx/guide` because tests and user documentation depend on the library
  contract.
- Coordinate a namespace change with the owner of `src/Omm/Section.cs`,
  since a move across this boundary changes that file's `using Omm.Sections;`
  directive and reverses for the files here.

## Working rules

- Keep every file in this folder in namespace `Omm.Sections`. The analyzer
  setting `dotnet_style_namespace_match_folder` ties the namespace to the
  folder path, so a new file placed here belongs to `Omm.Sections` and not
  to `Omm`.
- Do not decide what a session contains. A new session carries a title and
  no sections; `SessionDocument.Create` takes no default list, and the
  caller names each section through `Append` or `SetSection`.
- Do not add `InternalsVisibleTo`. Every behavior must be reachable through
  the public API; if a test needs an internal type, the API is missing a
  seam, so widen the public surface instead.
- Do not throw. Every failure is an `OmmError` value: an operation that
  returns a session returns `(SessionResult, OmmError)`, one that returns a
  scalar returns `(T, OmmError)`, and one with a single outcome uses
  `TryX (out T)`. Catch `IOException` and `UnauthorizedAccessException` at
  the boundary and map them to `OmmError.IoFailure`; a `throw` may not
  escape this assembly.
- Preserve the on-disk format exactly. Existing session files are the source
  of truth. Two documented deviations from the PowerShell reference exist
  and are intended: section names are matched case-sensitively, and a new
  session has no default sections. See `.agents/AGENTS.md` for why.

## Special file standards

- `OmmSession.cs` performs the only file-system writes; preserve the
  temporary-file-and-rename step because hard-link snapshots of the session
  directory depend on files never being modified in place.
- `SessionDocument.cs` decides the exact bytes written; changing the
  section or front-matter layout alters files the reference implementation
  also reads. A byte comparison against the reference now requires making
  the reference's four default sections explicit on both sides, because
  this library no longer emits them.
- `OmmError.cs` members carry explicit numeric values because Roslynator
  RCS1161 requires it, and callers branch on the member rather than on a
  message string.

## Common tasks

- Minimum project build: `dotnet build src/Omm/x.csproj --no-restore`.
- Full library test suite: `dotnet test test/Omm/x.csproj --no-restore`.
- Analyzer and formatting check: `dotnet format Omm.slnx
  --verify-no-changes --no-restore`.
- Line length: the format gate does not enforce `max_line_length`, so scan
  this folder explicitly. Include both directories, or the files here are
  skipped:

```powershell
Get-ChildItem src/Omm/*.cs, src/Omm/Sections/*.cs | ForEach-Object {
  $n = 0
  Get-Content $_.FullName | ForEach-Object {
    $n++
    if ($_.Length -gt 80) { "$($_.Name):$n $($_.Length)" }
  }
}
```
