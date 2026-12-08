# src/Omm Agent Guide

## Directory map

- Architecture map:
  - `Section` is the ordered, exact-name map from section name to body. It
    is the only type in namespace `Omm`.
  - `OmmSession` is the single entry point and the only type that touches
    the file system; `OmmConfiguration` resolves the memory root,
    `SessionDocument` parses and writes one file, and `OmmError` is the
    error vocabulary. These live in `Omm.Sections`.
  - `SessionMeta`, `SessionResult`, and `SessionStatus` are the value types
    the operations return; they also live in `Omm.Sections`.
- `Section.cs` is the ordered, exact-name-to-body map; it is a struct with
  no collection interface, so a boxed copy cannot detach it. Names are
  compared ordinally, so `Notes` and `notes` are two sections.
- `Sections/` holds every other type in namespace `Omm.Sections`; see
  `Sections/AGENTS.md` for that folder's rules.
- `.editorconfig` contains local analyzer exceptions; keep suppressions
  narrowly scoped.
- `x.csproj` defines the assembly identity and analyzer references.

## Coordination

- Coordinate public API changes with the owners of `test/Omm` and
  `docfx/guide` because tests and user documentation depend on the library
  contract.
- Coordinate changes to `Section.cs` with the owner of `Sections/`, because
  the two namespaces import each other and a rename changes both sides.

## Working rules

- Keep every data-carrying type a value type. Structs passed by value are
  the intended shape here; do not convert one to a class for convenience.
- Keep this folder and its namespace in step. `dotnet_style_namespace_match_folder`
  ties the namespace to the folder path, so a file added here is in `Omm`.
  `Section.cs` is the only type in `Omm`; a second one would defeat the
  split, so put a new type in `Sections/` instead.
- Do not add `InternalsVisibleTo`. Every behavior must be reachable through
  the public API; if a test needs an internal type, the API is missing a
  seam, so widen the public surface instead.
- Do not throw. Every failure is an `OmmError` value: an operation that
  returns a session returns `(SessionResult, OmmError)`, one that returns a
  scalar returns `(T, OmmError)`, and one with a single outcome uses
  `TryX (out T)`. A lookup that can simply miss returns `null`, as the
  `Section` indexer does.
- Keep conditionals to short arms. An if/else that assigns a merged value
  stays a statement rather than becoming a nested conditional expression.
- Preserve the on-disk format exactly. `Section` decides the section order
  and the heading text that `SessionDocument` writes, so a change to name
  matching alters existing files.

## Special file standards

- `Section.cs` backs its storage with lazily initialized fields, so a
  mutation reached through a property that *copies* the struct is discarded.
  `SessionDocument.Sections` is therefore a `ref` property. Keep it that
  way; a normal property silently loses the first section added to an empty
  session.
- `x.csproj` carries `AssemblyName` and `RootNamespace`; both must stay
  `Omm` because consumers reference the assembly by that name.
- `.editorconfig` contains library-specific analyzer suppressions; keep them
  narrowly scoped so broad exclusions do not hide unrelated diagnostics.

## Common tasks

- Minimum project build: `dotnet build src/Omm/x.csproj --no-restore`.
- Release build: `dotnet build src/Omm/x.csproj -c Release`.
- Locate the produced assembly: `dotnet build src/Omm/x.csproj -c Release
  -v n` prints the output path under the artifacts directory configured in
  `Directory.Build.props`.
- Full library test suite: `dotnet test test/Omm/x.csproj --no-restore`.
- Analyzer and formatting check: `dotnet format Omm.slnx
  --verify-no-changes --no-restore`.
