# src/Omm Agent Guide

## Directory map

- Architecture map:
  - `OmmSession` is the single entry point and the only type that touches
    the file system. It holds the root path and creates, reads, edits,
    archives, and reports on sessions directly.
  - `OmmConfiguration` resolves the memory root from a JSON file;
    `SessionDocument` parses and writes one Markdown file;
    `Section` holds the ordered section map.
  - `OmmError` is the error vocabulary every operation returns.
  - `SessionMeta`, `SessionResult`, and `SessionStatus` are the value types
    the operations return.
  - The `Omm` namespace holds only `Section`. Everything else lives in
    `Omm.Sections`, so a caller imports both to use the library.
- `Section.cs` is the ordered, exact-name-to-body map; it is a struct with
  no collection interface, so a boxed copy cannot detach it.
- `Sections/OmmSession.cs` implements every operation on sessions; preserve
  the file format because the Markdown file, not this library, is the
  source of truth.
- `Sections/OmmConfiguration.cs` locates and reads the configuration; keep
  the failure paths explicit rather than guessing a root.
- `Sections/OmmTimestamp.cs` produces and parses the UTC second-precision
  stamp used in front-matter; preserve the exact layout.
- `Sections/OmmError.cs` is the error vocabulary; add a member rather than
  folding a new failure into an existing one, because callers branch on it.
- `Sections/SessionId.cs` validates lowercase UUIDv4 identifiers and pins
  the version and variant positions.
- `Sections/SessionDocument.cs` is internal and parses or writes a single
  file; writes always replace the file through a temporary file and a
  rename.
- `Sections/SessionMetaFactory.cs` is internal and projects front-matter
  onto `SessionMeta`.
- `.editorconfig` contains local analyzer exceptions; keep suppressions
  narrowly scoped.
- `x.csproj` defines the assembly identity and analyzer references.

## Coordination

- Coordinate public API changes with the owners of `test/Omm` and
  `docfx/guide` because tests and user documentation depend on the library
  contract.

## Working rules

- Keep every data-carrying type a value type. Structs passed by value are
  the intended shape here; do not convert one to a class for convenience.
- Do not add `InternalsVisibleTo`. Every behavior must be reachable through
  the public API; if a test needs an internal type, the API is missing a
  seam, so widen the public surface instead.
- Do not throw. Every failure is an `OmmError` value: an operation that
  returns a session returns `(SessionResult, OmmError)`, one that returns a
  scalar returns `(T, OmmError)`, and one with a single outcome uses
  `TryX (out T)`. Catch `IOException` and `UnauthorizedAccessException` at
  the boundary and map them to `OmmError.IoFailure`; a `throw` may not
  escape this assembly.
- Keep conditionals to short arms. An if/else that assigns a merged value
  stays a statement rather than becoming a nested conditional expression.
- Preserve the on-disk format exactly. Existing session files are the
  source of truth, and the reference implementation must produce the same
  bytes for the same operations.
- Do not decide what a session contains. A new session starts with no
  sections, and the caller names each one; a built-in default list is the
  same mistake as inferring an identity from configuration.
- Keep the namespace layout: `Omm` holds `Section` only, and new types go
  under `Omm.Sections` in the `Sections/` directory. The analyzer setting
  `dotnet_style_namespace_match_folder` ties the namespace to the folder
  name, so a move must update both together.

## Special file standards

- `x.csproj` carries `AssemblyName` and `RootNamespace`; both must stay
  `Omm` because consumers reference the assembly by that name.
- `.editorconfig` contains library-specific analyzer suppressions; keep
  them narrowly scoped so broad exclusions do not hide unrelated
  diagnostics.
- `Sections/OmmSession.cs` performs the only file-system writes; preserve
  the temporary-file-and-rename step because hard-link snapshots of the
  session directory depend on files never being modified in place.
- `Sections/SessionDocument.cs` decides the exact bytes written; changing
  the section or front-matter layout alters files the reference
  implementation also reads.

## Common tasks

- Minimum project build: `dotnet build src/Omm/x.csproj --no-restore`.
- Release build: `dotnet build src/Omm/x.csproj -c Release`.
- Locate the produced assembly: `dotnet build src/Omm/x.csproj -c Release
  -v n` prints the output path under the artifacts directory configured in
  `Directory.Build.props`.
- Full library test suite: `dotnet test test/Omm/x.csproj --no-restore`.
- Analyzer and formatting check: `dotnet format Omm.slnx
  --verify-no-changes --no-restore`.
