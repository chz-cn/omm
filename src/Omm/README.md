# Omm Library

This folder contains the `Omm` library source. It stores agent memory as
Markdown slice files in a repository directory and provides atomic writes,
locks, slice metadata parsing, and links. For tasks and formats, start
with the [usage guide](../../doc/en/guide/usage.md); every public type is
listed in the [API reference](../../doc/en/api/index.md).

## Layout

Each folder matches its namespace:

- `Storage/` — `Repository`, `Atomic`, and `Link`.
- `Slices/` — slice value types, append styles, timestamps, and
  `Result.cs` with the public error enums and result structs.
- `Format/` — slice front matter parsing and layout types.
- `Configuration/` — `ConfigFile` path resolution and default append
  loading.
- `Paths/` — `PathRules`.
- `Yaml/` — low-level incremental parser protocol types.

See the [directory map](../../doc/en/guide/directory-map.md) for the full
repository layout.

## Local constraints

- **No throws for expected failures.** `src/` does not throw; I/O
  boundary catches map failures to error enums. Entry points validate
  paths before calling file-system APIs instead of catching argument
  exceptions.
- **Enums.** Every public enum, including error, value, and parser-state
  enums, uses `: sbyte` with explicit member values and leaves `0`
  unused. Error enums start at `None = 1`. They live in
  `Slices/Result.cs`, except `GenerateLinkError` and `ReadMapError`,
  which live in `Storage/Link.cs`. Helper types used only in one file
  use `file` scope.
- **Tuple failures.** In `(Value, Error)` returns, the error wins. When
  it is not `None`, the value slot is `null!` for references or `default`
  for values. Exhaustive switches end with an arm returning
  `(EnumType)(-1)`.
- **Value model separate from I/O.** `SliceMeta` and `ArchivedSliceMeta`
  format front matter into caller buffers; they do not take handles.
- **Caller-provided buffers.** `Atomic` allocates no scratch buffers;
  `TryCopyRange` takes a caller `Span<byte>`. `Repository` allocates one
  64 KiB heap buffer per file operation instead of putting it on the
  stack.
- **Size limits.** Ordinary slice reads and writes reject files over
  2 MiB with `FileTooLarge`; `ReadSliceMetaLarge` and
  `SliceFrontMatter.ReadLargeFileLayout` are the large-file paths. Slice
  files over `uint.MaxValue` bytes (about 4 GiB) still fail with
  `FileTooLarge` on every slice path. `omm.map` is streamed with 64-bit
  offsets and has no size limit. Config files of 2 MiB or more return
  `ConfigTooLarge`.
- **Atomic writes and locks.** `Repository.TryOpen` creates the root,
  `lock/`, and `tmp/` folders. `Atomic` and its lock and temp helpers
  never create directories. Lock files under `lock/{uuid}` are kept after
  use. Writes go to `tmp/{new uuid}`, flush, then `Atomic.Commit` moves
  the file. `CreateSlice` commits without overwrite and does not lock;
  `Append` and `Archive` lock and commit with overwrite.
- **Code style.** Follow the [C# format rules](../../doc/format/csharp.md)
  and [C# practices](../../doc/practice/csharp/errors-and-equality.md).
  Analyzer overrides live in the root `.editorconfig` and in
  `src/Omm/.editorconfig` and `src/Omm/Storage/.editorconfig`.
