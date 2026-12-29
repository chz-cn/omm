# API reference

English | [中文](../../zh/api/index.md)

This reference covers every public namespace, type, and member in the
`Omm` assembly, split into pages by area. For tasks and file formats,
see [usage](../guide/usage.md); for a tutorial, see
[getting started](../guide/start.md). Shared rules for errors and enums
are in
[errors and equality](../../practice/csharp/errors-and-equality.md).

## Conventions

- Every public enum, including error, value, and parser-state enums, has
  `: sbyte`, declares an explicit value for every member, and leaves `0`
  unused. `default` (0) therefore means "not set".
- Error enums start at `None = 1`. `None` means success; any other value
  means failure.
- Expected failures are returned, not thrown. When a result slot sits
  beside an error enum, the error is authoritative: read the value slot
  only when the error is `None`. On failure a reference slot is `null!`
  and a value or struct slot is `default`.
- Not every fallible helper uses an error enum. `TryParse`-style helpers
  return `default` on failure, formatters return `0`, and probes return
  `false`. Each member entry states its failure value.
- Formatters return the number of bytes written, or `0` on failure. A
  failure can leave the destination partly written; do not use it after
  a `0` return.
- Switch explicitly on every known enum member and end with a `_` arm
  for unknown values. When the method returns that enum type, the `_` arm
  returns `(EnumType)(-1)`; it never returns `default` (0), which means
  "not set".
- Low-level handle APIs (`Atomic` primitives, `SliceFrontMatter`, and
  the final `RandomAccess.FlushToDisk` calls in write flows) assume
  valid open handles and do not catch every OS I/O failure. Exceptions
  from invalid handles or unexpected I/O errors can propagate; the error
  values in this reference describe handled failure cases.

## Pages

Storage:

- [Repository](repository.md) — repository open, slices, append, and
  archive.
- [Atomic](atomic.md) — atomic writes, locks, commits, and their error
  enums.
- [Link](links.md) — link generation and `omm.map` reading.

Slices:

- [Slices](slices.md) — `SliceId`, metadata, style, timestamps, and
  results.
- [Slice append](slice-append.md) — `SliceAppend` and `SliceAppendText`.
- [Slice errors](slice-errors.md) — `OpenRepositoryError`,
  `CreateSliceError`, and `ReadSliceError`.
- [Append and archive errors](append-archive-errors.md) —
  `AppendSliceError` and `ArchiveSliceError`.

Formatting and input:

- [Front matter](front-matter.md) — front matter fields, lines, layout,
  and file parsing.
- [Configuration and paths](configuration-and-paths.md) — `ConfigFile`
  and `PathRules`.
- [YAML](yaml.md) — low-level parser protocol types.
