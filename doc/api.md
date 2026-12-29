# API reference

This page covers every public namespace, type, and member in the `Omm`
assembly, grouped by namespace. For tasks and file formats, see
[usage](usage.md); for a tutorial, see [getting started](guide/start.md).
Shared rules for errors and enums are in
[errors and equality](practice/csharp/errors-and-equality.md).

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
  `false`. Each member below states its failure value.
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
  values below describe handled failure cases.

## Omm.Storage

### Repository

`readonly struct` representing an opened repository directory. It has a
private constructor; obtain an instance with `TryOpen`.
`default(Repository)` is not usable. Methods validate inputs, coordinate
file operations, and return error enums.

- `string Root { get; }` — the resolved absolute path of the repository
  root.
- `static (Repository Repository, OpenRepositoryError Error) TryOpen (
  string path)` — resolves `path` with `PathRules.TryGetFullPath` and
  returns `(default, InvalidPath)` when resolution returns `null`.
  Creates the root, `lock/`, and `tmp/` directories with
  `Directory.CreateDirectory`; existing directories are accepted. A
  `PathTooLongException` or `NotSupportedException` while creating a
  directory returns `InvalidPath`; `IOException`,
  `UnauthorizedAccessException`, or `SecurityException` returns
  `IoFailure` (for example, a root path that names an existing file).
  Directories created before a failure stay on disk. On success returns
  the repository with `Root` set to the resolved path.
- `CreateSliceResult CreateSlice (string identity)` — creates a plain
  slice. Validates `identity` with
  `SliceFrontMatterFields.IsValidIdentity` (`IdentityInvalid`) and looks
  it up under `identities/` (`IdentitiesMissing`, `IdentityNotDefined`,
  `IoFailure`). Generates a new `SliceId`, writes `identity` and
  `created` (no `append`) as front matter, and commits with
  `overwrite: false`. Does not read configuration and takes no lock. Can
  also return `TempDirectoryNotFound`, `SliceAlreadyExists` (commit
  conflict), or `IoFailure` (slice directory creation, target path,
  temporary file creation/write, formatting, or commit failure). On
  success `Meta` is the new metadata and `Path` is the absolute slice
  file path.
- `CreateSliceResult CreateSliceAppend (string identity)` — loads the
  configured default style with `ConfigFile.TryLoadDefaultAppend`.
  Configuration failures are returned as `ConfigMalformed`,
  `ConfigTooLarge`, `ConfigPathInvalid`, or `IoFailure`. When a defined
  style is returned, creates an append-mode slice with that style; when
  no style is configured (missing file or no `append` key), behaves like
  `CreateSlice (identity)` and creates a plain slice.
- `CreateSliceResult CreateSliceAppend (string identity,
  SliceAppend append)` — creates an append-mode slice with `append` in
  the front matter. An undefined value, including `default(SliceAppend)`
  and unknown casts, returns `AppendInvalid`. Does not read
  configuration. Uses the same identity lookup, temporary-file, commit,
  and I/O handling as `CreateSlice`. On success `Meta.Append` is
  `append` and `Path` is `null`.
- `ReadSliceResult ReadSliceMeta (SliceId id)` — reads metadata without
  taking a lock. Rejects `!id.IsValid` with `InvalidUuid`; opens the
  slice file with `Atomic.TryOpen` (`SliceNotFound` when missing,
  `IoFailure` on other open errors); reads and validates the front
  matter with the 2 MiB limit (`FrontMatterMissing`,
  `FrontMatterMalformed`, `DuplicateField`, `IdentityInvalid`,
  `TimestampInvalid`, `AppendInvalid`, `ArchivedEmpty`,
  `ArchivedAppendPresent`, or `FileTooLarge`); checks that the front
  matter identity exists under `identities/` (`IdentitiesMissing`,
  `IdentityNotDefined`, `IoFailure`); and classifies the slice style.
  `IoFailure` covers invalid slice paths, open failures, and identity
  lookup I/O failures. On success `Error` is `None`;
  `IsArchived` is true with `ArchivedMeta` for an archived slice and
  false with `Meta` for a plain or append-mode slice.
- `ReadSliceResult ReadSliceMetaLarge (SliceId id)` — same as
  `ReadSliceMeta` without the 2 MiB limit. Files larger than
  `uint.MaxValue` bytes still return `FileTooLarge`.
- `AppendSliceError Append (SliceId id, string identity,
  ReadOnlySpan<byte> content)` — appends `content` to an append-mode
  slice and returns only an error enum. Rejects `!id.IsValid`
  (`InvalidUuid`) and an invalid `identity` syntax (`IdentityInvalid`).
  Takes the per-slice lock (`LockTimeout`, `LockDirectoryNotFound`,
  `IoFailure`); opens the slice (`SliceNotFound`, `IoFailure`); reads and
  validates the front matter with the 2 MiB limit (front matter errors
  mapped into this enum, including `FileTooLarge` over 2 MiB or
  `uint.MaxValue` bytes); looks up the supplied `identity` under
  `identities/` (`IdentitiesMissing`, `IdentityNotDefined`, `IoFailure`);
  requires it to equal the front matter identity (`IdentityMismatch`);
  and requires style `Append` (`SliceArchived` for archived,
  `NotAppendMode` for plain). The slice's own front matter identity is
  not looked up separately. Writes `\n\n`, `content` unchanged, and the
  suffix for the front matter append style into a temporary file under
  `tmp/` (`TempDirectoryNotFound`, `IoFailure`), flushes it, and commits
  with `overwrite: true`. Other copy, reopen, write, or commit failures
  return `IoFailure`; an exception from the final flush is not caught.
- `ArchiveSliceError Archive (SliceId id)` — archives an active slice
  and returns only an error enum. Rejects `!id.IsValid` (`InvalidUuid`);
  takes the per-slice lock (`LockTimeout`, `LockDirectoryNotFound`,
  `IoFailure`); opens the slice (`SliceNotFound`, `IoFailure`); reads
  and validates the front matter with the 2 MiB limit, checks that the
  front matter identity exists under `identities/`, and returns
  `SliceAlreadyArchived` for an archived slice. Builds
  `ArchivedSliceMeta` with `id`, `identity`, `created`, and the current
  UTC time as `archived`; writes that front matter, the preserved
  non-standard front matter ranges, then `---` and the bytes from
  `BodyStart`, into a temporary file; flushes it and commits with
  `overwrite: true`. Temp directory errors return
  `TempDirectoryNotFound`; other format, write, copy, or commit failures
  return `IoFailure`; an exception from the final flush is not caught.
- `override string ToString ()` — returns `Root`.

`CreateSlice`, `Append`, and `Archive` leave the target slice file
unchanged on failure. Temporary files are deleted for some commit
failures; a failure earlier in the flow can leave a temporary file under
`tmp/`. Lock files stay on disk. The final flush in each write flow is
not wrapped; an exception from `RandomAccess.FlushToDisk` can propagate.

### Atomic

`readonly struct` for atomic file operations on one target path. It has a
private constructor and is obtained with `TryCreate`; it stores the path
without opening a handle, allocates no buffers, and never creates
directories. `default(Atomic)` is not usable.

- `static (Atomic Atomic, AtomicCreateError Error) TryCreate (
  string path)` — checks `PathRules.IsUsablePath (path)`. Returns
  `(default, InvalidPath)` when unusable; otherwise returns a new
  `Atomic` with error `None`. Does not resolve the path, check lengths,
  or touch the file system.
- `(SafeFileHandle Handler, AtomicOpenError Error) TryOpen ()` — opens
  the target with `FileMode.Open`, `FileAccess.Read`, and
  `FileShare.Read`. Returns `(null!, NotFound)` when the target or its
  directory is missing and `(null!, IoFailure)` for other open failures
  (`PathTooLongException`, other `IOException`,
  `UnauthorizedAccessException`, `NotSupportedException`, or
  `SecurityException`).
- `static (SafeFileHandle Handle, LockError Error) TryLock (
  string lock_path)` — makes one attempt to open or create `lock_path`
  with `FileMode.OpenOrCreate`, `FileAccess.ReadWrite`, and
  `FileShare.None`. The lock file is left on disk after the handle is
  closed. Returns `InvalidPath` for an unusable path,
  `LockDirectoryNotFound` when the parent directory is missing, `Busy`
  when another handle holds the file, or `IoFailure` for other failures.
- `static (SafeFileHandle Handle, LockError Error) Lock (
  string lock_path)` — calls `TryLock`; when the result is `Busy`, waits
  10, 20, and 40 ms and retries, for at most three retries (four
  attempts). Returns the first non-`Busy` result or the final `Busy`.
- `static (SafeFileHandle Handle, TempError Error) CreateTemp (
  string temp_path)` — creates a new file with `FileMode.CreateNew`,
  `FileAccess.Write`, and `FileShare.None`. Returns `InvalidPath` for an
  unusable path, `TempDirectoryNotFound` when the parent directory is
  missing, or `IoFailure` for other failures, including an existing file
  (which `CreateNew` reports as `IOException`).
- `CommitError Commit (string temp_path, bool overwrite)` — moves
  `temp_path` onto the target path with
  `File.Move (temp_path, this._path, overwrite)`. Returns `InvalidPath`
  for an unusable temporary path (the target path is not revalidated),
  `AlreadyExists` when `overwrite` is false and the target exists, or
  `IoFailure` for other file-system failures.
- `static uint TryGetLength (SafeFileHandle handle)` — returns the file
  length as `uint`, or `0` when the length is negative or at least
  `uint.MaxValue`. The handle must be valid.
- `static bool TryWrite (SafeFileHandle handle, ReadOnlySpan<byte> data,
  ref uint position)` — writes `data` at `position` and advances
  `position` by the data length. Returns false without writing when
  `data.Length > uint.MaxValue - position`; otherwise returns true.
  `RandomAccess` I/O exceptions are not caught.
- `static bool TryCopyRange (SafeFileHandle source, uint start,
  uint length, SafeFileHandle destination, Span<byte> buffer,
  ref uint position)` — copies `length` bytes starting at `start` in
  `source` to `destination` at `position`, using `buffer` as scratch,
  and advances `position`. A zero `length` returns true immediately
  without moving `position`. Returns false when
  `length > uint.MaxValue - position` or when the source ends before
  `length` bytes are read; on a short source, already copied bytes stay
  written and `position` includes them. For a positive length `buffer`
  must be non-empty. `RandomAccess` I/O exceptions are not caught.

### Link

`static class` that builds slice links and reads `omm.map` files from a
repository root.

- `static (string Link, GenerateLinkError Error) Generate (
  string? repository_id, SliceId id)` — validates `repository_id` first,
  then `id`, and returns `omm://{repository_id}/s/{uuid}` with the
  lowercase hyphenated UUID and no newline. A repository id must be 1 to
  50 characters, each a lowercase ASCII letter, `-`, `.`, or `:`. Returns
  `(null!, RepositoryIdInvalid)` for a null or invalid repository id and
  `(null!, InvalidUuid)` for an invalid slice id.
- `static (FrozenDictionary<string, string> Entries, ReadMapError Error)
  ReadMap (string root)` — reads `<root>/omm.map` with `FileShare.ReadWrite`
  and returns an ordinal `FrozenDictionary`. The map is streamed in
  4 KiB chunks with 64-bit file offsets and has no size limit. Lines end
  with `\n`; blank lines are skipped and the final line may omit its
  newline. A non-blank line is `repository_id`, one space, then non-empty
  map info; the map info may contain spaces and is kept verbatim after
  the first space. Content is strict UTF-8; a BOM as the first character,
  a `\r`, invalid UTF-8, a trailing space, or a line without a valid
  separator returns `MapMalformed`. A repository id that is not 1 to 50
  characters of lowercase letters, `-`, `.`, and `:` returns
  `RepositoryIdInvalid`; a repeated id returns `DuplicateRepositoryId`.
  An unusable root or a missing root directory returns `RepositoryNotFound`;
  a root directory without `omm.map` returns `MapNotFound`; a root that
  exists as a file and other I/O failures (`PathTooLongException`,
  `IOException`, `UnauthorizedAccessException`, `NotSupportedException`,
  `SecurityException`) return `IoFailure`.
- `static (string MapInfo, ReadMapError Error) GetMapInfo (
  string root, string? repository_id)` — validates `repository_id`
  first (`RepositoryIdInvalid`), reads the map, passes map errors
  through, and returns the matching map info or
  `(null!, RepositoryIdNotFound)` when the id is absent.

On failure the value slot is `null!`.

### GenerateLinkError

`: sbyte` error enum for `Link.Generate`.

- `None = 1` — the link was generated.
- `RepositoryIdInvalid = 2` — `repository_id` is null or does not match
  1 to 50 characters from `a-z`, `-`, `.`, and `:`.
- `InvalidUuid = 3` — `id.IsValid` is false (version or variant bits are
  wrong).

### ReadMapError

`: sbyte` error enum for `Link.ReadMap` and `Link.GetMapInfo`.

- `None = 1` — the map was read, or the requested entry was found.
- `RepositoryNotFound = 2` — `root` is null, blank, or contains invalid
  path characters, or the root directory does not exist.
- `MapNotFound = 3` — the root directory exists but `omm.map` does not.
- `MapMalformed = 4` — the map contains invalid UTF-8, a leading BOM, a
  `\r`, a trailing space on a line, or a non-blank line without a
  repository id and a non-empty map info separated by one space.
- `RepositoryIdInvalid = 5` — a map line's repository id, or the
  `repository_id` argument of `GetMapInfo`, fails the repository-id
  syntax.
- `DuplicateRepositoryId = 6` — the map contains the same repository id
  more than once (ordinal comparison).
- `RepositoryIdNotFound = 7` — the requested id is not in a valid map;
  returned only by `Link.GetMapInfo`.
- `IoFailure = 8` — an I/O failure other than the cases above, including
  a root that exists as a file, a path that is too long, access denied,
  an unsupported path, or another file-system error.

## Omm.Slices

### SliceId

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

### SliceMeta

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

### ArchivedSliceMeta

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

### SliceAppend

`: sbyte` enum describing how appended content is marked. `0` is unused
and means no append style.

- `None = 1` — appended content gets no marker suffix; the front matter
  name is `None`. Appended bytes end immediately after the content.
- `Divider = 2` — appended content is followed by the horizontal rule
  suffix `\n\n---`; the front matter name is `divider`.
- `Timestamp = 3` — appended content is followed by a suffix with a UTC
  quote line and a rule (`\n\n> <timestamp>\n\n---`); the front matter
  name is `timestamp`.

### SliceAppendText

`static class` that formats and parses append style names and suffixes.

- `const int MaxLength = 9` — maximum byte length of a style name
  (`timestamp` is 9 bytes).
- `const int MaxSuffixLength = 29` — maximum suffix length in bytes,
  `4 + Timestamp.Size + 5`.
- `static ReadOnlySpan<byte> Separator` — the `"\n\n"` bytes written
  before appended content.
- `static bool IsDefined (SliceAppend append)` — true only for `None`,
  `Divider`, and `Timestamp`; false for `default` (0) and unknown
  values.
- `static SliceAppend TryParse (ReadOnlySpan<byte> text)` — accepts
  exactly `None`, `divider`, or `timestamp` (case-sensitive UTF-8
  bytes) and returns the matching member; any other text, including
  empty input, returns `default` (0), not `SliceAppend.None`.
- `static int TryFormatTo (SliceAppend append, Span<byte> destination)`
  — writes the style name (`None`, `divider`, or `timestamp`) and
  returns its byte length, or `0` for an undefined value or a buffer
  shorter than the name.
- `static int TryFormatSuffix (SliceAppend append, DateTime timestamp,
  Span<byte> destination)` — writes the suffix for appended content.
  `None` writes nothing and returns `0` (success, not failure).
  `Divider` requires 5 bytes, writes `\n\n---`, and returns 5.
  `Timestamp` requires at least `MaxSuffixLength` bytes, writes
  `\n\n> `, the formatted `timestamp`, and `\n\n---`, and returns 29.
  Returns `0` on a short buffer, a default timestamp, or an undefined
  style; callers distinguish `None` by the `append` value.

### SliceStyle

`: sbyte` enum classifying a slice from its front matter. It is not
stored in the file itself; `SliceFrontMatterFields.Validate` derives it.

- `Default = 1` — a plain active slice with no `append` or `archived`
  field. `Append` returns `NotAppendMode`; `Archive` is allowed.
- `Append = 2` — an active slice with an `append` field; it accepts
  `Append` and can be archived.
- `Archived = 3` — a slice with an `archived` field; it is read-only.
  `Append` returns `SliceArchived`; `Archive` returns
  `SliceAlreadyArchived`.

### Timestamp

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

### CreateSliceResult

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

### ReadSliceResult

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

### OpenRepositoryError

`: sbyte` error enum for `Repository.TryOpen`.

- `None = 1` — the repository was opened and its directories exist.
- `InvalidPath = 2` — `PathRules.TryGetFullPath` returned `null`, or
  creating the root, `lock/`, or `tmp/` directory failed with
  `PathTooLongException` or `NotSupportedException`.
- `IoFailure = 3` — creating one of those directories failed with
  `IOException`, `UnauthorizedAccessException`, or `SecurityException`.

### CreateSliceError

`: sbyte` error enum for `CreateSlice`, `CreateSliceAppend`, and
`ConfigFile.TryLoadDefaultAppend`.

- `None = 1` — the slice was created.
- `RepositoryNotFound = 2` — reserved for a missing repository; no
  current `Repository` method returns it.
- `IdentitiesMissing = 3` — the `identities/` directory is missing
  during the identity lookup.
- `IdentityInvalid = 4` — the supplied identity fails
  `SliceFrontMatterFields.IsValidIdentity`.
- `IdentityNotDefined = 5` — no directory named exactly `identity`
  exists under `identities/`.
- `AppendInvalid = 6` — the explicit `append` argument is undefined
  (`0` or an unknown value) in `CreateSliceAppend (identity, append)`.
- `SliceAlreadyExists = 7` — the target slice path already existed when
  committing with `overwrite: false`.
- `ConfigMalformed = 8` — the configuration file is malformed: bad
  key/value line syntax, a duplicate `append` key, an invalid or
  too-long `append` value, a `\r`, invalid UTF-8, or an incomplete
  UTF-8 sequence at end of file.
- `IoFailure = 9` — a file-system operation failed, including identity
  lookup I/O errors, slice directory creation, temporary file
  create/write, or commit failure.
- `ConfigPathInvalid = 10` — the configuration path is unusable:
  `PathRules.TryGetFullPath` returned `null`, or opening failed with
  `PathTooLongException` or `NotSupportedException`.
- `ConfigTooLarge = 11` — the configuration file is at least 2 MiB
  (`2 * 1024 * 1024` bytes).
- `TempDirectoryNotFound = 12` — creating a temporary file failed with
  `TempError.TempDirectoryNotFound` because `tmp/` is missing.

### ReadSliceError

`: sbyte` error enum for `Repository.ReadSliceMeta`,
`Repository.ReadSliceMetaLarge`, `SliceFrontMatterLayout.Error`, and
`SliceFrontMatterFields.Validate`.

- `None = 1` — the slice metadata was read or the fields are valid.
- `RepositoryNotFound = 2` — reserved for a missing repository; no
  current `Repository` method returns it.
- `InvalidUuid = 3` — `id.IsValid` is false.
- `SliceNotFound = 4` — the slice file (or its directory) does not
  exist when opening it.
- `IdentitiesMissing = 5` — the `identities/` directory is missing
  during the identity lookup.
- `FrontMatterMissing = 6` — the file is empty, does not start with
  `---\n` (unless the first mismatching byte is `\r` or an invalid UTF-8
  lead byte), ends before a closing fence, is missing `identity` or
  `created`, or has an empty `identity:` or `created:` value. Also
  returned by `Validate` for an empty identity.
- `IdentityInvalid = 7` — an identity value fails the identity syntax
  or overflows the value buffer.
- `IdentityNotDefined = 8` — the front matter identity has no matching
  directory under `identities/`.
- `TimestampInvalid = 9` — a `created` or `archived` value is not a
  valid UTC timestamp, including wrong length or digits, an impossible
  calendar date, year `0000`, the `0001-01-01T00:00:00Z` instant, or a
  value that overflows the value buffer.
- `FrontMatterMalformed = 10` — the front matter contains a `\r`,
  invalid UTF-8 or an incomplete UTF-8 sequence at end of file, a
  malformed key or a line without a mapping colon, an opening fence
  mismatch beginning with `\r` or an invalid UTF-8 lead byte, or extra
  characters after a closing `---` before its newline (a closing `---`
  at end of file is valid).
- `DuplicateField = 11` — a standard key (`identity`, `created`,
  `append`, `archived`) appears more than once.
- `ArchivedEmpty = 12` — an `archived:` line has an empty value.
- `AppendInvalid = 13` — an `append:` value is not exactly `None`,
  `divider`, or `timestamp`, or overflows the value buffer.
- `ArchivedAppendPresent = 14` — both `append` and `archived` keys are
  present.
- `IoFailure = 15` — a file-system operation failed outside the cases
  above: opening the slice, creating its atomic target, or looking up an
  identity.
- `FileTooLarge = 16` — the slice file is over 2 MiB on an ordinary
  read, or over `uint.MaxValue` bytes on any read.

### AppendSliceError

`: sbyte` error enum for `Repository.Append`.

- `None = 1` — the content was appended.
- `RepositoryNotFound = 2` — reserved for a missing repository; no
  current `Repository` method returns it.
- `InvalidUuid = 3` — `id.IsValid` is false.
- `SliceNotFound = 4` — the slice file (or its directory) does not
  exist when opening it.
- `IdentitiesMissing = 5` — the `identities/` directory is missing
  during the lookup of the supplied identity.
- `FrontMatterMissing = 6` — the front matter is missing or incomplete
  under the same conditions as `ReadSliceError.FrontMatterMissing`.
- `IdentityInvalid = 7` — the supplied identity fails the identity
  syntax, or the front matter identity is invalid.
- `IdentityNotDefined = 8` — the supplied identity has no matching
  directory under `identities/`.
- `IdentityMismatch = 9` — the supplied identity exists under
  `identities/` but differs (ordinal) from the front matter identity.
- `TimestampInvalid = 10` — a front matter timestamp is invalid.
- `FrontMatterMalformed = 11` — the front matter is malformed under the
  same conditions as `ReadSliceError.FrontMatterMalformed`.
- `DuplicateField = 12` — a standard front matter key is duplicated.
- `ArchivedEmpty = 13` — an `archived:` line has an empty value.
- `AppendInvalid = 14` — an `append:` value is invalid.
- `ArchivedAppendPresent = 15` — both `append` and `archived` keys are
  present.
- `SliceArchived = 16` — the slice style is `Archived`; archived slices
  reject appends.
- `NotAppendMode = 17` — the slice style is `Default`; a plain slice
  rejects appends.
- `LockTimeout = 18` — the per-slice lock stayed busy after the initial
  attempt and three retries.
- `IoFailure = 19` — a file-system operation failed, including lock or
  open I/O failures, invalid target paths, temporary file creation or
  write failures, copy or reopen failures, commit failures, identity
  lookup I/O failures, or a defensive suffix formatting failure.
- `FileTooLarge = 20` — the slice file is over 2 MiB or over
  `uint.MaxValue` bytes.
- `LockDirectoryNotFound = 21` — the `lock/` directory is missing.
- `TempDirectoryNotFound = 22` — the `tmp/` directory is missing when
  creating the temporary file.

### ArchiveSliceError

`: sbyte` error enum for `Repository.Archive`.

- `None = 1` — the slice was archived.
- `RepositoryNotFound = 2` — reserved for a missing repository; no
  current `Repository` method returns it.
- `InvalidUuid = 3` — `id.IsValid` is false.
- `SliceNotFound = 4` — the slice file (or its directory) does not
  exist when opening it.
- `IdentitiesMissing = 5` — the `identities/` directory is missing
  during the front matter identity lookup.
- `FrontMatterMissing = 6` — the front matter is missing or incomplete
  under the same conditions as `ReadSliceError.FrontMatterMissing`.
- `IdentityInvalid = 7` — the front matter identity is invalid.
- `IdentityNotDefined = 8` — the front matter identity has no matching
  directory under `identities/`.
- `TimestampInvalid = 9` — a front matter timestamp is invalid.
- `FrontMatterMalformed = 10` — the front matter is malformed under the
  same conditions as `ReadSliceError.FrontMatterMalformed`.
- `DuplicateField = 11` — a standard front matter key is duplicated.
- `ArchivedEmpty = 12` — an `archived:` line has an empty value.
- `AppendInvalid = 13` — an `append:` value is invalid.
- `ArchivedAppendPresent = 14` — both `append` and `archived` keys are
  present.
- `SliceAlreadyArchived = 15` — the slice style is already `Archived`.
- `LockTimeout = 16` — the per-slice lock stayed busy after the initial
  attempt and three retries.
- `IoFailure = 17` — a file-system operation failed, including lock or
  open I/O failures, invalid target paths, temporary file creation or
  write failures, range copy failures, commit failures, identity lookup
  I/O failures, or formatting failures.
- `FileTooLarge = 18` — the slice file is over 2 MiB or over
  `uint.MaxValue` bytes.
- `LockDirectoryNotFound = 19` — the `lock/` directory is missing.
- `TempDirectoryNotFound = 20` — the `tmp/` directory is missing when
  creating the temporary file.

### AtomicCreateError

`: sbyte` error enum for `Atomic.TryCreate`.

- `None = 1` — the target path is usable and the `Atomic` value is
  created.
- `InvalidPath = 2` — `PathRules.IsUsablePath` returned false: the path
  is null or whitespace, or contains an invalid path character.

### AtomicOpenError

`: sbyte` error enum for `Atomic.TryOpen`.

- `None = 1` — the target file was opened for reading.
- `NotFound = 2` — `FileNotFoundException` or
  `DirectoryNotFoundException`: the target file or its directory is
  missing.
- `IoFailure = 3` — `PathTooLongException`, other `IOException`,
  `UnauthorizedAccessException`, `NotSupportedException`, or
  `SecurityException`.

### LockError

`: sbyte` error enum for `Atomic.TryLock` and `Atomic.Lock`.

- `None = 1` — the lock handle was acquired.
- `Busy = 2` — opening with `FileShare.None` failed because another
  handle holds the lock file (Windows HResult `0x20` or `0x21`, Unix
  `0x0B`).
- `LockDirectoryNotFound = 3` — `DirectoryNotFoundException`: the
  parent directory is missing.
- `IoFailure = 4` — `PathTooLongException`, other `IOException`,
  `UnauthorizedAccessException`, `NotSupportedException`, or
  `SecurityException`.
- `InvalidPath = 5` — `PathRules.IsUsablePath (lock_path)` is false;
  checked before opening the file.

### TempError

`: sbyte` error enum for `Atomic.CreateTemp`.

- `None = 1` — the temporary file was created.
- `TempDirectoryNotFound = 2` — `DirectoryNotFoundException`: the
  parent directory is missing.
- `IoFailure = 3` — `PathTooLongException`, `IOException` (including an
  existing file because `CreateNew` is used), `UnauthorizedAccessException`,
  `NotSupportedException`, or `SecurityException`.
- `InvalidPath = 4` — `PathRules.IsUsablePath (temp_path)` is false;
  checked before opening the file.

### CommitError

`: sbyte` error enum for `Atomic.Commit`.

- `None = 1` — the temporary file was moved onto the target path.
- `AlreadyExists = 2` — `overwrite` is false and moving failed because
  the target exists (Windows HResult `0x50` or `0xB7`, Unix `0x11`).
- `IoFailure = 3` — `PathTooLongException`, other `IOException`
  (including a missing source file or missing target directory),
  `UnauthorizedAccessException`, `NotSupportedException`, or
  `SecurityException`.
- `InvalidPath = 4` — `PathRules.IsUsablePath (temp_path)` is false. The
  target path is not revalidated.

## Omm.Format

### SliceFrontMatterFields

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

### SliceFrontMatterLines

`readonly struct` holding the source line ranges of the standard front
matter fields. Each `required` property is `{ get; init; }`. A range
covers the field's whole line including its trailing newline. An absent
field keeps the default empty range (`Start` and `End` are 0).

- `required LineRange Identity { get; init; }`
- `required LineRange Created { get; init; }`
- `required LineRange Append { get; init; }`
- `required LineRange Archived { get; init; }`

### SliceFrontMatterLayout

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

### SliceFrontMatter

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

## Omm.Configuration

### ConfigFile

`static class` that resolves the configuration path and loads the
default append style.

- `static (SliceAppend Append, CreateSliceError Error)
  TryLoadDefaultAppend ()` — resolves the path with
  `PathRules.TryGetFullPath (GetConfigPath ())`; a null result returns
  `(default, ConfigPathInvalid)`. Opens the file with `FileMode.Open`,
  `FileAccess.Read`, and `FileShare.ReadWrite`. A missing file or
  directory returns `(default, None)`, meaning no configured style. A
  file of at least 2 MiB returns `(default, ConfigTooLarge)`. Reads the
  file as strict UTF-8 `\n`-separated lines. Blank lines are allowed; a
  non-blank line must be a syntactically valid `key: value` line in the
  shared YAML subset, otherwise the result is `ConfigMalformed`. Only
  the exact lowercase `append` key is used; other syntactically valid
  keys are ignored (their values are not checked). `append` must appear
  at most once and its value must be exactly `None`, `divider`, or
  `timestamp` (case-sensitive, within the value buffer); otherwise the
  result is `ConfigMalformed`. A missing `append` key returns
  `(default, None)`. `IOException`, `UnauthorizedAccessException`, and
  `SecurityException` return `IoFailure`;
  `PathTooLongException` and `NotSupportedException` return
  `ConfigPathInvalid`.
- `static string GetConfigPath ()` — returns the `OMM_CONFIG`
  environment variable when it is non-empty; otherwise returns
  `<profile>/.config/omm/config.yml`, choosing `<profile>` from the
  first non-whitespace of `HOME`, `USERPROFILE`, and the user profile
  folder. Does not validate or resolve the path.

## Omm.Paths

### PathRules

`static class` for path validation and normalization.

- `static string? TryGetFullPath (string path)` — returns `null` when
  `IsUsablePath (path)` is false, when `Path.GetFullPath` throws
  `NotSupportedException`, `PathTooLongException`, `SecurityException`,
  or `IOException`, or when the resolved path fails the platform limits.
  On Windows the full path must be at most 32767 characters, each
  component at most 255 characters, and `:` is allowed only as a drive
  separator (`X:\` or `X:/`). On other systems the UTF-8 byte length must
  be under 4096 and each component at most 255 UTF-8 bytes. Returns the
  absolute path otherwise.
- `static bool IsUsablePath (string path)` — true when `path` is not
  null or whitespace and contains no invalid path character. In addition
  to `Path.GetInvalidPathChars`, on Windows it rejects `:` except as a
  drive separator and rejects `Path.GetInvalidFileNameChars` other than
  `\` and `/`. It does not check existence, length, or component limits.

## Omm.Yaml

Low-level incremental parser protocol types used by `Omm.Format` and
`Omm.Configuration`. They are public for building other byte-level
parsers; normal callers do not need them.

### LineRange

`readonly struct` for a half-open byte range.

- `LineRange (uint start, uint end)` — `start` is inclusive, `end` is
  exclusive; no validation is done.
- `uint Start { get; }`, `uint End { get; }` — the range ends.
- `bool IsEmpty { get; }` — true when `Start == End`.

### LineTracker

`struct` that tracks byte position and line starts while reading.

- `uint Position { get; }` — bytes consumed so far.
- `uint LineStart { get; }` — byte offset where the current line begins.
- `void Advance ()` — increments `Position` by one.
- `void StartNewLine ()` — marks the next `BeginLine` call as starting a
  new line.
- `void BeginLine ()` — when a line start is pending, sets `LineStart` to
  `Position` and clears the pending mark; otherwise does nothing.
- `LineRange LineRange (uint end_exclusive)` — returns
  `new LineRange (LineStart, end_exclusive)`.

### Utf8FeedStatus

`: sbyte` enum returned by `Utf8Decoder.Feed`.

- `Ascii = 1` — the byte was below `0x80` and completed a single-byte
  character; `codepoint` is the byte value.
- `Codepoint = 2` — the byte completed a multi-byte sequence; `codepoint`
  is the decoded scalar value.
- `NeedMore = 3` — the byte began or continued a valid but incomplete
  multi-byte sequence; no code point completed and `IsPending` is true.
- `Invalid = 4` — the byte is not valid at the current position
  (invalid lead, out-of-range continuation, overlong form, surrogate, or
  value above `U+10FFFF`); `codepoint` is 0.

### Utf8Decoder

`struct` that decodes UTF-8 bytes strictly into code points. It rejects
overlong forms, surrogates, invalid leads, and values above `U+10FFFF`.

- `bool IsPending { get; }` — true while a multi-byte sequence is
  incomplete.
- `static bool IsInvalidLead (byte value)` — true for bytes `0x80` to
  `0xC1` and `0xF5` to `0xFF`.
- `Utf8FeedStatus Feed (byte value, out int codepoint)` — consumes one
  byte and returns the decoder state. `codepoint` receives the decoded
  value on `Ascii` (`0x00` to `0x7F`) and `Codepoint`; it is 0 otherwise.
  An `Invalid` result does not reset an in-progress sequence; stop
  feeding and discard the input after `Invalid`.

### KeyFeedOutcome

`: sbyte` enum returned by `KeyParser.Feed`.

- `Continue = 1` — the key is incomplete; feed more units.
- `Complete = 2` — a non-empty key was completed by a mapping colon
  followed by a space or newline; that terminating space or newline is
  not part of the key.
- `BlankLine = 3` — a newline arrived while no key characters had been
  seen (leading spaces are ignored); the line is blank.
- `Malformed = 4` — the input is not a valid key: control characters,
  disallowed indicators or delimiters, a leading reserved indicator
  followed by whitespace, `#` after a space, an empty key before a colon,
  or a non-empty line without a mapping colon.

### KeyParser

`ref struct` that incrementally parses a YAML key up to its mapping
colon. The mapping colon is a `:` followed by a space or newline; a `:`
elsewhere is part of the key. Trailing spaces before the colon and
leading spaces are not part of the captured key.

- `KeyParser (Span<byte> capture)` — captures ASCII key bytes into
  `capture`. A key that contains a non-ASCII unit or exceeds the buffer
  is still parsed, but its bytes are not captured.
- `uint KeyLength { get; }` — number of key units parsed so far
  (Unicode scalar values fed to `Feed`).
- `void Reset ()` — resets the parser for the next key.
- `KeyFeedOutcome Feed (int unit)` — consumes one Unicode scalar value
  and returns the state after it.
- `bool TryGetKey (out ReadOnlySpan<byte> key)` — returns true with the
  captured ASCII key bytes when the key is non-empty, entirely ASCII,
  and fit in the capture buffer; otherwise returns false with a default
  span.

### ValueParser

`ref struct` that incrementally captures a YAML scalar value.

- `ValueParser (Span<byte> capture)` — captures ASCII value bytes into
  `capture`.
- `bool IsOverflowed { get; }` — true once the value contained a
  non-ASCII unit or exceeded the capture buffer; stays true until
  `Reset`.
- `ReadOnlySpan<byte> Value { get; }` — the captured bytes so far.
  Leading and trailing spaces are trimmed; internal spaces are kept.
  When `IsOverflowed` is true, `Value` may contain only the prefix that
  fit.
- `void Reset ()` — resets the parser for the next value.
- `bool Feed (int unit)` — consumes one character unit and returns true
  when `unit` is `\n` (end of line); returns false otherwise. A
  newline ends the line even after overflow.
