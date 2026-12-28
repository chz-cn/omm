# API reference

This page lists every public type and member in the `Omm` assembly, grouped
by namespace. For complete tasks and file formats, see [usage](usage.md);
for a tutorial, see [getting started](guide/start.md).

## Conventions

- Error enums are `: sbyte`, start at `None = 1`, and leave `0` unused so
  `default` means "not set".
- Expected failures are returned, not thrown. Tuple returns carry the error
  in the second slot; use the value slot only when the error is `None`.
  Failure slots hold `null!` for references and `default` for values.
- Switch on every known enum member and let the default arm return
  `(ErrorType)(-1)` for unknown values.
- Buffer formatters return the number of bytes written, or `0` on failure.

## Omm.Storage

### Repository

`readonly struct` representing an opened repository directory. Obtain one
with `TryOpen`; `default(Repository)` is not usable.

- `string Root { get; }` — absolute path of the repository root.
- `static (Repository Repository, OpenRepositoryError Error) TryOpen (
  string path)` — validates `path`, then creates the root, `lock/`, and
  `tmp/` directories. A directory that already exists is accepted. Returns
  `InvalidPath` for unusable or unsupported paths and `IoFailure` when
  directory creation fails.
- `CreateSliceResult CreateSlice (string identity)` — creates a plain
  slice. The identity must be valid and must exist under `identities/`.
  Generates a new id and writes `src/<2>/<34>.md` with `identity` and
  `created` in the front matter. Fails with `IdentityInvalid`,
  `IdentitiesMissing`, `IdentityNotDefined`, `SliceAlreadyExists`,
  `TempDirectoryNotFound`, or `IoFailure`. The returned `Path` is the slice
  file path. Does not read configuration and does not lock.
- `CreateSliceResult CreateSliceAppend (string identity)` — reads the
  configured default append style from `ConfigFile.TryLoadDefaultAppend`.
  A defined style behaves like the explicit overload; a missing style
  behaves like `CreateSlice (identity)`. Config errors are returned as
  `CreateSliceError`.
- `CreateSliceResult CreateSliceAppend (string identity,
  SliceAppend append)` — creates an append-mode slice with `append` in the
  front matter. An undefined value, including `default(SliceAppend)`,
  returns `AppendInvalid`. Does not read configuration. The returned
  `Path` is `null`.
- `ReadSliceResult ReadSliceMeta (SliceId id)` — reads metadata from the
  file header without a lock. Rejects an invalid id with `InvalidUuid` and
  a missing file with `SliceNotFound`. Parses and validates the front
  matter, checks that the identity is still defined under `identities/`,
  and returns the active `Meta` or the archived `ArchivedMeta`. Files over
  2 MB return `FileTooLarge`; an empty file returns `FrontMatterMissing`.
- `ReadSliceResult ReadSliceMetaLarge (SliceId id)` — same as
  `ReadSliceMeta` without the 2 MB limit. Files beyond the `uint` offset
  range (about 4 GB) still return `FileTooLarge`.
- `AppendSliceError Append (SliceId id, string identity,
  ReadOnlySpan<byte> content)` — appends `content` to an append-mode slice.
  Rejects an invalid id (`InvalidUuid`) or identity syntax
  (`IdentityInvalid`), takes the per-slice lock, and returns
  `LockTimeout`, `LockDirectoryNotFound`, or `IoFailure` on lock failure.
  Reads the front matter (normal 2 MB limit), checks that `identity`
  exists and matches the front matter (`IdentitiesMissing`,
  `IdentityNotDefined`, `IdentityMismatch`), and checks the style
  (`SliceArchived`, `NotAppendMode`). Writes `\n\n`, `content`, and the
  style suffix into a temporary file, flushes it, and commits with
  overwrite. Raw bytes are written unchanged.
- `ArchiveSliceError Archive (SliceId id)` — archives an active slice.
  Rejects an invalid id (`InvalidUuid`), takes the lock, reads the front
  matter, validates the fields and identity, and returns
  `SliceAlreadyArchived` for an archived slice. Rewrites the header with
  `identity`, `created`, and `archived` plus preserved unknown front matter
  lines, drops `append`, and copies the body bytes unchanged. Commits with
  overwrite.
- `override string ToString ()` — returns `Root`.

### Atomic

`readonly struct` for atomic file operations on one target path. Create
one with `TryCreate`; it allocates no buffers and creates no directories.
Handle parameters in the static primitives must be valid open handles.

- `static (Atomic Atomic, AtomicCreateError Error) TryCreate (
  string path)` — validates `path` with `PathRules.IsUsablePath`. Returns
  `InvalidPath` when unusable. Does not touch the file system.
- `(SafeFileHandle Handler, AtomicOpenError Error) TryOpen ()` — opens
  the target with read access and `FileShare.Read`. Returns `NotFound` for
  a missing file or directory and `IoFailure` for other errors.
- `static (SafeFileHandle Handle, LockError Error) TryLock (
  string lock_path)` — tries once to open the lock file with
  `OpenOrCreate` and `FileShare.None`. The lock file persists after the
  handle is closed. Returns `InvalidPath` for an unusable path,
  `LockDirectoryNotFound` when the directory is missing, `Busy` when
  another handle holds the file, or `IoFailure`.
- `static (SafeFileHandle Handle, LockError Error) Lock (
  string lock_path)` — calls `TryLock`; while the result is `Busy`, waits
  10, 20, and 40 ms and retries up to three times. Returns the last
  result.
- `static (SafeFileHandle Handle, TempError Error) CreateTemp (
  string temp_path)` — creates a new file with `CreateNew`, write access,
  and `FileShare.None`. Returns `InvalidPath`, `TempDirectoryNotFound`, or
  `IoFailure` (including when the file already exists).
- `CommitError Commit (string temp_path, bool overwrite)` — moves
  `temp_path` onto the target with `File.Move`. Returns `InvalidPath` for
  an unusable temporary path, `AlreadyExists` when `overwrite` is false
  and the target exists, or `IoFailure`.
- `static uint TryGetLength (SafeFileHandle handle)` — returns the file
  length as `uint`, or `0` when the length is negative, unknown, or at
  least `uint.MaxValue`.
- `static bool TryWrite (SafeFileHandle handle, ReadOnlySpan<byte> data,
  ref uint position)` — writes `data` at `position` and advances
  `position`. Returns false when `data` would overflow the `uint` range.
- `static bool TryCopyRange (SafeFileHandle source, uint start,
  uint length, SafeFileHandle destination, Span<byte> buffer,
  ref uint position)` — copies `length` bytes starting at `start` from
  `source` to `destination` at `position`, using the caller-provided
  `buffer`, and advances `position`. Returns true for a zero length or
  when the full range is copied; false on `uint` overflow or a short read.

### Link

`static class` that builds slice links and reads `omm.map` files.

- `static (string Link, GenerateLinkError Error) Generate (
  string? repository_id, SliceId id)` — returns
  `omm://{repository_id}/s/{uuid}` with no newline. A repository id is 1
  to 50 characters of lowercase ASCII letters, `-`, `.`, and `:`. Returns
  `(null!, RepositoryIdInvalid)` or `(null!, InvalidUuid)`.
- `static (FrozenDictionary<string, string> Entries, ReadMapError Error)
  ReadMap (string root)` — reads `<root>/omm.map`. Entries use an ordinal
  comparer. Lines are `repository_id` + one space + map info; blank lines
  are ignored and the final line may omit its newline. A map info keeps
  spaces after the first separator. Returns `RepositoryNotFound` for an
  unusable or missing root, `MapNotFound` for a missing map file,
  `MapMalformed` for a BOM, `\r`, invalid UTF-8, a trailing space, or a
  malformed line, `RepositoryIdInvalid`, or `DuplicateRepositoryId`.
  `IoFailure` covers a root that exists as a file and other I/O errors.
- `static (string MapInfo, ReadMapError Error) GetMapInfo (
  string root, string? repository_id)` — validates `repository_id`
  (`RepositoryIdInvalid`), reads the map, and returns the entry for the
  id or `(null!, RepositoryIdNotFound)` when absent. Map errors pass
  through.

### GenerateLinkError

`None = 1` (link generated), `RepositoryIdInvalid = 2`, `InvalidUuid = 3`.

### ReadMapError

`None = 1`, `RepositoryNotFound = 2`, `MapNotFound = 3`,
`MapMalformed = 4`, `RepositoryIdInvalid = 5`, `DuplicateRepositoryId = 6`,
`RepositoryIdNotFound = 7`, `IoFailure = 8`.

## Omm.Slices

### SliceId

`readonly struct` holding a 128-bit version-4 UUID and implementing
`IEquatable<SliceId>`. Equality is by value; no equality operators are
defined.

- `SliceId (ulong high, ulong low)` — stores the two 64-bit halves
  without validating them.
- `bool IsValid { get; }` — true when the version bits are 4 and the
  variant bits are 10xx.
- `static SliceId New ()` — generates a random valid version-4 id.
- `static SliceId TryParse (ReadOnlySpan<byte> text)` — parses exactly 36
  lowercase hyphenated characters (`0-9`, `a-f`) and requires a valid
  version and variant. Returns `default` on failure.
- `static SliceId TryFromPath (ReadOnlySpan<char> path)` — extracts an id
  from a path shaped `.../src/<2 hex>/<remaining 34>.md`. Returns
  `default` when the shape or id is invalid.
- `bool TryFormat (Span<char> destination)` — writes 36 lowercase
  hyphenated characters and returns true, or false when the buffer is
  shorter than 36.
- `bool Equals (SliceId other)`, `bool Equals (object? obj)`,
  `int GetHashCode ()` — value equality and hash code.
- `override string ToString ()` — returns the 36-character UUID text.

### SliceMeta

`readonly struct` describing an active slice, optionally in append mode.
Implements `IEquatable<SliceMeta>`.

- `SliceMeta (SliceId id, string identity, DateTime created,
  SliceAppend append)` — stores the values without validation.
- `SliceId Id { get; }`, `string Identity { get; }`,
  `DateTime Created { get; }`, `SliceAppend Append { get; }`.
- `int TryFormatTo (Span<byte> destination)` — writes the opening fence
  and standard lines: `---\nidentity: ...\ncreated: ...\n` and, when
  `Append` is not `default`, `append: ...\n`. Does not write the closing
  fence or body. Returns the bytes written, or `0` when the buffer is too
  small, `Created` is default, or `Append` is undefined.
- `bool Equals (SliceMeta other)`, `bool Equals (object? obj)`,
  `int GetHashCode ()` — compare all four fields; identity uses ordinal
  comparison.

### ArchivedSliceMeta

`readonly struct` describing an archived slice. Implements
`IEquatable<ArchivedSliceMeta>`.

- `ArchivedSliceMeta (SliceId id, string identity, DateTime created,
  DateTime archived)` — stores the values without validation.
- `SliceId Id { get; }`, `string Identity { get; }`,
  `DateTime Created { get; }`, `DateTime Archived { get; }`.
- `int TryFormatTo (Span<byte> destination)` — writes `---\n`,
  `identity: ...`, `created: ...`, and `archived: ...` lines. Returns the
  bytes written, or `0` when the buffer is too small or a timestamp is
  default.
- `bool Equals (ArchivedSliceMeta other)`, `bool Equals (object? obj)`,
  `int GetHashCode ()` — compare all four fields; identity uses ordinal
  comparison.

### SliceAppend

Append style with values `None = 1` (no marker), `Divider = 2`
(horizontal rule), and `Timestamp = 3` (UTC quote line plus rule).

### SliceAppendText

`static class` that formats and parses append style names and suffixes.

- `const int MaxLength = 9` — maximum byte length of a style name.
- `const int MaxSuffixLength = 29` — maximum suffix length
  (`4 + Timestamp.Size + 5`).
- `static ReadOnlySpan<byte> Separator` — the `"\n\n"` bytes written
  before appended content.
- `static bool IsDefined (SliceAppend append)` — true for `None`,
  `Divider`, and `Timestamp`.
- `static SliceAppend TryParse (ReadOnlySpan<byte> text)` — accepts
  exactly `None`, `divider`, or `timestamp`; returns `default` otherwise.
- `static int TryFormatTo (SliceAppend append, Span<byte> destination)` —
  writes the style name and returns its length, or `0` for an undefined
  value or a short buffer.
- `static int TryFormatSuffix (SliceAppend append, DateTime timestamp,
  Span<byte> destination)` — writes the suffix and returns its length.
  `None` writes nothing and returns `0`; `Divider` writes `\n\n---`;
  `Timestamp` writes `\n\n> <time>\n\n---` and requires
  `MaxSuffixLength` bytes. Returns `0` on a short buffer, an invalid
  timestamp, or an undefined style.

### SliceStyle

Slice classification with values `Default = 1` (plain slice),
`Append = 2` (accepts appends), and `Archived = 3` (read-only).

### Timestamp

`static class` that converts UTC times to and from the fixed 20-byte
`YYYY-MM-DDTHH:MM:SSZ` text.

- `const uint TTL = 200` — cached clock lifetime in milliseconds.
- `const int Size = 20` — formatted timestamp byte length.
- `static DateTime Now ()` — returns the current UTC time truncated to
  whole seconds, reusing a value cached for up to `TTL` ms.
- `static void Format (DateTime time, scoped ref byte start)` — writes
  the 20 timestamp bytes starting at the referenced byte. The caller
  provides at least `Size` writable bytes.
- `static int TryFormatTo (DateTime value, Span<byte> destination)` —
  returns `Size` after writing, or `0` when `value` is default or
  `destination` is shorter than `Size`.
- `static DateTime TryParse (ReadOnlySpan<byte> text)` — parses exactly
  `Size` bytes with valid separators and a valid calendar date and time.
  Returns `default` for invalid text, year `0000`, or
  `0001-01-01T00:00:00Z`. The result kind is `DateTimeKind.Utc`.

### CreateSliceResult

`readonly struct` holding the outcome of `CreateSlice` or
`CreateSliceAppend`.

- `CreateSliceResult (SliceMeta meta, string? path)` — success; `Error`
  is `CreateSliceError.None`.
- `CreateSliceResult (CreateSliceError error)` — failure; `Meta` is
  default and `Path` is `null`.
- `SliceMeta Meta { get; }`, `string? Path { get; }`,
  `CreateSliceError Error { get; }`.

### ReadSliceResult

`readonly struct` holding the outcome of `ReadSliceMeta` or
`ReadSliceMetaLarge`.

- `ReadSliceResult (SliceMeta meta)` — active slice success; `IsArchived`
  is false and `Error` is `ReadSliceError.None`.
- `ReadSliceResult (ArchivedSliceMeta archived_meta)` — archived slice
  success; `IsArchived` is true and `Error` is `ReadSliceError.None`.
- `ReadSliceResult (ReadSliceError error)` — failure; both metadata slots
  are default and `IsArchived` is false.
- `SliceMeta Meta { get; }`, `ArchivedSliceMeta ArchivedMeta { get; }`,
  `ReadSliceError Error { get; }`, `bool IsArchived { get; }`.

### OpenRepositoryError

`None = 1`, `InvalidPath = 2` (path not usable), `IoFailure = 3`.

### CreateSliceError

`None = 1`, `RepositoryNotFound = 2`, `IdentitiesMissing = 3`,
`IdentityInvalid = 4`, `IdentityNotDefined = 5`, `AppendInvalid = 6`,
`SliceAlreadyExists = 7`, `ConfigMalformed = 8`, `IoFailure = 9`,
`ConfigPathInvalid = 10`, `ConfigTooLarge = 11`,
`TempDirectoryNotFound = 12`.

### ReadSliceError

`None = 1`, `RepositoryNotFound = 2`, `InvalidUuid = 3`,
`SliceNotFound = 4`, `IdentitiesMissing = 5`, `FrontMatterMissing = 6`,
`IdentityInvalid = 7`, `IdentityNotDefined = 8`, `TimestampInvalid = 9`,
`FrontMatterMalformed = 10`, `DuplicateField = 11`, `ArchivedEmpty = 12`,
`AppendInvalid = 13`, `ArchivedAppendPresent = 14`, `IoFailure = 15`,
`FileTooLarge = 16`.

### AppendSliceError

`None = 1`, `RepositoryNotFound = 2`, `InvalidUuid = 3`,
`SliceNotFound = 4`, `IdentitiesMissing = 5`, `FrontMatterMissing = 6`,
`IdentityInvalid = 7`, `IdentityNotDefined = 8`, `IdentityMismatch = 9`,
`TimestampInvalid = 10`, `FrontMatterMalformed = 11`,
`DuplicateField = 12`, `ArchivedEmpty = 13`, `AppendInvalid = 14`,
`ArchivedAppendPresent = 15`, `SliceArchived = 16`, `NotAppendMode = 17`,
`LockTimeout = 18`, `IoFailure = 19`, `FileTooLarge = 20`,
`LockDirectoryNotFound = 21`, `TempDirectoryNotFound = 22`.

### ArchiveSliceError

`None = 1`, `RepositoryNotFound = 2`, `InvalidUuid = 3`,
`SliceNotFound = 4`, `IdentitiesMissing = 5`, `FrontMatterMissing = 6`,
`IdentityInvalid = 7`, `IdentityNotDefined = 8`, `TimestampInvalid = 9`,
`FrontMatterMalformed = 10`, `DuplicateField = 11`, `ArchivedEmpty = 12`,
`AppendInvalid = 13`, `ArchivedAppendPresent = 14`,
`SliceAlreadyArchived = 15`, `LockTimeout = 16`, `IoFailure = 17`,
`FileTooLarge = 18`, `LockDirectoryNotFound = 19`,
`TempDirectoryNotFound = 20`.

### AtomicCreateError

`None = 1`, `InvalidPath = 2`.

### AtomicOpenError

`None = 1`, `NotFound = 2`, `IoFailure = 3`.

### LockError

`None = 1`, `Busy = 2`, `LockDirectoryNotFound = 3`, `IoFailure = 4`,
`InvalidPath = 5`.

### TempError

`None = 1`, `TempDirectoryNotFound = 2`, `IoFailure = 3`,
`InvalidPath = 4`.

### CommitError

`None = 1`, `AlreadyExists = 2`, `IoFailure = 3`, `InvalidPath = 4`.

## Omm.Format

### SliceFrontMatterFields

`readonly struct` holding parsed front matter fields.

- `const int MaxIdentityLength = 64`.
- `required string Identity { get; init; }`,
  `required DateTime Created { get; init; }`, `SliceAppend Append {
  get; init; }`, `DateTime Archived { get; init; }` — `Append` and
  `Archived` use `default` when absent.
- `(SliceStyle Style, ReadSliceError Error) Validate ()` — checks the
  fields and classifies the slice. Returns `(default, FrontMatterMissing)`
  for an empty identity, `ArchivedAppendPresent` when both fields are
  present, `AppendInvalid` for an undefined non-default append,
  `IdentityInvalid` for a bad identity, otherwise the style
  (`Archived`, `Append`, or `Default`) with `ReadSliceError.None`.
- `static bool IsValidIdentity (string identity)` — true for 1 to 64
  characters of `a-z`, `-`, `.`, excluding `.` and any `..`.
- `static bool IsValidIdentity (ReadOnlySpan<byte> identity)` — the same
  check on UTF-8 bytes.

### SliceFrontMatterLines

`readonly struct` holding the source line ranges of the standard fields:
`required LineRange Identity`, `Created`, `Append`, and `Archived` (all
`{ get; init; }`). Absent fields have an empty range.

### SliceFrontMatterLayout

`readonly struct` describing parsed front matter and where the body
starts.

- `const int PreservedRangeCapacity = 5`.
- `SliceFrontMatterLayout (uint body_start, uint content_end)` — success
  layout; set `Fields` and `Lines` with an object initializer.
- `SliceFrontMatterLayout (ReadSliceError error)` — failure layout;
  `Fields` and `Lines` stay default.
- `uint BodyStart`, `uint ContentEnd`, `ReadSliceError Error` — byte
  offsets of the body start and the end of the front matter content, and
  the parse outcome.
- `required SliceFrontMatterFields Fields { get; init; }`,
  `required SliceFrontMatterLines Lines { get; init; }`.
- `int CollectPreservedRanges (Span<LineRange> destination)` — writes the
  front matter ranges outside the standard fields into `destination` and
  returns the range count. Returns `0` when the destination is shorter
  than `PreservedRangeCapacity`.

### SliceFrontMatter

`static partial class` that reads slice front matter from open files.

- `static SliceFrontMatterLayout ReadFileLayout (SafeFileHandle handle)`
  — reads with a stack buffer. A zero-length file returns
  `FrontMatterMissing`; files over 2 MB or beyond the `uint` offset range
  return `FileTooLarge`. Parse errors are reported in `layout.Error`.
- `static SliceFrontMatterLayout ReadFileLayout (SafeFileHandle handle,
  Span<byte> buffer)` — same, using the caller-provided scratch buffer.
- `static SliceFrontMatterLayout ReadLargeFileLayout (
  SafeFileHandle handle)` and
  `ReadLargeFileLayout (SafeFileHandle handle, Span<byte> buffer)` — same
  without the 2 MB limit; files beyond the `uint` offset range still fail.

## Omm.Configuration

### ConfigFile

`static class` that resolves the configuration path and loads the default
append style.

- `static (SliceAppend Append, CreateSliceError Error)
  TryLoadDefaultAppend ()` — reads the file at `GetConfigPath ()` and
  returns the configured style. A missing file or directory returns
  `(default, None)`. Only the `append` key is used; unknown keys are
  ignored; `append` accepts `None`, `divider`, or `timestamp`. Returns
  `ConfigMalformed` for malformed YAML, a duplicate `append` key, invalid
  UTF-8, a `\r`, or a bad value, `ConfigTooLarge` for files of 2 MB or
  more, `ConfigPathInvalid` for an unusable path, and `IoFailure` for
  other I/O errors.
- `static string GetConfigPath ()` — returns `OMM_CONFIG` when it is
  non-empty, otherwise `<profile>/.config/omm/config.yml`. The profile
  comes from `HOME`, then `USERPROFILE`, then the user profile folder.

## Omm.Paths

### PathRules

`static class` for path validation and normalization.

- `static string? TryGetFullPath (string path)` — returns the absolute
  path, or `null` when the path is unusable, cannot be resolved, or is too
  long. On Windows the full path must be at most 32767 characters and each
  component at most 255 characters; on other systems the UTF-8 byte length
  must stay below 4096 and each component at most 255 bytes.
- `static bool IsUsablePath (string path)` — true when the path is not
  blank and contains no invalid path characters.

## Omm.Yaml

Low-level incremental parser protocol types used by `Omm.Format` and
`Omm.Configuration`. They are public for building other byte-level
parsers; normal callers do not need them.

### LineRange

`readonly struct` for a half-open byte range.

- `LineRange (uint start, uint end)` — inclusive `start`, exclusive `end`.
- `uint Start { get; }`, `uint End { get; }`, `bool IsEmpty { get; }`.

### LineTracker

`struct` that tracks byte position and line starts while reading.

- `uint Position { get; }` — bytes consumed so far.
- `uint LineStart { get; }` — byte offset where the current line begins.
- `void Advance ()` — increments `Position` by one.
- `void StartNewLine ()` — marks the next consumed byte as a line start.
- `void BeginLine ()` — sets `LineStart` to `Position` when a new line is
  pending.
- `LineRange LineRange (uint end_exclusive)` — returns the range from
  `LineStart` to `end_exclusive`.

### Utf8FeedStatus

Decoder state values: `Ascii = 0` (single-byte character), `Codepoint = 1`
(completed multi-byte code point), `NeedMore = 2` (incomplete sequence),
`Invalid = 3` (invalid byte).

### Utf8Decoder

`struct` that decodes UTF-8 bytes strictly into code points.

- `bool IsPending { get; }` — true while a multi-byte sequence is
  incomplete.
- `static bool IsInvalidLead (byte value)` — true for bytes `0x80` to
  `0xC1` and `0xF5` to `0xFF`.
- `Utf8FeedStatus Feed (byte value, out int codepoint)` — consumes one
  byte; sets `codepoint` when a character completes and returns the new
  state. Rejects overlong forms, surrogates, and out-of-range values.

### KeyFeedOutcome

Key parser state values: `Continue = 0`, `Complete = 1` (key ends at a
colon), `BlankLine = 2`, `Malformed = 3`.

### KeyParser

`ref struct` that incrementally parses a YAML key up to its mapping colon.

- `KeyParser (Span<byte> capture)` — captures ASCII key bytes into
  `capture`.
- `uint KeyLength { get; }` — number of key units parsed so far.
- `void Reset ()` — resets for the next key.
- `KeyFeedOutcome Feed (int unit)` — consumes one character unit and
  returns the parser state.
- `bool TryGetKey (out ReadOnlySpan<byte> key)` — returns the captured
  key, or false when it is unavailable (empty, non-ASCII, or too long).

### ValueParser

`ref struct` that incrementally captures a YAML scalar value.

- `ValueParser (Span<byte> capture)` — captures ASCII value bytes into
  `capture`.
- `bool IsOverflowed { get; }` — true when the value exceeded the buffer
  or contained a non-ASCII unit.
- `ReadOnlySpan<byte> Value { get; }` — the captured bytes so far.
- `void Reset ()` — resets for the next value.
- `bool Feed (int unit)` — consumes one character unit; returns true when
  a newline ends the value. Leading and trailing spaces are trimmed.
