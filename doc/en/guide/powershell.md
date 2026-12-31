---
title: PowerShell module
---

The PowerShell module lives in `src/psmodule/`. It is made of the
module manifest `Omm.psd1`, the module script `Omm.psm1`, and a built
`Omm.dll` placed beside them. Loading the module loads `Omm.dll` and
registers three type accelerators, so PowerShell calls Omm types
directly with `[Type]::Member` syntax. The only exported function is
`Import-Omm`: it takes no arguments and does nothing; calling it exists
only to trigger PowerShell module autoloading and register the
accelerators. It requires PowerShell 7.6 or later because the library
targets `net10.0`. Building `Omm.dll` needs the .NET 10 SDK.

## Install

Publish the library from a repository checkout:

```sh
dotnet publish src/Omm/x.csproj -c Release -o /tmp/omm-publish
```

Copy the three files into `Omm/0.1.0/` under a directory in
`PSModulePath`. The version directory matches `ModuleVersion` in
`Omm.psd1`.

Windows (PowerShell):

```powershell
$dest = Join-Path $HOME 'Documents/PowerShell/Modules/Omm/0.1.0'
dotnet publish src/Omm/x.csproj -c Release -o "$env:TEMP\omm-publish"
$null = New-Item -ItemType Directory -Force -Path $dest
Copy-Item "$env:TEMP\omm-publish\Omm.dll", `
  src/psmodule/Omm.psd1, src/psmodule/Omm.psm1 -Destination $dest
```

Linux (sh):

```sh
dest="$HOME/.local/share/powershell/Modules/Omm/0.1.0"
dotnet publish src/Omm/x.csproj -c Release -o /tmp/omm-publish
mkdir -p "$dest"
cp /tmp/omm-publish/Omm.dll src/psmodule/Omm.psd1 \
  src/psmodule/Omm.psm1 "$dest"
```

Do not import the repository copy directly: `Import-Module
src/psmodule/Omm.psd1` fails because no built `Omm.dll` sits beside
the manifest.

## Load

Call `Import-Omm` once in each shell that needs Omm:

```powershell
Import-Omm
```

The function is exported by the module, so calling it loads the module
from `PSModulePath` and registers the accelerators. Calling it again
in the same session does nothing.

To load Omm in every new shell, add `Import-Omm` to your profile
(`$PROFILE`):

```powershell
Add-Content -Path $PROFILE -Value 'Import-Omm'
```

## Type accelerators

`Get-Command -Module Omm` lists only `Import-Omm`. That is normal.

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
$root = Join-Path ([IO.Path]::GetTempPath()) (
  'omm-demo-' + [Guid]::NewGuid().ToString('N')
)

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
  Remove-Item -LiteralPath $root -Recurse -Force `
    -ErrorAction SilentlyContinue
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
`[OmmSliceAppend]::None`; `[OmmSliceAppend]::None` is the explicit
append mode that adds no suffix.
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

Close every shell that loaded Omm, delete the `Omm` module directory
under `<ModulesPath>`, and remove the `Import-Omm` line from your
profile if you added one.

Windows (PowerShell):

```powershell
Remove-Item -Recurse -Force (
  Join-Path $HOME 'Documents/PowerShell/Modules/Omm'
)
```

Linux (sh):

```sh
rm -rf "$HOME/.local/share/powershell/Modules/Omm"
```

On Windows a loaded `Omm.dll` locks the directory, so close the shells
first. No other directory or module is touched.

## Next

- [Getting started](start.md) walks through one repository end to
  end.
- [Usage](usage.md) explains formats and limits in detail.
- [API reference](../api/index.md) lists every public type and member.
- [Directory map](directory-map.md) describes the repository layout.
