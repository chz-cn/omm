# Omm usage

Omm stores agent memory as Markdown slice files inside one repository
directory. A repository is a plain directory on disk; the files are the
contract, so a normal read or grep can recover everything Omm knows. Omm
adds validation, safe writes, and links on top.

No method throws for expected failures. Every fallible call returns an
error enum valued `None = 1` on success. The caller inspects the enum
instead of catching exceptions.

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
lines are ignored when reading and preserved when archiving.

Front matter parsing is strict:

- Lines end with `\n`. A `\r` or invalid UTF-8 returns
  `FrontMatterMalformed`.
- A file that does not start with `---\n` returns `FrontMatterMissing`,
  unless the first mismatching byte is `\r` or an invalid UTF-8 lead
  byte, which returns `FrontMatterMalformed`.
- Duplicate standard fields return `DuplicateField`.
- Invalid identity, timestamp, or append value returns `IdentityInvalid`,
  `TimestampInvalid`, or `AppendInvalid`.
- An empty `archived:` value returns `ArchivedEmpty`.
- `0001-01-01T00:00:00Z` is rejected because it collides with `default`.
- The closing `---` must be alone on its line.

`ReadSliceMeta` returns metadata only. Read the file directly when you
need the body. `SliceId.TryFromPath` extracts an id from a slice path.

## Identities

An identity is a directory name under `identities/`. Valid identities are
1 to 64 bytes long, use only lowercase ASCII letters, `-`, and `.`, are
not `.`, and contain no `..`. The directory must already exist: creating a
slice returns `IdentitiesMissing` when `identities/` is absent and
`IdentityNotDefined` when the named directory is missing. Names match
exactly and case-sensitively.

`Append` also requires the supplied identity to equal the one in the
slice front matter; a different existing identity returns
`IdentityMismatch`. Creating a slice with an invalid identity returns
`IdentityInvalid`.

## Creating slices

- `CreateSlice (identity)` creates a plain slice. Its written front
  matter has `identity` and `created` only. `Append` on it returns
  `NotAppendMode`.
- `CreateSliceAppend (identity, append)` creates an append-mode slice
  with the given append style. It does not read the configuration file.
  An undefined value, including `default(SliceAppend)`, returns
  `AppendInvalid`.
- `CreateSliceAppend (identity)` reads the configured default append
  style. An explicit `None` creates an append-mode slice with
  `append: None` in the front matter, so appends succeed without a
  suffix. When the configuration has no defined `append`, this overload
  behaves like `CreateSlice (identity)`.

`CreateSliceResult.Path` is the slice file path for a plain slice and
`null` for an append-mode slice. The slice file is written to
`src/<first 2>/<last 34>.md`, creating the bucket directory when needed.
A UUID conflict returns `SliceAlreadyExists`.

### Configuration file

The configuration file is `~/.config/omm/config.yml`, or the path in the
`OMM_CONFIG` environment variable when it is non-empty. The home directory
comes from `HOME`, then `USERPROFILE`, then the user profile folder.

```yaml
append: divider
```

Only the `append` key is used. Valid values are `None`, `divider`, and
`timestamp`, case-sensitively. Other keys are ignored, keys are
case-sensitive, and a duplicate `append` key is malformed. A missing file
or directory means no configured style and is not an error. Errors are
`ConfigMalformed` for bad syntax, duplicate keys, or bad values;
`ConfigTooLarge` for files of 2 MB or more; `ConfigPathInvalid` for an
unusable path; and `IoFailure` for other I/O errors.

## Appending

`Append (id, identity, content)` appends raw bytes to an append-mode
slice. It writes `\n\n`, then `content` unchanged, then a suffix selected
by the slice's `append` field:

- `None` — no suffix.
- `Divider` — `\n\n---`.
- `Timestamp` — `\n\n> <UTC time>\n\n---`.

The timestamp uses the same `YYYY-MM-DDTHH:MM:SSZ` format and is cached
for 200 ms. The identity must be valid, exist in `identities/`, and match
the front matter. An archived slice returns `SliceArchived`; a plain
slice returns `NotAppendMode`.

`Append` takes a per-slice lock, retries when the lock is busy, and
returns `LockTimeout` if it still cannot acquire it. It copies the slice
to a temporary file, appends there, flushes to disk, and moves the
temporary file over the original. Failure leaves the original file
unchanged. Missing `lock/` or `tmp/` directories return
`LockDirectoryNotFound` or `TempDirectoryNotFound`.

## Archiving

`Archive (id)` rewrites the front matter for an active slice. The new
block keeps `identity` and `created`, adds `archived` with the current UTC
time, drops any `append` line, and preserves unknown front matter lines in
their original relative order after the standard fields. The body bytes
are copied unchanged.

Archiving is final; Omm has no unarchive operation. A second archive
returns `SliceAlreadyArchived`, and appends to an archived slice return
`SliceArchived`. Reading metadata of an archived slice still works:
`ReadSliceResult.IsArchived` is true and `ArchivedMeta` holds the id,
identity, creation time, and archive time.

`Archive` uses the same lock, temporary file, flush, and overwrite
commit flow as `Append`.

## Reading metadata

`ReadSliceMeta (id)` returns the slice id, identity, `created`, and
either `append` (active slice) or `archived` (archived slice). It checks
that `id.IsValid` is true (`InvalidUuid`), that the slice file exists
(`SliceNotFound`), that the front matter is valid, and that the identity
still exists in `identities/`.

Slice files larger than 2 MB return `FileTooLarge`. Use
`ReadSliceMetaLarge` for those files; it skips the 2 MB limit but still
rejects files beyond the `uint` offset range (about 4 GB).
`ReadSliceMeta` does not take a lock.

## Links and `omm.map`

`Link.Generate (repository_id, id)` returns
`omm://{repository_id}/s/{uuid}` with no trailing newline. A repository id
is 1 to 50 characters of lowercase ASCII letters, `-`, `.`, and `:`.
Invalid ids return `RepositoryIdInvalid`; an invalid slice id returns
`InvalidUuid`.

`omm.map` lists repositories, one per line, as a repository id, one space,
then arbitrary map info that may contain spaces:

```text
demo /home/you/notes/demo
```

Blank lines are ignored. `Link.ReadMap (root)` returns a frozen
dictionary of all entries. `Link.GetMapInfo (root, repository_id)`
returns one entry's map info. A missing or unusable root returns
`RepositoryNotFound`; an existing root without `omm.map` returns
`MapNotFound`. Malformed lines, a BOM, `\r`, or invalid UTF-8 return
`MapMalformed`; an invalid id returns `RepositoryIdInvalid`; a duplicate
id returns `DuplicateRepositoryId`; a lookup miss returns
`RepositoryIdNotFound`. Reading never throws.

## Limits

- Slice files over 2 MB return `FileTooLarge` on ordinary read, append,
  archive, and metadata paths. `ReadSliceMetaLarge` is the only exception.
- Files beyond the `uint` offset range (about 4 GB) are rejected
  everywhere.
- Configuration files of 2 MB or more return `ConfigTooLarge`.
- Identities are at most 64 bytes.
- Timestamps are 20-byte UTC values with second precision.
- Buffers passed to `Atomic.TryCopyRange` are supplied by the caller;
  `Atomic` does not allocate scratch buffers.

## Writing and locking

All slice updates go through `Atomic`:

1. `Atomic.TryCreate (path)` validates the target path.
2. `Atomic.CreateTemp` creates a new file in `tmp/` with a fresh UUID,
   `FileMode.CreateNew`, and `FileShare.None`.
3. The writer fills the temporary file and flushes it.
4. `Atomic.Commit (temp_path, overwrite)` moves it onto the target with
   `File.Move`. `CreateSlice` passes `overwrite: false`; `Append` and
   `Archive` pass `overwrite: true`.

Locks are files under `lock/` named by the slice UUID. They are created
with `OpenOrCreate` and `FileShare.None`, and they stay on disk after the
call; Omm never deletes them. `Atomic.TryLock` makes one attempt;
`Atomic.Lock` retries up to three times with 10, 20, and 40 ms delays.
A missing `lock/` directory returns `LockDirectoryNotFound`, and a busy
lock returns `Busy`, which repository operations report as `LockTimeout`.
`CreateSlice` does not take a lock; its non-overwrite commit prevents
replacing an existing slice.

`Atomic` does not create directories. `Repository.TryOpen` creates the
root, `lock/`, and `tmp/` directories so normal calls find them.

## Errors and results

Each area has its own error enum: `OpenRepositoryError`,
`CreateSliceError`, `ReadSliceError`, `AppendSliceError`,
`ArchiveSliceError`, `AtomicCreateError`, `AtomicOpenError`, `LockError`,
`TempError`, `CommitError`, `GenerateLinkError`, and `ReadMapError`.
Every enum is `: sbyte`, starts at `None = 1`, and leaves `0` unused for
`default`.

Check `error is not ErrorType.None` and ignore the value slot on failure:
reference slots are `null!` and value slots are `default`. For example:

```csharp
var (repository, open_error) = Repository.TryOpen (path);

if (open_error is not OpenRepositoryError.None) {
  return;
}
```

`CreateSlice` and `ReadSliceResult` bundle the value and error in one
struct. In `ReadSliceResult`, check `Error` first, then use `Meta` when
`IsArchived` is false or `ArchivedMeta` when it is true. Switch on every
known member and let the default arm return `(ErrorType)(-1)` for
unknown values; see the [API reference](api.md) for the full member
lists.

## Next

- [Getting started](guide/start.md) is a short end-to-end tutorial.
- [API reference](api.md) covers every public type and member.
- [Directory map](directory-map.md) describes the repository layout.
