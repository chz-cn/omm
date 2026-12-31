---
title: Omm usage
---

Omm stores agent memory as Markdown slice files inside one repository
directory. A repository is a plain directory on disk; the files are the
contract, so a normal read or grep can recover everything Omm knows. Omm
adds validation, safe writes, and links on top.

Expected failures are reported by return value, not exceptions. Most
operations return an error enum with `None = 1` for success; parsers and
formatters use `default`, `0`, `false`, or `null` for failure as listed
for each member in the [API reference](../api/index.md). Callers inspect
the returned value instead of catching exceptions.

## Repository layout

```text
<root>/
  identities/
    <identity>/       # must exist before creating a slice
  lock/
    <uuid>            # persistent lock file for one slice
  tmp/
    <uuid>            # temporary file while a write is in progress
  src/
    <first 2>/        # first two characters of the slice UUID
      <last 34>.md    # slice file
  omm.map             # optional repository map for links
```

`Repository.TryOpen (path)` validates the path and creates the root,
`lock/`, and `tmp/` directories. It does not create `identities/`. Each
identity is a subdirectory name under `identities/`; see the identities
section below.

## Slice files

A slice file starts with a front matter block between `---` lines,
followed by a body that Omm does not parse:

```markdown
---
identity: alice
created: 2026-12-07T05:43:14Z
append: divider
---
```

The front matter keys are:

- `identity` — required; the owner of the slice.
- `created` — required; UTC time in `YYYY-MM-DDTHH:MM:SSZ` format.
- `append` — optional; `None`, `divider`, or `timestamp`.
- `archived` — optional; UTC time when the slice was archived.

`append` and `archived` cannot both be present. A slice with `archived`
is read-only; a slice with `append` accepts appended content; any other
slice with both required fields is a plain slice. Unknown front matter
lines with a valid `key: value` key are ignored when reading (their
values are not validated) and preserved when archiving; comments and
malformed lines return `FrontMatterMalformed`.

Front matter parsing is strict:

- Lines end with `\n`. A `\r` or invalid UTF-8 returns
  `FrontMatterMalformed`.
- A file that does not start with `---\n` returns `FrontMatterMissing`,
  unless the first mismatching byte is `\r` or an invalid UTF-8 lead
  byte, which returns `FrontMatterMalformed`.
- Duplicate standard fields return `DuplicateField`.
- Invalid identity, timestamp, or append value returns `IdentityInvalid`,
  `TimestampInvalid`, or `AppendInvalid`.
- An empty `archived:` value returns `ArchivedEmpty`; an empty
  `identity:` or `created:` value returns `FrontMatterMissing`.
- `0001-01-01T00:00:00Z` is rejected because it collides with `default`.
- The closing `---` must be alone on its line; a trailing newline is
  optional at end of file.
- Blank lines inside the front matter are allowed.

## Identities

An identity is a directory name under `identities/`. Valid identities are
1 to 64 bytes long, use only lowercase ASCII letters, digits `0-9`, `-`,
and `.`, are not `.`, and contain no `..`. The directory must already
exist: creating a slice returns `IdentitiesMissing` when `identities/` is
absent and `IdentityNotDefined` when the named directory is missing. Names
match exactly and case-sensitively.

`Append` also requires the supplied identity to exist under `identities/`
and to equal the one in the slice front matter; a different existing
identity returns `IdentityMismatch`. Creating a slice with an invalid
identity returns `IdentityInvalid`.

## Creating slices

- `CreateSlice (identity)` creates a plain slice. Its written front
  matter has `identity` and `created` only.
- `CreateSliceAppend (identity, append)` creates an append-mode slice
  with the given append style. An undefined value, including
  `default(SliceAppend)`, returns `AppendInvalid`.
- `CreateSliceAppend (identity)` reads the configured default append
  style. An explicit `None` creates an append-mode slice with
  `append: None` in the front matter, so appends succeed without a
  suffix. When no style is configured, it creates a plain slice.

`CreateSliceResult.Path` is the slice file path for a plain slice and
`null` for an append-mode slice. Files are written to
`src/<first 2>/<last 34>.md`, creating the bucket directory when needed.
See [Repository](../api/repository.md) for validation, commit conflicts,
and every failure case.

### Configuration file

The configuration file is `~/.config/omm/config.yml`, or the path in the
`OMM_CONFIG` environment variable when it is non-empty. The home directory
comes from `HOME`, then `USERPROFILE`, then the user profile folder.

```yaml
append: divider
```

Only the `append` key is used; other syntactically valid keys are ignored
and their values are not checked. Keys and values are case-sensitive, and
the file uses strict UTF-8 with `\n` line endings. `append` accepts
`None`, `divider`, or `timestamp`, must appear at most once, and cannot
be empty. Blank lines are allowed. A missing file or directory means no
configured style and is not an error. Files of 2 MiB or more are
rejected. Failures are reported as
[`CreateSliceError`](../api/slice-errors.md); see
[`ConfigFile`](../api/configuration-and-paths.md) for every error case.

## Appending

`Append (id, identity, content)` appends raw bytes to an append-mode
slice. It writes `\n\n`, then `content` unchanged, then a suffix selected
by the slice's `append` field:

- `None` — no suffix.
- `Divider` — `\n\n---`.
- `Timestamp` — `\n\n> <UTC time>\n\n---`.

The timestamp uses the same `YYYY-MM-DDTHH:MM:SSZ` format and the cached
clock in `Timestamp.Now`. The supplied identity must be valid, exist in
`identities/`, and match the slice front matter. Only append-mode slices
accept appends; an archived slice is read-only and a plain slice returns
`NotAppendMode`. See `Repository.Append` in the
[Repository reference](../api/repository.md) for the exact errors and
lock behavior.

## Archiving

`Archive (id)` rewrites the front matter for an active slice. The new
block keeps `identity` and `created`, adds `archived` with the current UTC
time, drops any `append` line, and preserves unknown front matter lines in
their original relative order after the standard fields. The body bytes
are copied unchanged.

Archiving is final; there is no unarchive operation. An archived slice is
read-only. `ReadSliceMeta` reports archived slices through
`ReadSliceResult.IsArchived` and `ArchivedMeta`. `Archive` uses the same
locking and temporary-file flow as `Append`; see `Repository.Archive`
in the [Repository reference](../api/repository.md) for every failure
case.

## Reading metadata

`ReadSliceMeta (id)` returns metadata only, not the body. To read the body,
open the slice file under `src/` directly. It validates the id, opens the
file, parses and validates the front matter, and checks that the slice
identity still exists in `identities/`; see `ReadSliceResult` in
[Slices](../api/slices.md) for result slots and errors.

Slice files over 2 MiB return `FileTooLarge`; use `ReadSliceMetaLarge` for
them. It skips the 2 MiB limit but still rejects files over
`uint.MaxValue` bytes. Neither method takes a lock.

## Links and `omm.map`

`Link.Generate (repository_id, id)` returns
`omm://{repository_id}/s/{uuid}` with no trailing newline. A repository id
is 1 to 50 characters of lowercase ASCII letters, digits `0-9`, `-`, `.`,
and `:`; an invalid repository id returns `RepositoryIdInvalid` and an
invalid slice id returns `InvalidUuid`.

`omm.map` lists repositories, one per line, as a repository id, one
space, then non-empty map info that may contain spaces:

```text
demo /home/you/notes/demo
```

Empty lines are ignored and the final line may omit its newline. The map
is strict UTF-8: a leading BOM, `\r`, invalid UTF-8, a trailing space, or
a malformed line returns `MapMalformed`; an invalid repository id returns
`RepositoryIdInvalid`; a duplicate id returns `DuplicateRepositoryId`.

`Link.ReadMap (root)` returns a frozen dictionary of all entries.
`Link.GetMapInfo (root, repository_id)` returns one entry's map info or
`RepositoryIdNotFound` when absent. A missing or unusable root returns
`RepositoryNotFound`; an existing root without `omm.map` returns
`MapNotFound`; a root that exists as a file and other I/O errors (too-long
path, access denied, unsupported path) return `IoFailure`. A lookup with
an invalid repository id returns `RepositoryIdInvalid`. See
[Link](../api/links.md) for details.

## Limits

- Slice files over 2 MiB return `FileTooLarge` on ordinary read, append,
  archive, and metadata paths; `ReadSliceMetaLarge` skips the 2 MiB limit.
- Slice files over `uint.MaxValue` bytes (about 4 GiB) return `FileTooLarge`
  on every slice path, including `ReadSliceMetaLarge`.
- `omm.map` is streamed with 64-bit offsets and has no explicit size limit.
- Configuration files of 2 MiB or more return `ConfigTooLarge`.
- Identities are at most 64 bytes.
- Timestamps are 20-byte UTC values with second precision.
- Buffers passed to `Atomic.TryCopyRange` are supplied by the caller;
  `Atomic` does not allocate scratch buffers.

## Writing and locking

Slice writes follow the same flow: write to a temporary file under `tmp/`
with a fresh UUID name, flush it, then move it onto the target with
`Atomic.Commit (temp_path, overwrite)`. `CreateSlice` commits with
`overwrite: false` and takes no lock; `Append` and `Archive` take a
per-slice lock under `lock/`, commit with `overwrite: true`, and leave
lock files on disk. `Atomic` never creates directories;
`Repository.TryOpen` creates the root, `lock/`, and `tmp/` directories.

Locks are files under `lock/` named by the slice UUID. `Atomic.TryLock`
makes one attempt and `Atomic.Lock` retries with 10, 20, and 40 ms delays.
See [Atomic](../api/atomic.md) and [Repository](../api/repository.md)
for exact retry and error behavior.

## Errors and results

Each area has its own error enum: `OpenRepositoryError`,
`CreateSliceError`, `ReadSliceError`, `AppendSliceError`,
`ArchiveSliceError`, `AtomicCreateError`, `AtomicOpenError`, `LockError`,
`TempError`, `CommitError`, `GenerateLinkError`, and `ReadMapError`.
Every public enum (error, value, and parser-state) uses `: sbyte` with
explicit values and leaves `0` unused; every error enum starts at
`None = 1`.

Check `error is not ErrorType.None` and ignore the value slot on failure:
reference slots are `null!` and value slots are `default`. For example:

```csharp
var (repository, open_error) = Repository.TryOpen (path);

if (open_error is not OpenRepositoryError.None) {
  return;
}
```

Not every fallible call returns an error enum: `SliceId.TryParse`,
`Timestamp.TryParse`, and `SliceAppendText.TryParse` return `default` on
failure, formatters return `0`, and probes such as `IsUsablePath` return
`false`. See the [API reference](../api/index.md) for each member's
contract and the
[errors and equality](../../practice/csharp/errors-and-equality.md)
rules for enums and tuple returns.

`CreateSliceResult` and `ReadSliceResult` bundle the value and error in
one struct. In `ReadSliceResult`, check `Error` first, then use `Meta`
when `IsArchived` is false or `ArchivedMeta` when it is true. Switch on
every known enum member and let the final `_` arm return
`(ErrorType)(-1)` for unknown values; see the practice page linked
above and the [slice errors](../api/slice-errors.md) and
[append and archive errors](../api/append-archive-errors.md) pages for
the full member lists.

## Next

- [Getting started](start.md) is a short end-to-end tutorial.
- [PowerShell module](powershell.md) installs the Omm types for direct
  calls from PowerShell.
- [API reference](../api/index.md) covers every public type and member.
- [Directory map](directory-map.md) describes the repository layout.
