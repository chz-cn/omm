---
title: Getting started
---

This tutorial walks through one repository from an empty directory to an
archived slice and a link. Omm stores each slice as one Markdown file and
returns an error enum instead of throwing for expected failures.

## Prepare the repository

Omm can open any directory. Create the repository directory and one
identity directory before you start:

```sh
mkdir -p /home/you/omm-demo/identities/alice
```

An identity is a directory name under `identities/`. It uses lowercase
ASCII letters, digits `0-9`, `-`, and `.` only, is at most 64 bytes, is
not `.`, and cannot contain `..`. Omm creates the `lock/` and `tmp/`
directories when it opens the repository.

## Optional configuration

`CreateSliceAppend (identity)` reads `~/.config/omm/config.yml`, or the
file named by the `OMM_CONFIG` environment variable when it is
non-empty:

```yaml
append: divider
```

The value is `None`, `divider`, or `timestamp`. If the file or the `append`
key is absent, that overload creates a plain slice. Other overloads do not
read the configuration file.

## Open the repository

```csharp
using Omm.Slices;
using Omm.Storage;

var (repository, open_error) = Repository.TryOpen ("/home/you/omm-demo");

if (open_error is not OpenRepositoryError.None) {
  Console.WriteLine (open_error);
  return;
}
```

`TryOpen` validates the path and creates the root, `lock/`, and `tmp/`
directories. It does not create `identities/`.

## Create a slice

Use `CreateSliceAppend` with an explicit append style, or `CreateSlice`
for a plain slice that rejects appends:

```csharp
var created = repository.CreateSliceAppend ("alice", SliceAppend.Divider);

if (created.Error is not CreateSliceError.None) {
  Console.WriteLine (created.Error);
  return;
}

SliceId id = created.Meta.Id;
```

The call fails with `IdentitiesMissing` when `identities/` is absent or
`IdentityNotDefined` when `identities/alice` is missing. Use
`CreateSliceAppend ("alice")` to take the style from the configuration
file.

## Append content

```csharp
var append_error = repository.Append (id, "alice", "first note"u8);

if (append_error is not AppendSliceError.None) {
  Console.WriteLine (append_error);
}
```

`Append` accepts raw bytes and adds `\n\n` before the content. A `divider`
slice adds `\n\n---` after it; a `timestamp` slice adds a UTC quote line
before the rule. Only append-mode slices accept appends. The identity must
match the slice front matter.

## Read metadata

```csharp
var read = repository.ReadSliceMeta (id);

if (read.Error is not ReadSliceError.None) {
  Console.WriteLine (read.Error);
  return;
}

if (read.IsArchived) {
  Console.WriteLine (read.ArchivedMeta.Archived);
}
else {
  Console.WriteLine ($"{read.Meta.Identity} {read.Meta.Created:O}");
}
```

`ReadSliceMeta` returns metadata only, not the body. Open the slice file
under `src/` to read the body. Use `ReadSliceMetaLarge` for files over 2 MiB.

## Archive the slice

```csharp
var archive_error = repository.Archive (id);

if (archive_error is not ArchiveSliceError.None) {
  Console.WriteLine (archive_error);
}
```

Archiving is final. The front matter gains an `archived` timestamp and
loses any `append` field; the body is kept unchanged. Later appends return
`SliceArchived` and a second archive returns `SliceAlreadyArchived`.

## Generate a link

```csharp
var (link, link_error) = Link.Generate ("demo", id);

if (link_error is not GenerateLinkError.None) {
  Console.WriteLine (link_error);
  return;
}

Console.WriteLine (link); // omm://demo/s/<uuid>
```

To map a repository identifier to a path, put one line per repository in
`omm.map` at the repository root:

```text
demo /home/you/notes/demo
```

Then read it with `Link.GetMapInfo ("/home/you/omm-demo", "demo")` or list
all entries with `Link.ReadMap ("/home/you/omm-demo")`.

## Handle errors

Every error enum has `None = 1`. Compare the error with `None`, for
example `open_error is not OpenRepositoryError.None`. Use the value slot
only when the error is `None`, because failure slots are `null!` or
`default`. Errors are returned, never thrown for expected failures.

Use a switch when one operation has several expected failures. List
every known member explicitly and end with a `_` arm that reports
unknown values as `(AppendSliceError)(-1)`:

```csharp
switch (append_error) {
  case AppendSliceError.None:
    break;
  case AppendSliceError.SliceArchived:
  case AppendSliceError.NotAppendMode:
    Console.WriteLine ("this slice cannot take appends");
    break;
  case AppendSliceError.LockTimeout:
    Console.WriteLine ("the slice lock is busy; try again");
    break;
  case AppendSliceError.RepositoryNotFound:
  case AppendSliceError.InvalidUuid:
  case AppendSliceError.SliceNotFound:
  case AppendSliceError.IdentitiesMissing:
  case AppendSliceError.FrontMatterMissing:
  case AppendSliceError.IdentityInvalid:
  case AppendSliceError.IdentityNotDefined:
  case AppendSliceError.IdentityMismatch:
  case AppendSliceError.TimestampInvalid:
  case AppendSliceError.FrontMatterMalformed:
  case AppendSliceError.DuplicateField:
  case AppendSliceError.ArchivedEmpty:
  case AppendSliceError.AppendInvalid:
  case AppendSliceError.ArchivedAppendPresent:
  case AppendSliceError.IoFailure:
  case AppendSliceError.FileTooLarge:
  case AppendSliceError.LockDirectoryNotFound:
  case AppendSliceError.TempDirectoryNotFound:
    Console.WriteLine ($"append failed: {append_error}");
    break;
  case _:
    return (AppendSliceError)(-1);
}
```

## Next

- [Usage](usage.md) explains formats and limits in detail.
- [PowerShell module](powershell.md) installs the module for direct
  calls from PowerShell.
- [API reference](../api/index.md) lists every public type and member.
