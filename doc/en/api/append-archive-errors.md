# Append and archive errors

English | [中文](../../zh/api/append-archive-errors.md)

Namespace: `Omm.Slices`.

## AppendSliceError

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

## ArchiveSliceError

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
