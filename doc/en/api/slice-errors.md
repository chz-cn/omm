# Slice errors

English | [中文](../../zh/api/slice-errors.md)

Namespace: `Omm.Slices`.

## OpenRepositoryError

`: sbyte` error enum for `Repository.TryOpen`.

- `None = 1` — the repository was opened and its directories exist.
- `InvalidPath = 2` — `PathRules.TryGetFullPath` returned `null`, or
  creating the root, `lock/`, or `tmp/` directory failed with
  `PathTooLongException` or `NotSupportedException`.
- `IoFailure = 3` — creating one of those directories failed with
  `IOException`, `UnauthorizedAccessException`, or `SecurityException`.

## CreateSliceError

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

## ReadSliceError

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
