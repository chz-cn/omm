# Slices

English | [中文](../../zh/api/slices.md)

Namespace: `Omm.Slices`.

## SliceId

`readonly struct` holding a 128-bit version-4 UUID and implementing
`IEquatable<SliceId>`. Equality is by value; no equality operators are
defined.

- `SliceId (ulong high, ulong low)` — stores the two 64-bit halves
  without validating version or variant bits.
- `bool IsValid { get; }` — true when the version nibble is 4 and the
  variant bits are `10xx`.
- `static SliceId New ()` — generates a random valid version-4 id.
- `static SliceId TryParse (ReadOnlySpan<byte> text)` — parses exactly
  36 bytes of lowercase hyphenated UUID text: hyphens at offsets 8, 13,
  18, and 23, hex digits `0-9` and `a-f` elsewhere (uppercase is
  rejected), and valid version and variant bits. Returns `default` on
  failure.
- `static SliceId TryFromPath (ReadOnlySpan<char> path)` — extracts an
  id from a path shaped `.../src/<bucket>/<name>.md`. The folder
  containing `bucket` must be named `src`; `bucket` must be two lowercase
  hex digits; `name` must be 37 characters ending in `.md` with lowercase
  hex digits in its first two positions. The reconstructed UUID must also
  pass `TryParse` (hyphens, lowercase hex, version, and variant). Returns
  `default` when the path shape or id is invalid; the path need not
  exist.
- `bool TryFormat (Span<char> destination)` — writes the 36 lowercase
  hyphenated characters and returns true, or returns false when
  `destination.Length < 36`. Does not check `IsValid` and writes nothing
  on false.
- `bool Equals (SliceId other)`, `bool Equals (object? obj)`,
  `int GetHashCode ()` — value equality and hash code.
- `override string ToString ()` — returns the 36-character hyphenated
  UUID text.

## SliceMeta

`readonly struct` describing an active slice, optionally in append mode.
Implements `IEquatable<SliceMeta>`.

- `SliceMeta (SliceId id, string identity, DateTime created,
  SliceAppend append)` — stores the values without validation.
- `SliceId Id { get; }`, `string Identity { get; }`,
  `DateTime Created { get; }`, `SliceAppend Append { get; }`.
- `int TryFormatTo (Span<byte> destination)` — writes the opening fence
  and standard lines: `---\n`, `identity: ...\n`, `created: ...\n`, and,
  when `Append` is not `default`, `append: ...\n`. It does not write the
  closing fence or body and does not validate `Identity` (it is written
  as one byte per character). Returns the bytes written (45 plus the
  identity length, plus 9 and the style name length when `Append` is
  present), or `0` when `Created` is default (ticks 0), `Append` is a
  non-default undefined value, or `destination` is too short.
- `bool Equals (SliceMeta other)`, `bool Equals (object? obj)`,
  `int GetHashCode ()` — compare `Id`, `Identity` (ordinal), `Created`,
  and `Append`.

## ArchivedSliceMeta

`readonly struct` describing an archived slice. Implements
`IEquatable<ArchivedSliceMeta>`.

- `ArchivedSliceMeta (SliceId id, string identity, DateTime created,
  DateTime archived)` — stores the values without validation.
- `SliceId Id { get; }`, `string Identity { get; }`,
  `DateTime Created { get; }`, `DateTime Archived { get; }`.
- `int TryFormatTo (Span<byte> destination)` — writes `---\n`,
  `identity: ...\n`, `created: ...\n`, and `archived: ...\n`. It does
  not write the closing fence or body and does not validate `Identity`.
  Returns the bytes written (76 plus the identity length), or `0` when
  `Created` or `Archived` is default (ticks 0), or `destination` is too
  short.
- `bool Equals (ArchivedSliceMeta other)`, `bool Equals (object? obj)`,
  `int GetHashCode ()` — compare `Id`, `Identity` (ordinal), `Created`,
  and `Archived`.

## SliceStyle

`: sbyte` enum classifying a slice from its front matter. It is not
stored in the file itself; `SliceFrontMatterFields.Validate` derives it.

- `Default = 1` — a plain active slice with no `append` or `archived`
  field. `Append` returns `NotAppendMode`; `Archive` is allowed.
- `Append = 2` — an active slice with an `append` field; it accepts
  `Append` and can be archived.
- `Archived = 3` — a slice with an `archived` field; it is read-only.
  `Append` returns `SliceArchived`; `Archive` returns
  `SliceAlreadyArchived`.

## Timestamp

`static class` that converts between UTC times and the fixed 20-byte
`YYYY-MM-DDTHH:MM:SSZ` text.

- `const uint TTL = 200` — cached clock lifetime in milliseconds.
- `const int Size = 20` — formatted timestamp byte length.
- `static DateTime Now ()` — returns the current UTC time truncated to
  whole seconds (`DateTimeKind.Utc`). Reuses a process-wide cached value
  while `Environment.TickCount64` is less than `TTL` ms ahead of the
  cached sample.
- `static void Format (DateTime time, scoped ref byte start)` — writes
  the 20 timestamp bytes at `start` and the following 19 bytes. Uses the
  date and time fields as given (no time-zone conversion or validation);
  the caller must provide at least `Size` writable bytes.
- `static int TryFormatTo (DateTime value, Span<byte> destination)` —
  writes `value` and returns `Size`, or returns `0` when
  `value.Ticks` is 0 (default) or `destination` is shorter than `Size`.
  Does not convert the value's kind.
- `static DateTime TryParse (ReadOnlySpan<byte> text)` — parses exactly
  20 bytes with digits at the fixed positions, separators `- - T : : Z`,
  month 1 to 12, day valid for the month, hour 0 to 23, minute and second
  0 to 59, and year 1 to 9999. Returns a `DateTimeKind.Utc` value, or
  `default` for any invalid text, year `0000`, an invalid calendar date,
  or `0001-01-01T00:00:00Z` (the instant that equals `default`).

## CreateSliceResult

`readonly struct` holding the outcome of `CreateSlice` or
`CreateSliceAppend`.

- `CreateSliceResult (SliceMeta meta, string? path)` — success;
  `Error` is `CreateSliceError.None`.
- `CreateSliceResult (CreateSliceError error)` — failure; `Meta` is
  default and `Path` is `null`. The constructor does not reject
  `CreateSliceError.None`.
- `SliceMeta Meta { get; }` — metadata of the created slice.
- `string? Path { get; }` — absolute slice path for a plain slice, or
  `null` for an append-mode slice or a failure.
- `CreateSliceError Error { get; }` — the outcome.

## ReadSliceResult

`readonly struct` holding the outcome of `ReadSliceMeta` or
`ReadSliceMetaLarge`.

- `ReadSliceResult (SliceMeta meta)` — active slice success; `Error` is
  `ReadSliceError.None`, `IsArchived` is false, `ArchivedMeta` is
  default.
- `ReadSliceResult (ArchivedSliceMeta archived_meta)` — archived slice
  success; `Error` is `ReadSliceError.None`, `IsArchived` is true, `Meta`
  is default.
- `ReadSliceResult (ReadSliceError error)` — failure; both metadata
  slots are default and `IsArchived` is false. The constructor does not
  reject `ReadSliceError.None`.
- `SliceMeta Meta { get; }` — metadata of an active slice.
- `ArchivedSliceMeta ArchivedMeta { get; }` — metadata of an archived
  slice.
- `ReadSliceError Error { get; }` — the outcome.
- `bool IsArchived { get; }` — true only for an archived-slice success.
