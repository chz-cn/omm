---
title: PowerShell module
---

The PowerShell module lives in `src/psmodule/`. Installing it puts
`Omm.dll` next to a small module manifest and registers three type
accelerators so PowerShell calls Omm types directly with
`[Type]::Member` syntax. The module exports no functions. It requires
PowerShell 7.6 or later because the library targets `net10.0`.
Building during install needs the .NET 10 SDK; passing a prebuilt DLL
with `-DllPath` does not need the SDK.

## Install

Run the installer from a repository checkout:

```sh
pwsh -NoProfile -File src/psmodule/install.ps1
```

The installer reads the version from `src/Omm/x.csproj`, checks that
`src/psmodule/Omm.psd1` matches it, builds the library with
`dotnet publish`, and installs it to `<ModulesPath>/Omm/<Version>/`.
The installed folder contains `Omm.psd1`, `Omm.psm1`, `Omm.dll` (or
a fallback `Omm.<hash8>.dll` when the DLL is locked), and
`omm-module.json`. The installer also writes a single `Import-Module`
block between `# >>> omm module >>>` and `# <<< omm module <<<` in
the selected profile. Start a new shell after installing.

Do not import the repository copy directly:

- `Import-Module src/psmodule/Omm.psd1` fails because no built
  `Omm.dll` sits beside the manifest.
- `Import-Module src/psmodule/Omm.psm1` fails because the Omm types
  are not loaded.

Common options:

- `-ModulesPath <dir>` installs into another modules directory.
- `-ProfileScope CurrentUserAllHosts` selects the all-hosts profile
  (`profile.ps1`) instead of the current-host profile.
- `-ProfilePath <file>` writes the block to an explicit profile file.
- `-SkipProfile` does not add or keep a profile block; if an existing
  installation records a profile, its Omm block is removed.
- `-DllPath <file>` installs a prebuilt `Omm.dll` and skips building.
- `-SkipBuild` skips building and requires `-DllPath`.
- `-Configuration <name>` selects the configuration for
  `dotnet publish`.
- `-Force` overwrites an existing installation that does not match.
- `-WhatIf` validates and runs prechecks without building or writing.

See `src/psmodule/README.md` for the exact option validation rules and
option conflicts.

## Type accelerators

`Get-Command -Module Omm` returns nothing. That is normal because the
module exports no functions.

The module registers three type accelerators:

- `[OmmRepository]` is `[Omm.Storage.Repository]`.
- `[OmmSliceId]` is `[Omm.Slices.SliceId]`.
- `[OmmSliceAppend]` is `[Omm.Slices.SliceAppend]`.

`Remove-Module Omm` does not remove the loaded types or the
accelerators; they stay available until the PowerShell process exits
because the assembly remains loaded.

## Create, append, and read a slice

An identity is a directory name under `identities/`. It uses lowercase
ASCII letters, `-`, and `.` only, is at most 64 bytes, is not `.`, and
cannot contain `..`. Create the identity directory before creating a
slice for it. `TryOpen` creates only the repository root, `lock/`, and
`tmp/`; it does not create `identities/`. Methods that return a value
tuple expose `.Item1` and `.Item2` instead of destructuring.

`Append` writes bytes verbatim, so pass a `byte[]` of UTF-8 without a
BOM; a BOM becomes part of the slice body. Only slices created in an
append mode accept appends, and the identity passed to `Append` must
match the slice front matter. A plain slice created by `CreateSlice`
rejects appends.

```powershell
$root = Join-Path ([IO.Path]::GetTempPath()) 'omm-demo'

try {
  $null = [IO.Directory]::CreateDirectory(
    (Join-Path $root 'identities/alice')
  )

  $open = [OmmRepository]::TryOpen($root)
  if ($open.Item2 -ne [Omm.Slices.OpenRepositoryError]::None) {
    throw "open failed: $($open.Item2)"
  }
  $repository = $open.Item1

  $created = $repository.CreateSliceAppend(
    'alice', [OmmSliceAppend]::Divider
  )
  if ($created.Error -ne [Omm.Slices.CreateSliceError]::None) {
    throw "create failed: $($created.Error)"
  }

  $id = $created.Meta.Id
  $content = [Text.UTF8Encoding]::new($false).GetBytes('first note')
  $appendError = $repository.Append($id, 'alice', $content)

  $read = $repository.ReadSliceMeta($id)
  "append: $appendError; identity: $($read.Meta.Identity)"
}
finally {
  Remove-Item -LiteralPath $root -Recurse -Force
}
```

`CreateSliceAppend('alice')` without an explicit style reads
`<profile>/.config/omm/config.yml`, where `<profile>` is the first
non-blank of `HOME`, `USERPROFILE`, and the user profile directory. On
Windows with only `USERPROFILE` set, the file is
`$env:USERPROFILE\.config\omm\config.yml`. Set `OMM_CONFIG` to use
another file, or write `append: divider`, `append: timestamp`, or
`append: None` in the config file. When the file or the `append` key
is absent, the call creates a plain slice.

`CreateSliceAppend(identity, append)` returns a `Path` of `$null`, and
so does `CreateSliceAppend('alice')` when the config file supplies a
valid `append` style. Both create a slice in an explicit append mode.
When the file or the `append` key is absent, `CreateSliceAppend('alice')`
falls back to `CreateSlice`, so `Path` is the slice file path, not
`$null`. For a plain slice, `Meta.Append` is `default` (`0`), not
`SliceAppend.None`; `SliceAppend.None` is the explicit append mode that
adds no suffix.
`Archive($id)` makes a slice read-only and returns an
`ArchiveSliceError`. For an archived slice, `ReadSliceMeta` reports it
through `IsArchived` and `ArchivedMeta`. `ReadSliceMeta` reads metadata
only; read the body from the file under `src/` directly. See
[Usage](usage.md) for file formats and append rules.

## Slice identifiers

`[OmmSliceId]::New.Invoke()` calls the static `New` method that
generates a random version-4 identifier. Write `::New.Invoke()`, not
`::New()`: the latter resolves to a constructor call and silently
yields the default identifier. `TryParse` takes lowercase UUID bytes.

```powershell
$newId = [OmmSliceId]::New.Invoke()
"new id valid: $($newId.IsValid)"
$text = [Text.Encoding]::ASCII.GetBytes($newId.ToString())
$parsed = [OmmSliceId]::TryParse($text)
"parsed matches: $($parsed.Equals($newId))"
```

## Uninstall

Run the uninstaller from a repository checkout:

```sh
pwsh -NoProfile -File src/psmodule/install.ps1 -Uninstall
```

Uninstall removes every installed version under `<ModulesPath>/Omm`
and the profile block recorded in each version's `omm-module.json`
marker. Close every shell that loaded Omm first: when a file is in use
or a marker is invalid, uninstall exits with code 1 without changing
anything. Running it again after a successful uninstall succeeds with
no changes. Uninstall accepts only `-ModulesPath`, `-ProfilePath`,
`-WhatIf`, and `-Confirm`.

## Next

- [Getting started](start.md) walks through one repository end to
  end.
- [Usage](usage.md) explains formats and limits in detail.
- [API reference](../api/index.md) lists every public type and member.
- [Directory map](directory-map.md) describes the repository layout.
