# Repository

English | [中文](../../zh/api/repository.md)

Namespace: `Omm.Storage`.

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
