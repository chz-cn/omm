# Front matter

English | [中文](../../zh/api/front-matter.md)

Namespace: `Omm.Format`.

## SliceFrontMatterFields

`readonly struct` holding parsed front matter fields. Construct it with
an object initializer; `Identity` and `Created` are required, so the
compiler requires both. A default value fails `Validate` with
`FrontMatterMissing`.

- `const int MaxIdentityLength = 64` — maximum identity length in bytes
  (identity is ASCII, so this equals 64 characters).
- `required string Identity { get; init; }` — the slice owner.
- `required DateTime Created { get; init; }` — the UTC creation time.
- `SliceAppend Append { get; init; }` — the append style; `default` (0)
  means absent.
- `DateTime Archived { get; init; }` — the UTC archive time; `default`
  means absent.
- `(SliceStyle Style, ReadSliceError Error) Validate ()` — checks the
  fields in this order: empty or null `Identity` returns
  `(default, FrontMatterMissing)`; `Archived != default` together with
  any non-default `Append` returns `(default, ArchivedAppendPresent)`;
  a non-default `Append` that `IsDefined` rejects returns
  `(default, AppendInvalid)`; an invalid `Identity` returns
  `(default, IdentityInvalid)`. Otherwise returns the style (`Archived`
  when `Archived` is set, `Append` when `Append` is defined, `Default`
  otherwise) with `ReadSliceError.None`. It does not check `Created`.
- `static bool IsValidIdentity (string identity)` — true for a non-null,
  non-empty string of at most 64 characters using only lowercase ASCII
  `a-z`, `-`, and `.`, excluding `.` alone and any `..`.
- `static bool IsValidIdentity (ReadOnlySpan<byte> identity)` — the same
  rule over bytes: non-empty, at most 64 bytes, each byte `a-z`, `-`, or
  `.`, not a single `.`, and no two consecutive dots.

## SliceFrontMatterLines

`readonly struct` holding the source line ranges of the standard front
matter fields. Each `required` property is `{ get; init; }`. A range
covers the field's whole line including its trailing newline. An absent
field keeps the default empty range (`Start` and `End` are 0).

- `required LineRange Identity { get; init; }`
- `required LineRange Created { get; init; }`
- `required LineRange Append { get; init; }`
- `required LineRange Archived { get; init; }`

## SliceFrontMatterLayout

`readonly struct` describing parsed front matter, its field ranges, and
where the body starts.

- `const int PreservedRangeCapacity = 5` — maximum number of preserved
  ranges `CollectPreservedRanges` can produce, and the minimum
  destination length it accepts.
- `SliceFrontMatterLayout (uint body_start, uint content_end)` — success
  layout with `Error = ReadSliceError.None`. Set the required `Fields`
  and `Lines` properties with an object initializer.
- `SliceFrontMatterLayout (ReadSliceError error)` — failure layout with
  `Error = error`, zero offsets, and default `Fields` and `Lines`; it
  does not require an object initializer.
- `readonly uint BodyStart` — the byte offset immediately after the
  closing fence's three dashes. When the closing fence ends with a
  newline, this offset is that newline's position, so the copied body
  region starts with the newline; at end of file it equals the file
  length.
- `readonly uint ContentEnd` — the byte offset where the closing fence
  line begins (the end of the last front matter content line).
- `required SliceFrontMatterFields Fields { get; init; }` — parsed
  fields.
- `required SliceFrontMatterLines Lines { get; init; }` — field line
  ranges.
- `readonly ReadSliceError Error` — the parse outcome; fields and lines
  are meaningful only when it is `None`.
- `int CollectPreservedRanges (Span<LineRange> destination)` — returns
  `0` when `destination.Length < PreservedRangeCapacity`. Otherwise
  takes the non-empty standard field line ranges, sorts them by start,
  and writes the gaps from offset 4 (after the opening `---\n`) up to
  `ContentEnd` into `destination`. The gaps are the front matter content
  outside standard field lines in source order (unparsed fields and
  blank lines between them). Returns the number of ranges written, which
  can be `0` when there is no content outside the standard fields.

## SliceFrontMatter

`static partial class` that reads slice front matter from an open file
handle. The handle must be valid; these methods do not catch
`RandomAccess` I/O exceptions.

- `static SliceFrontMatterLayout ReadFileLayout (SafeFileHandle handle)`
  — reads with a 4 KiB stack buffer.
- `static SliceFrontMatterLayout ReadFileLayout (SafeFileHandle handle,
  Span<byte> buffer)` — same, using the caller-provided scratch buffer
  (must be non-empty for progress). Checks the file length first:
  length 0 returns a layout with `FrontMatterMissing`; length over 2 MiB
  returns `FileTooLarge`; length over `uint.MaxValue` returns
  `FileTooLarge`. Otherwise reads sequentially from offset 0 until the
  parser reaches a result or end of file, then finishes parsing. Front
  matter errors are reported in `layout.Error`.
- `static SliceFrontMatterLayout ReadLargeFileLayout (
  SafeFileHandle handle)` and
  `static SliceFrontMatterLayout ReadLargeFileLayout (
  SafeFileHandle handle, Span<byte> buffer)` — same without the 2 MiB
  limit; length over `uint.MaxValue` still returns `FileTooLarge`.
