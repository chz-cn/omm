# Omm PowerShell module

This directory contains the PowerShell module for the Omm library.
Loading it puts `Omm.dll` in the PowerShell process and registers three
type accelerators, so Omm types are called directly from PowerShell
with `[Type]::Member` syntax. The module exports one function,
`Import-Omm`: it takes no arguments and does nothing; calling it exists
only to let PowerShell autoload the module and register the
accelerators. Call it once per session, then use the types directly.

## Requirements

- PowerShell 7.6 or later.
- .NET 10 SDK to build `Omm.dll`. A prebuilt `Omm.dll` needs no SDK.

## Install

The module is the two files in this directory (`Omm.psd1` and
`Omm.psm1`) plus the `Omm.dll` built from `src/Omm/x.csproj`. Publish
the library and copy the three files into a directory named `Omm` under
a directory listed in `PSModulePath`, for example
`<Documents>/PowerShell/Modules/Omm/0.1.0/`. The version directory must
match `ModuleVersion` in `Omm.psd1`. Run the install commands below from
the repository root.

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

Do not import the repository copy directly: `Omm.psd1` loads `Omm.dll`
from beside itself, and the repository directory has no built DLL.

## Load

```powershell
Import-Omm
```

`Import-Omm` is exported by the module, so calling it in a shell loads
the module from `PSModulePath`, loads `Omm.dll`, and registers the
three type accelerators. Calling it again in the same session does
nothing.

To load Omm in every new shell, add `Import-Omm` to your profile
(`$PROFILE`), for example:

```powershell
Add-Content -Path $PROFILE -Value 'Import-Omm'
```

If you do not add it, call `Import-Omm` once in each shell that needs
Omm.

## Use from PowerShell

`Get-Command -Module Omm` lists only `Import-Omm`; that is expected.
Use the three type accelerators directly:

- `[OmmRepository]` is `[Omm.Storage.Repository]`.
- `[OmmSliceId]` is `[Omm.Slices.SliceId]`.
- `[OmmSliceAppend]` is `[Omm.Slices.SliceAppend]`.

`Remove-Module Omm` does not remove the loaded types or the
accelerators; they stay available until the PowerShell process exits
because the assembly remains loaded.

### Create, append, and read a slice

An identity is a directory name under `identities/`. It uses lowercase
ASCII letters, `-`, and `.` only, is at most 64 bytes, is not `.`, and
cannot contain `..`. Create `identities/alice` before creating a slice
for it. `Repository.TryOpen` returns a value tuple; read its `.Item1`
and `.Item2` members instead of destructuring.

`CreateSliceAppend(identity, append)` creates a slice in an explicit
append mode, so its `Path` is `$null`. `CreateSliceAppend('alice')` does
the same when the config file supplies a valid `append` style; when the
file or the `append` key is absent, it creates a plain slice whose
`Path` is the slice file path instead. `Append` does not validate or
strip a BOM: the body is written verbatim, so a UTF-8 BOM passed to
`Append` becomes part of the slice body. Pass raw UTF-8 bytes without a
BOM. Only slices created in an append mode accept appends, and the
identity passed to `Append` must match the slice front matter.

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

Close every shell that loaded Omm, delete the module directory, and
remove the `Import-Omm` line from your profile if you added one.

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

## Test

```sh
pwsh -NoProfile -File test/psmodule/run-tests.ps1
```

## Related documentation

- [Omm library README](../Omm/README.md)
- [Getting started](../../doc/en/guide/start.md)
- [Usage](../../doc/en/guide/usage.md)
