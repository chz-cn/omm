# Omm PowerShell module

This directory contains the PowerShell module for the Omm library. It has
no exported functions: installing it puts `Omm.dll` next to a small module
manifest and registers three type accelerators so the Omm types are used
directly from PowerShell with `[Type]::Member` calls.

## Requirements

- PowerShell 7.6 or later.
- .NET 10 SDK when `install.ps1` builds the library. A prebuilt `Omm.dll`
  passed with `-DllPath` does not need the SDK.

## Install

Run the installer from a checkout of the repository:

```sh
pwsh -NoProfile -File src/psmodule/install.ps1
```

The installer reads the version from `src/Omm/x.csproj`, checks that
`src/psmodule/Omm.psd1` matches it, builds the library with
`dotnet publish`, and installs the module under
`<ModulesPath>/Omm/<Version>/` with `Omm.psd1`, `Omm.psm1`, `Omm.dll`
(or a fallback `Omm.<hash8>.dll` name), and `omm-module.json`. It then adds
an `Import-Module` block to the selected profile so new shells load Omm
automatically. Start a new shell after installing.

Do not import the repository copy directly. `Import-Module
src/psmodule/Omm.psd1` fails because no built `Omm.dll` sits beside the
manifest. `Import-Module src/psmodule/Omm.psm1` also fails without loading
any types: the script checks for the Omm types, finds them missing
because the assembly was never loaded, and throws an error that points
to `install.ps1`. Always install first and import the installed manifest.

Common options:

- `-ModulesPath <dir>`: install into another modules directory.
- `-ProfileScope CurrentUserAllHosts`: write the block to the all-hosts
  profile (`profile.ps1`) instead of the current-host profile.
- `-ProfilePath <file>`: write the block to an explicit profile file.
- `-SkipProfile`: do not add or keep a profile block; if the marker of
  the existing installation for this version is valid and records a
  profile, its Omm block is removed.
- `-DllPath <file>`: install a prebuilt `Omm.dll` and skip building.
- `-SkipBuild`: skip building; requires `-DllPath`.
- `-Configuration <name>`: build configuration for `dotnet publish`.
- `-Force`: overwrite an existing installation that does not match.
- `-WhatIf`: run validation and prechecks without building or writing.

## Option conflicts

- `-ProfilePath` and `-ProfileScope` are mutually exclusive and
  rejected together. `-SkipProfile` is rejected together with either
  of them when it is true; `-SkipProfile:$false` does not trigger a
  conflict and leaves the profile managed normally.
- `-SkipBuild` requires `-DllPath`.
- `-DllPath` cannot be combined with `-Configuration`.
- `-Configuration` must not be empty or whitespace.
- `-DllPath` must be an existing file, not a directory, whose assembly
  name is `Omm`, whose version matches `src/Omm/x.csproj`, and whose
  path is not the installed target DLL.
- `-ProfilePath`, `-ModulesPath`, and `-DllPath` must not be empty or
  whitespace, must not contain a `..` path segment, and must not be a
  root path; `-ProfilePath` and `-DllPath` must not point to an existing
  directory, and `-ModulesPath` must not point to an existing file.
- `-Uninstall` accepts only `-ModulesPath`, `-ProfilePath`, `-WhatIf`,
  and `-Confirm`, plus common parameters; every other install option
  is rejected.

## Profile editing

The installer writes a single `Import-Module` block between
`# >>> omm module >>>` and `# <<< omm module <<<` and keeps the
existing line-ending style. Profiles must be UTF-8 (with or without a
BOM) or UTF-16 LE/BE with a BOM; UTF-32, BOM-less UTF-16, invalid UTF-8,
and NUL bytes are rejected. Profiles that mix CRLF and LF, contain a
lone CR, or have existing syntax errors are rejected without changes.
Uninstall removes the block and the blank separator line that install
added before it.

When the selected profile differs from the profile recorded in the
existing installation marker, including when the default profile changes
with the host or `-ProfileScope`, or when `-SkipProfile` is used, the
installer removes the Omm block from the previously recorded profile
before it records the new marker. Only the Omm marker block and the
blank separator line added before it are removed; user content is left
untouched. A previously recorded profile that no longer exists or has no
Omm block is ignored. A previously recorded profile with invalid or
repeated Omm markers is rejected before the installation changes
anything.

## Use from PowerShell

After the module is imported, `Get-Command -Module Omm` returns nothing;
that is expected because the module exports no functions. Use the three
type accelerators directly:

- `[OmmRepository]` is `[Omm.Storage.Repository]`.
- `[OmmSliceId]` is `[Omm.Slices.SliceId]`.
- `[OmmSliceAppend]` is `[Omm.Slices.SliceAppend]`.

`Remove-Module Omm` does not remove the loaded types or the accelerators;
they stay available until the PowerShell process exits because the
assembly remains loaded.

### Create, append, and read a slice

An identity is a directory name under `identities/`. It uses lowercase
ASCII letters, `-`, and `.` only, is at most 64 bytes, is not `.`, and
cannot contain `..`. Create `identities/alice` before creating a slice for
it. `Repository.TryOpen` returns a value tuple; read its `.Item1` and
`.Item2` members instead of destructuring.

`CreateSliceAppend(identity, append)` creates a slice in an explicit
append mode, so its `Path` is `$null`. `CreateSliceAppend('alice')` does
the same when the config file supplies a valid `append` style; when the
file or the `append` key is absent, it creates a plain slice whose
`Path` is the slice file path instead. `Append` does not validate or
strip a BOM: the body
is written verbatim, so a UTF-8 BOM passed to `Append` becomes part of
the slice body. Pass raw UTF-8 bytes without a BOM. Only slices created
in an append mode accept appends, and the identity passed to `Append`
must match the slice front matter.

<!-- runnable -->
```powershell
$root = Join-Path ([IO.Path]::GetTempPath()) (
  'omm-readme-' + [Guid]::NewGuid().ToString('N')
)
try {
  $null = [IO.Directory]::CreateDirectory((Join-Path $root 'identities/alice'))
  $null = [IO.Directory]::CreateDirectory((Join-Path $root 'identities/bob'))

  $open = [OmmRepository]::TryOpen($root)
  if ($open.Item2 -ne [Omm.Slices.OpenRepositoryError]::None) {
    throw "open failed: $($open.Item2)"
  }
  $repository = $open.Item1

  $created = $repository.CreateSliceAppend('alice', [OmmSliceAppend]::Divider)
  if ($created.Error -ne [Omm.Slices.CreateSliceError]::None) {
    throw "create failed: $($created.Error)"
  }
  "path is null: $($null -eq $created.Path)"
  "create: $($created.Error)"

  $id = $created.Meta.Id
  $content = [Text.UTF8Encoding]::new($false).GetBytes('first note')
  "append: $($repository.Append($id, 'alice', $content))"
  "identity mismatch: $($repository.Append($id, 'bob', $content))"

  $plain = $repository.CreateSlice('alice')
  "plain append: $($repository.Append($plain.Meta.Id, 'alice', $content))"

  $read = $repository.ReadSliceMeta($id)
  if ($read.Error -ne [Omm.Slices.ReadSliceError]::None) {
    throw "read failed: $($read.Error)"
  }
  "read identity: $($read.Meta.Identity)"
  "append style: $($read.Meta.Append)"
  "archived: $($read.IsArchived)"
}
finally {
  Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
```

`CreateSliceAppend('alice')` without an explicit style reads
`<profile>/.config/omm/config.yml`, where `<profile>` is the first
non-blank of the `HOME` environment variable, the `USERPROFILE`
environment variable, and the OS user profile directory. On Windows
with only `USERPROFILE` set, the file is
`$env:USERPROFILE\.config\omm\config.yml`. Set `OMM_CONFIG` to use
another file, or write `append: divider`, `append: timestamp`, or
`append: None` in YAML. When the file or the key is absent, the slice is
created without an append style.

`Meta.Append` on a slice created by `CreateSlice` is `default` (`0`):
there `0` means the slice has no append style and is not in append mode,
so `Append` returns `NotAppendMode`. `[OmmSliceAppend]::None` has value
`1` and is an explicit append mode that adds no suffix; a slice created
with `CreateSliceAppend('alice', [OmmSliceAppend]::None)`, or with
`append: None` in the config file, has `Meta.Append` equal to `None`
(`1`) and accepts appends.

### Archive a slice

`repository.Archive($id)` archives an active slice and returns
`ArchiveSliceError`: `None` on success, `SliceAlreadyArchived` when the
slice was already archived, or another error such as `SliceNotFound`.
Archiving records an `archived` UTC timestamp in the front matter and
drops the `append` field, so a slice created with `CreateSliceAppend`
loses its append mode. An archived slice is read-only: `Append` returns
`SliceArchived`.

`ReadSliceMeta($id)` still succeeds for an archived slice. Check
`IsArchived` on the returned `ReadSliceResult` first: when it is `$true`,
`Meta` is default and `ArchivedMeta` holds an `ArchivedSliceMeta` with
`Id`, `Identity`, `Created`, and `Archived` (it has no `Append`). When
`IsArchived` is `$false`, `Meta` holds the active `SliceMeta` and
`ArchivedMeta` is default.

### Parse and create slice identifiers

`[OmmSliceId]::New.Invoke()` calls the static `New` method that generates
a random version-4 identifier. Write `::New.Invoke()`, not `::New()`:
the latter resolves to a constructor call and silently yields the default
identifier. `TryParse` takes lowercase UUID bytes.

<!-- runnable -->
```powershell
$newId = [OmmSliceId]::New.Invoke()
"new id valid: $($newId.IsValid)"
$text = [Text.Encoding]::ASCII.GetBytes($newId.ToString())
$parsed = [OmmSliceId]::TryParse($text)
"parsed matches: $($parsed.Equals($newId))"
```

## Uninstall

```sh
pwsh -NoProfile -File src/psmodule/install.ps1 -Uninstall
```

Uninstall removes every installed version under `<ModulesPath>/Omm` and
the profile block recorded in each `omm-module.json`. It accepts
`-ModulesPath`, `-ProfilePath` to override the recorded profile,
`-WhatIf`, and `-Confirm`; other install options are rejected. Before
deleting anything it checks every version directory, every `Omm*.dll`
(including fallback `Omm.<hash8>.dll` files), the module files, and the
markers, and exits with code 1 without changes when a file is in use or
a marker is invalid. It refuses to delete anything when a version
directory is a symlink or contains unknown files. Files are removed
before profile blocks and markers, so a failed uninstall can be retried.
Running it again after a successful uninstall succeeds without changes.
Uninstall removes the recorded profile block from each profile file but
never deletes the profile file, so a profile created by the installer
can remain as an empty file. It never removes `<ModulesPath>` or any
parent directory, and it does not delete other modules there.

## DLL locking

Windows does not allow overwriting or deleting a loaded `Omm.dll`. When
the target `Omm.dll` is locked and its content differs, the installer
writes `Omm.<hash8>.dll` instead and points the installed manifest at it.
When a locked `Omm.dll` already has the same content, it is reused. An
old fallback DLL that cannot be deleted is skipped with a warning, and
leftover `Omm.dll.tmp.<id>` files are cleaned up.

A reinstall without `-Force` reuses an existing installation, with or
without `-DllPath`, when the installed `Omm.psm1` and `Omm.psd1` match
the current repository files and the installed DLL matches the
marker's recorded name and SHA-256; with `-DllPath`, the candidate DLL
hash must also equal the marker's SHA-256. Reuse only runs prechecks
and updates the profile; a reuse without `-DllPath` does not rebuild
the DLL. Otherwise the install fails and asks for `-Force`: `-DllPath`
with a different hash, mismatched `Omm.psm1` or `Omm.psd1`, or an
invalid existing installation. Use `-Force` to rebuild or replace the
DLL at the same version, or bump the version in `x.csproj` and
`Omm.psd1`. To install a different prebuilt DLL at the same version,
pass `-DllPath` together with `-Force`.

Start a new shell to pick up a new installation, and close shells that
loaded Omm before uninstalling.

## Test

```sh
pwsh -NoProfile -File src/psmodule/test/run-tests.ps1
```

## Related documentation

- [Omm library README](../Omm/README.md)
- [Getting started](../../doc/en/guide/start.md)
- [Usage](../../doc/en/guide/usage.md)
