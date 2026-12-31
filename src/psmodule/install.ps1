<#
.SYNOPSIS
Installs or uninstalls the Omm PowerShell module.

.DESCRIPTION
Installs the Omm module from this repository into a PowerShell modules
directory and registers its three type accelerators (OmmRepository,
OmmSliceId, OmmSliceAppend) by importing the module. By default the
module is built with dotnet publish and installed under
<ModulesPath>/Omm/<Version>, and an Import-Module block is appended to
the selected profile.

The script never touches the library sources. Use -Uninstall to remove
all installed versions and their profile blocks.

.PARAMETER Uninstall
Removes every installed version of the Omm module and the profile block
recorded in each installation marker. Only -ModulesPath, -ProfilePath,
-WhatIf and -Confirm are accepted in this mode.

.PARAMETER ModulesPath
Target PowerShell modules directory. The module is installed under
<ModulesPath>/Omm/<Version> and removed from there on uninstall.
Defaults to the first user-scoped directory in PSModulePath.

.PARAMETER ProfileScope
Selects the default profile: CurrentUserCurrentHost (default) or
CurrentUserAllHosts.

.PARAMETER ProfilePath
Explicit profile file path. Cannot be combined with -ProfileScope or
-SkipProfile.

.PARAMETER SkipProfile
Does not add or keep a profile block. If a valid marker for this
version records a profile, the Omm block is removed from it.

.PARAMETER SkipBuild
Skips building and requires -DllPath.

.PARAMETER DllPath
Uses an already built Omm.dll instead of running dotnet publish.

.PARAMETER Configuration
Build configuration passed to dotnet publish. Defaults to Release.

.PARAMETER Force
Overwrites an existing installation even when its files or marker do
not match the current build.

.EXAMPLE
pwsh -NoProfile -File src/psmodule/install.ps1

.EXAMPLE
pwsh -NoProfile -File src/psmodule/install.ps1 -WhatIf

.EXAMPLE
pwsh -NoProfile -File src/psmodule/install.ps1 -Uninstall
#>
#Requires -Version 7.6
[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = 'Medium')]
param(
  [switch]$Uninstall,
  [string]$ModulesPath,
  [ValidateSet('CurrentUserCurrentHost', 'CurrentUserAllHosts')]
  [string]$ProfileScope = 'CurrentUserCurrentHost',
  [string]$ProfilePath,
  [switch]$SkipProfile,
  [switch]$SkipBuild,
  [string]$DllPath,
  [string]$Configuration = 'Release',
  [switch]$Force
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:BlockBegin = '# >>> omm module >>>'
$script:BlockEnd = '# <<< omm module <<<'
$script:TempDllPattern = '^Omm\.dll\.tmp\.'
$script:PathComparison = if ($IsWindows) {
  [StringComparison]::OrdinalIgnoreCase
}
else {
  [StringComparison]::Ordinal
}

function Get-NormalizedPathText {
  param([string]$FullPath)
  $trimmed = [IO.Path]::TrimEndingDirectorySeparator($FullPath)
  if ([string]::IsNullOrEmpty($trimmed)) {
    return $FullPath
  }
  return $trimmed
}

function Test-HasParentSegment {
  param([string]$Text)
  $segments = $Text.Split([char[]]@('/', '\'), [StringSplitOptions]::None)
  foreach ($segment in $segments) {
    if ($segment -eq '..') {
      return $true
    }
  }
  return $false
}

function Expand-TildePath {
  param([string]$Path)
  if ($Path -eq '~') {
    return $HOME
  }
  if ($Path.StartsWith('~/') -or $Path.StartsWith('~\')) {
    return [IO.Path]::Combine($HOME, $Path.Substring(2))
  }
  return $Path
}

function Resolve-PathArgument {
  param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][ValidateSet('Directory', 'File')][string]$Kind
  )

  if ([string]::IsNullOrWhiteSpace($Path)) {
    throw "$Name must not be empty."
  }
  if (Test-HasParentSegment $Path) {
    throw "$Name must not contain a '..' path segment: $Path"
  }

  $expandedPath = Expand-TildePath $Path
  $expanded = [Environment]::ExpandEnvironmentVariables($expandedPath)
  if ([string]::IsNullOrWhiteSpace($expanded)) {
    throw "$Name is empty after expansion: $Path"
  }
  if (Test-HasParentSegment $expanded) {
    throw "$Name must not contain a '..' path segment after expansion: $Path"
  }

  try {
    $full = [IO.Path]::GetFullPath($expanded, $PWD.ProviderPath)
  }
  catch {
    throw "$Name is not a valid path: $Path"
  }

  $full = Get-NormalizedPathText $full
  if (Test-IsRootPath $full) {
    throw "$Name must not be a root directory: $Path"
  }

  if ($Kind -eq 'Directory') {
    if ([IO.File]::Exists($full)) {
      throw "$Name points to an existing file, not a directory: $Path"
    }
  }
  else {
    if ([IO.Directory]::Exists($full)) {
      throw "$Name points to an existing directory, not a file: $Path"
    }
  }

  return $full
}

function Test-IsRootPath {
  param([string]$FullPath)
  $root = [IO.Path]::GetPathRoot($FullPath)
  if ([string]::IsNullOrEmpty($root)) {
    return $true
  }
  $trimChars = [char[]]@(
    [IO.Path]::DirectorySeparatorChar,
    [IO.Path]::AltDirectorySeparatorChar
  )
  $trimmedFull = $FullPath.TrimEnd($trimChars)
  $trimmedRoot = $root.TrimEnd($trimChars)
  return [string]::Equals(
    $trimmedFull,
    $trimmedRoot,
    $script:PathComparison
  )
}

function Test-PathInside {
  param([string]$Path, [string]$Directory)
  $separator = [IO.Path]::DirectorySeparatorChar
  $prefix = if ($Directory.EndsWith($separator)) {
    $Directory
  }
  else {
    $Directory + $separator
  }
  return $Path.StartsWith($prefix, $script:PathComparison)
}

function Get-DefaultModulesPath {
  $homeDir = Get-NormalizedPathText ([IO.Path]::GetFullPath($HOME))
  $psHomeDir = Get-NormalizedPathText ([IO.Path]::GetFullPath($PSHOME))
  $raw = [string]$env:PSModulePath

  if (-not [string]::IsNullOrEmpty($raw)) {
    $entries = $raw.Split(
      [char][IO.Path]::PathSeparator,
      [StringSplitOptions]::RemoveEmptyEntries
    )
    foreach ($entry in $entries) {
      $trimmed = $entry.Trim()
      if ($trimmed.Length -eq 0) {
        continue
      }
      try {
        $candidate = Get-NormalizedPathText ([IO.Path]::GetFullPath($trimmed))
      }
      catch {
        continue
      }
      $underHome = Test-PathInside -Path $candidate -Directory $homeDir
      $underPsHome = Test-PathInside -Path $candidate -Directory $psHomeDir
      $sameAsPsHome = [string]::Equals(
        $candidate,
        $psHomeDir,
        $script:PathComparison
      )
      if ($underHome -and -not $underPsHome -and -not $sameAsPsHome) {
        return $candidate
      }
    }
  }

  if ($IsWindows) {
    $docs = [Environment]::GetFolderPath('MyDocuments')
    if ([string]::IsNullOrWhiteSpace($docs)) {
      $docs = [Environment]::GetFolderPath('UserProfile')
    }
    return (Join-Path (Join-Path $docs 'PowerShell') 'Modules')
  }
  return (Join-Path $HOME '.local/share/powershell/Modules')
}

function Get-ProfileProperty {
  param([string]$Name)
  $profileValue = $PROFILE
  if ($null -eq $profileValue) {
    return ''
  }
  $property = $profileValue.PSObject.Properties[$Name]
  if ($null -eq $property -or $null -eq $property.Value) {
    return ''
  }
  return [string]$property.Value
}

function Get-DefaultProfilePath {
  param([string]$Scope)

  $currentHost = Get-ProfileProperty 'CurrentUserCurrentHost'
  $allHosts = Get-ProfileProperty 'CurrentUserAllHosts'
  $profileText = if ($null -ne $PROFILE) { [string]$PROFILE } else { '' }
  $docsDir = ''

  if ($Scope -eq 'CurrentUserAllHosts') {
    if (-not [string]::IsNullOrWhiteSpace($allHosts)) {
      return $allHosts
    }
    $base = if (-not [string]::IsNullOrWhiteSpace($currentHost)) {
      $currentHost
    }
    else {
      $profileText
    }
    if (-not [string]::IsNullOrWhiteSpace($base)) {
      $dir = [IO.Path]::GetDirectoryName($base)
      if (-not [string]::IsNullOrWhiteSpace($dir)) {
        return (Join-Path $dir 'profile.ps1')
      }
    }
    if ($IsWindows) {
      $docsDir = [Environment]::GetFolderPath('MyDocuments')
      if ([string]::IsNullOrWhiteSpace($docsDir)) {
        $docsDir = [Environment]::GetFolderPath('UserProfile')
      }
      return (Join-Path (Join-Path $docsDir 'PowerShell') 'profile.ps1')
    }
    return (Join-Path $HOME '.config/powershell/profile.ps1')
  }

  if (-not [string]::IsNullOrWhiteSpace($currentHost)) {
    return $currentHost
  }
  if (-not [string]::IsNullOrWhiteSpace($profileText)) {
    return $profileText
  }
  if ($IsWindows) {
    $docsDir = [Environment]::GetFolderPath('MyDocuments')
    if ([string]::IsNullOrWhiteSpace($docsDir)) {
      $docsDir = [Environment]::GetFolderPath('UserProfile')
    }
    $dir = Join-Path $docsDir 'PowerShell'
    return (Join-Path $dir 'Microsoft.PowerShell_profile.ps1')
  }
  $dir = Join-Path $HOME '.config/powershell'
  return (Join-Path $dir 'Microsoft.PowerShell_profile.ps1')
}

function ConvertFrom-ExtendedPathText {
  param([string]$Path)
  if ($Path.StartsWith('\??\UNC\') -or $Path.StartsWith('\\?\UNC\')) {
    return '\\' + $Path.Substring(8)
  }
  if ($Path.StartsWith('\??\') -or $Path.StartsWith('\\?\')) {
    return $Path.Substring(4)
  }
  return $Path
}

function Resolve-LinkTargetPath {
  param([string]$LinkPath, [string]$LinkTarget)

  $targetText = ConvertFrom-ExtendedPathText $LinkTarget
  if ([IO.Path]::IsPathFullyQualified($targetText)) {
    return (Get-NormalizedPathText ([IO.Path]::GetFullPath($targetText)))
  }
  $parent = [IO.Path]::GetDirectoryName($LinkPath)
  if ([string]::IsNullOrEmpty($parent)) {
    throw "Cannot resolve relative symbolic link target: $LinkTarget"
  }
  return (
    Get-NormalizedPathText ([IO.Path]::GetFullPath($targetText, $parent))
  )
}

function Resolve-CanonicalPathOnce {
  param([string]$Path)

  $full = Get-NormalizedPathText ([IO.Path]::GetFullPath($Path))
  $root = [IO.Path]::GetPathRoot($full)
  if ([string]::IsNullOrEmpty($root)) {
    return $full
  }
  $separators = [char[]]@(
    [IO.Path]::DirectorySeparatorChar,
    [IO.Path]::AltDirectorySeparatorChar
  )
  $remainder = $full.Substring($root.Length)
  $segments = $remainder.Split(
    $separators,
    [StringSplitOptions]::RemoveEmptyEntries
  )
  $current = $root
  for ($i = 0; $i -lt $segments.Length; $i += 1) {
    $candidate = Join-Path $current $segments[$i]
    $isLast = ($i -eq $segments.Length - 1)
    $info = if ($isLast) {
      [IO.FileInfo]::new($candidate)
    }
    else {
      [IO.DirectoryInfo]::new($candidate)
    }
    $linkTarget = $null
    try {
      $linkTarget = $info.LinkTarget
    }
    catch {
      throw (
        "Cannot read symbolic link target: $candidate " +
        "($($_.Exception.Message))"
      )
    }
    if ($null -eq $linkTarget) {
      $current = $candidate
      continue
    }
    $resolved = $null
    try {
      $target = $info.ResolveLinkTarget($false)
      if ($null -ne $target) {
        $resolved = ConvertFrom-ExtendedPathText $target.FullName
      }
    }
    catch {
      $resolved = $null
    }
    if ($null -eq $resolved) {
      $resolved = Resolve-LinkTargetPath `
        -LinkPath $candidate `
        -LinkTarget $linkTarget
    }
    $current = Get-NormalizedPathText ([IO.Path]::GetFullPath($resolved))
  }
  return (Get-NormalizedPathText $current)
}

function Resolve-CanonicalPathText {
  param([string]$Path)

  $current = Get-NormalizedPathText ([IO.Path]::GetFullPath($Path))
  for ($hop = 0; $hop -lt 63; $hop += 1) {
    $next = Resolve-CanonicalPathOnce -Path $current
    if ([string]::Equals($next, $current, $script:PathComparison)) {
      return $current
    }
    $current = $next
  }
  throw (
    "Cannot resolve symbolic link chain (too many levels or a loop): " +
    "$Path"
  )
}

function Resolve-ProfileTargetPath {
  param([string]$Path)
  $canonical = $null
  try {
    $canonical = Resolve-CanonicalPathText $Path
  }
  catch {
    throw (
      "Cannot resolve profile symbolic link: $Path " +
      "($($_.Exception.Message))"
    )
  }
  if ([IO.Directory]::Exists($canonical)) {
    throw "Profile path points to a directory: $canonical"
  }
  return $canonical
}

function Test-EntryIsLink {
  param([string]$Path)
  try {
    $attributes = [IO.File]::GetAttributes($Path)
    if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
      return $true
    }
    $linkTarget = [IO.FileInfo]::new($Path).LinkTarget
    return $null -ne $linkTarget
  }
  catch {
    return $true
  }
}

function Test-BytesEqual {
  param([byte[]]$Left, [byte[]]$Right)
  if ($null -eq $Left -or $null -eq $Right) {
    return $false
  }
  if ($Left.Length -ne $Right.Length) {
    return $false
  }
  for ($i = 0; $i -lt $Left.Length; $i += 1) {
    if ($Left[$i] -ne $Right[$i]) {
      return $false
    }
  }
  return $true
}

function ConvertFrom-StrictUtf8Bytes {
  param([byte[]]$Bytes, [int]$Offset, [string]$Path)
  for ($i = $Offset; $i -lt $Bytes.Length; $i += 1) {
    if ($Bytes[$i] -eq 0) {
      throw "Profile contains NUL bytes; encoding is not supported: $Path"
    }
  }
  try {
    $encoding = [Text.UTF8Encoding]::new($false, $true)
    return $encoding.GetString($Bytes, $Offset, $Bytes.Length - $Offset)
  }
  catch {
    throw "Profile is not valid UTF-8: $Path"
  }
}

function ConvertFrom-StrictUtf16Bytes {
  param(
    [byte[]]$Bytes,
    [int]$Offset,
    [bool]$BigEndian,
    [string]$Path
  )
  if ((($Bytes.Length - $Offset) % 2) -ne 0) {
    throw "Profile UTF-16 content length is not even: $Path"
  }
  $encoding = [Text.UnicodeEncoding]::new($BigEndian, $false, $true)
  try {
    $text = $encoding.GetString($Bytes, $Offset, $Bytes.Length - $Offset)
  }
  catch {
    throw "Profile is not valid UTF-16: $Path"
  }
  if ($text.IndexOf([char]0) -ge 0) {
    throw "Profile contains NUL characters; encoding is not supported: $Path"
  }
  return $text
}

function Get-TextEol {
  param([string]$Text, [string]$Path)
  $hasCrLf = $false
  $hasLf = $false
  $index = 0
  while ($index -lt $Text.Length) {
    $ch = $Text[$index]
    if ($ch -eq "`r") {
      if ($index + 1 -lt $Text.Length -and $Text[$index + 1] -eq "`n") {
        $hasCrLf = $true
        $index += 2
        continue
      }
      throw "Profile contains a lone CR line ending: $Path"
    }
    if ($ch -eq "`n") {
      $hasLf = $true
    }
    $index += 1
  }
  if ($hasCrLf -and $hasLf) {
    throw "Profile mixes CRLF and LF line endings: $Path"
  }
  if ($hasCrLf) {
    return "`r`n"
  }
  return "`n"
}

function Read-ProfileDocument {
  param([string]$Path)
  if (-not [IO.File]::Exists($Path)) {
    return [pscustomobject]@{
      Exists = $false
      Encoding = 'None'
      Eol = "`n"
      Text = ''
      Bytes = [byte[]]@()
    }
  }

  $bytes = [IO.File]::ReadAllBytes($Path)
  $isUtf32Le = $bytes.Length -ge 4 `
    -and $bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE `
    -and $bytes[2] -eq 0x00 -and $bytes[3] -eq 0x00
  $isUtf32Be = $bytes.Length -ge 4 `
    -and $bytes[0] -eq 0x00 -and $bytes[1] -eq 0x00 `
    -and $bytes[2] -eq 0xFE -and $bytes[3] -eq 0xFF
  if ($isUtf32Le -or $isUtf32Be) {
    throw "Profile uses an unsupported encoding (UTF-32): $Path"
  }

  $kind = 'None'
  if ($bytes.Length -ge 3 `
    -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
    $kind = 'Utf8Bom'
    $text = ConvertFrom-StrictUtf8Bytes -Bytes $bytes -Offset 3 -Path $Path
  }
  elseif (
    $bytes.Length -ge 2 -and
    $bytes[0] -eq 0xFF -and
    $bytes[1] -eq 0xFE
  ) {
    $kind = 'Utf16Le'
    $text = ConvertFrom-StrictUtf16Bytes `
      -Bytes $bytes `
      -Offset 2 `
      -BigEndian $false `
      -Path $Path
  }
  elseif (
    $bytes.Length -ge 2 -and
    $bytes[0] -eq 0xFE -and
    $bytes[1] -eq 0xFF
  ) {
    $kind = 'Utf16Be'
    $text = ConvertFrom-StrictUtf16Bytes `
      -Bytes $bytes `
      -Offset 2 `
      -BigEndian $true `
      -Path $Path
  }
  else {
    $text = ConvertFrom-StrictUtf8Bytes -Bytes $bytes -Offset 0 -Path $Path
  }

  $eol = Get-TextEol -Text $text -Path $Path
  return [pscustomobject]@{
    Exists = $true
    Encoding = $kind
    Eol = $eol
    Text = $text
    Bytes = $bytes
  }
}

function ConvertTo-ProfileBytes {
  param([string]$Text, [string]$EncodingKind)

  switch ($EncodingKind) {
    'None' {
      $body = [Text.UTF8Encoding]::new($false).GetBytes($Text)
      return ,$body
    }
    'Utf8Bom' {
      $body = [Text.UTF8Encoding]::new($false).GetBytes($Text)
      $output = [byte[]]::new($body.Length + 3)
      $output[0] = 0xEF
      $output[1] = 0xBB
      $output[2] = 0xBF
      [Array]::Copy($body, 0, $output, 3, $body.Length)
      return ,$output
    }
    'Utf16Le' {
      $body = [Text.Encoding]::Unicode.GetBytes($Text)
      $output = [byte[]]::new($body.Length + 2)
      $output[0] = 0xFF
      $output[1] = 0xFE
      [Array]::Copy($body, 0, $output, 2, $body.Length)
      return ,$output
    }
    'Utf16Be' {
      $body = [Text.Encoding]::BigEndianUnicode.GetBytes($Text)
      $output = [byte[]]::new($body.Length + 2)
      $output[0] = 0xFE
      $output[1] = 0xFF
      [Array]::Copy($body, 0, $output, 2, $body.Length)
      return ,$output
    }
    default {
      throw "Unsupported profile encoding: $EncodingKind"
    }
  }
}

function Split-TextLines {
  param([string]$Text)
  $lines = [Collections.Generic.List[object]]::new()
  $length = $Text.Length
  $index = 0
  while ($index -lt $length) {
    $start = $index
    while ($index -lt $length `
      -and $Text[$index] -ne "`n" -and $Text[$index] -ne "`r") {
      $index += 1
    }
    $content = $Text.Substring($start, $index - $start)
    $eol = ''
    if ($index -lt $length) {
      if ($Text[$index] -eq "`r") {
        $eol = "`r`n"
        $index += 2
      }
      else {
        $eol = "`n"
        $index += 1
      }
    }
    $lines.Add([pscustomobject]@{ Text = $content; Eol = $eol })
  }
  return $lines.ToArray()
}

function Join-TextLines {
  param($Lines)
  $builder = [Text.StringBuilder]::new()
  foreach ($line in $Lines) {
    $null = $builder.Append($line.Text)
    $null = $builder.Append($line.Eol)
  }
  return $builder.ToString()
}

function Get-BlockLines {
  param([string]$Psd1Path, [string]$Eol)
  $escaped = $Psd1Path.Replace("'", "''")
  return @(
    [pscustomobject]@{ Text = $script:BlockBegin; Eol = $Eol }
    [pscustomobject]@{
      Text = "Import-Module '$escaped' -ErrorAction Stop"
      Eol = $Eol
    }
    [pscustomobject]@{ Text = $script:BlockEnd; Eol = $Eol }
  )
}

function Get-BlockInfo {
  param($Lines)
  $beginIndex = -1
  $endIndex = -1
  $beginCount = 0
  $endCount = 0
  for ($i = 0; $i -lt $Lines.Count; $i += 1) {
    if ($Lines[$i].Text -ceq $script:BlockBegin) {
      $beginCount += 1
      if ($beginIndex -lt 0) {
        $beginIndex = $i
      }
    }
    elseif ($Lines[$i].Text -ceq $script:BlockEnd) {
      $endCount += 1
      if ($endIndex -lt 0) {
        $endIndex = $i
      }
    }
  }
  return [pscustomobject]@{
    BeginCount = $beginCount
    EndCount = $endCount
    BeginIndex = $beginIndex
    EndIndex = $endIndex
  }
}

function Assert-BlockValid {
  param($Info, [string]$Path)
  if ($Info.BeginCount -eq 0 -and $Info.EndCount -eq 0) {
    return $false
  }
  if ($Info.BeginCount -ne 1 -or $Info.EndCount -ne 1) {
    throw "Omm markers in the profile are unpaired or repeated: $Path"
  }
  if ($Info.BeginIndex -ge $Info.EndIndex) {
    throw "Omm markers in the profile are in the wrong order: $Path"
  }
  return $true
}

function Test-OldImportPresent {
  param($Lines, [int]$BlockBegin = -1, [int]$BlockEnd = -1)
  for ($i = 0; $i -lt $Lines.Count; $i += 1) {
    if ($BlockBegin -ge 0 -and $i -ge $BlockBegin -and $i -le $BlockEnd) {
      continue
    }
    $pattern = '^\s*Import-Module\s+[''"]?Omm(\.psd1)?[''"]?(\s|$)'
    if ($Lines[$i].Text -match $pattern) {
      return $true
    }
  }
  return $false
}

function Get-ProfileInstallPlan {
  param([string]$ProfilePath, [string]$Psd1Path)

  $target = Resolve-ProfileTargetPath $ProfilePath
  $document = Read-ProfileDocument $target
  $eol = $document.Eol
  $lines = @(Split-TextLines $document.Text)
  $info = Get-BlockInfo $lines
  $hasBlock = Assert-BlockValid -Info $info -Path $ProfilePath
  $blockBegin = if ($hasBlock) { $info.BeginIndex } else { -1 }
  $blockEnd = if ($hasBlock) { $info.EndIndex } else { -1 }

  $hasOldImport = Test-OldImportPresent `
    -Lines $lines `
    -BlockBegin $blockBegin `
    -BlockEnd $blockEnd
  if ($hasOldImport) {
    Write-Warning (
      'Old Import-Module Omm line found in profile; not removed ' +
      "automatically: $ProfilePath"
    )
  }

  $newLines = [Collections.Generic.List[object]]::new()

  if ($hasBlock) {
    for ($i = 0; $i -lt $info.BeginIndex; $i += 1) {
      $newLines.Add($lines[$i])
    }
    $blockAtEnd = ($info.EndIndex -eq $lines.Count - 1)
    $hadTrailingNewline = ($lines[$info.EndIndex].Eol -ne '')
    $block = @(Get-BlockLines -Psd1Path $Psd1Path -Eol $eol)
    if ($blockAtEnd -and -not $hadTrailingNewline) {
      $block[2].Eol = ''
    }
    foreach ($line in $block) {
      $newLines.Add($line)
    }
    for ($i = $info.EndIndex + 1; $i -lt $lines.Count; $i += 1) {
      $newLines.Add($lines[$i])
    }
  }
  elseif ($lines.Count -eq 0) {
    $block = @(Get-BlockLines -Psd1Path $Psd1Path -Eol $eol)
    foreach ($line in $block) {
      $newLines.Add($line)
    }
  }
  else {
    foreach ($line in $lines) {
      $newLines.Add(
        [pscustomobject]@{ Text = $line.Text; Eol = $line.Eol }
      )
    }
    $hadTrailingNewline = ($newLines[$newLines.Count - 1].Eol -ne '')
    if (-not $hadTrailingNewline) {
      $last = $newLines[$newLines.Count - 1]
      $newLines[$newLines.Count - 1] = [pscustomobject]@{
        Text = $last.Text
        Eol = $eol
      }
    }
    $newLines.Add([pscustomobject]@{ Text = ''; Eol = $eol })
    $block = @(Get-BlockLines -Psd1Path $Psd1Path -Eol $eol)
    if (-not $hadTrailingNewline) {
      $block[2].Eol = ''
    }
    foreach ($line in $block) {
      $newLines.Add($line)
    }
  }

  $newText = Join-TextLines $newLines
  $tokens = $null
  $errors = $null
  $null = [Management.Automation.Language.Parser]::ParseInput(
    $newText,
    [ref]$tokens,
    [ref]$errors
  )
  if ($null -ne $errors -and $errors.Count -gt 0) {
    throw "Profile syntax check failed: $($errors[0].Message)"
  }
  $newBytes = ConvertTo-ProfileBytes `
    -Text $newText `
    -EncodingKind $document.Encoding
  $bytesEqual = Test-BytesEqual $newBytes $document.Bytes
  $changed = (-not $document.Exists) -or (-not $bytesEqual)
  return [pscustomobject]@{
    TargetPath = $target
    Exists = $document.Exists
    Encoding = $document.Encoding
    Changed = $changed
    OldBytes = $document.Bytes
    NewBytes = $newBytes
    NewText = $newText
  }
}

function Get-ProfileRemovePlan {
  param([string]$ProfilePath)

  $target = Resolve-ProfileTargetPath $ProfilePath
  if (-not [IO.File]::Exists($target)) {
    return [pscustomobject]@{
      TargetPath = $target
      Exists = $false
      Changed = $false
      OldBytes = [byte[]]@()
      NewBytes = [byte[]]@()
      NewText = ''
    }
  }

  $document = Read-ProfileDocument $target
  $lines = @(Split-TextLines $document.Text)
  $info = Get-BlockInfo $lines
  $hasBlock = Assert-BlockValid -Info $info -Path $ProfilePath
  if (-not $hasBlock) {
    return [pscustomobject]@{
      TargetPath = $target
      Exists = $true
      Changed = $false
      OldBytes = $document.Bytes
      NewBytes = $document.Bytes
      NewText = $document.Text
    }
  }

  $blockAtEnd = ($info.EndIndex -eq $lines.Count - 1)
  $blockTrailing = ($lines[$info.EndIndex].Eol -ne '')
  $removeFrom = $info.BeginIndex
  $hadSeparator = $false
  if ($info.BeginIndex -gt 0) {
    $previous = $lines[$info.BeginIndex - 1]
    if ($previous.Text.Length -eq 0 -and $previous.Eol -ne '') {
      $removeFrom = $info.BeginIndex - 1
      $hadSeparator = $true
    }
  }

  $newLines = [Collections.Generic.List[object]]::new()
  for ($i = 0; $i -lt $removeFrom; $i += 1) {
    $newLines.Add($lines[$i])
  }
  for ($i = $info.EndIndex + 1; $i -lt $lines.Count; $i += 1) {
    $newLines.Add($lines[$i])
  }

  if ($hadSeparator -and $blockAtEnd -and -not $blockTrailing `
    -and $newLines.Count -gt 0) {
    $last = $newLines[$newLines.Count - 1]
    if ($last.Eol -ne '') {
      $newLines[$newLines.Count - 1] = [pscustomobject]@{
        Text = $last.Text
        Eol = ''
      }
    }
  }

  $newText = Join-TextLines $newLines
  $newBytes = ConvertTo-ProfileBytes `
    -Text $newText `
    -EncodingKind $document.Encoding
  $changed = -not (Test-BytesEqual $newBytes $document.Bytes)
  return [pscustomobject]@{
    TargetPath = $target
    Exists = $true
    Changed = $changed
    OldBytes = $document.Bytes
    NewBytes = $newBytes
    NewText = $newText
  }
}

function Write-ProfilePlan {
  param($Plan)
  if (-not $Plan.Changed) {
    return
  }

  $target = $Plan.TargetPath
  $targetLink = $null
  try {
    $targetLink = [IO.FileInfo]::new($target).LinkTarget
  }
  catch {
    throw (
      "Cannot inspect profile target: $target " +
      "($($_.Exception.Message))"
    )
  }
  if ($null -ne $targetLink) {
    throw (
      'Refusing to replace symbolic link or reparse point: ' + $target
    )
  }
  $directory = [IO.Path]::GetDirectoryName($target)
  if ([string]::IsNullOrEmpty($directory)) {
    throw "Profile path has no parent directory: $target"
  }
  if (-not [IO.Directory]::Exists($directory)) {
    $null = [IO.Directory]::CreateDirectory($directory)
  }

  $tempPath = Join-Path $directory (
    '.omm-profile-' + [Guid]::NewGuid().ToString('N') + '.tmp'
  )
  try {
    [IO.File]::WriteAllBytes($tempPath, $Plan.NewBytes)
    $tokens = $null
    $errors = $null
    $parser = [Management.Automation.Language.Parser]
    $null = $parser::ParseFile($tempPath, [ref]$tokens, [ref]$errors)
    if ($null -ne $errors -and $errors.Count -gt 0) {
      throw "Profile syntax check failed: $($errors[0].Message)"
    }
    [IO.File]::Move($tempPath, $target, $true)
  }
  finally {
    if ([IO.File]::Exists($tempPath)) {
      Remove-Item -LiteralPath $tempPath -Force -ErrorAction SilentlyContinue
    }
  }
}

function Get-Sha256Hex {
  param([string]$Path)
  $bytes = [IO.File]::ReadAllBytes($Path)
  return Get-BytesSha256Hex -Bytes $bytes
}

function Get-BytesSha256Hex {
  param([byte[]]$Bytes)
  $hash = [Security.Cryptography.SHA256]::HashData($Bytes)
  return [Convert]::ToHexString($hash).ToLowerInvariant()
}

function ConvertTo-StableVersion {
  param([string]$VersionText, [string]$Source)
  if ([string]::IsNullOrWhiteSpace($VersionText)) {
    throw "$Source version is empty."
  }
  if ($VersionText.Contains('-') -or $VersionText.Contains('+')) {
    throw (
      "Prerelease versions are not supported: $Source version " +
      "'$VersionText' contains prerelease or build metadata."
    )
  }
  if ($VersionText -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
    throw (
      "Invalid version: $Source version '$VersionText' must be " +
      'MAJOR.MINOR.PATCH or four numeric parts.'
    )
  }
  $parts = $VersionText.Split('.')
  $numbers = [int[]]::new(4)
  for ($i = 0; $i -lt $parts.Length; $i += 1) {
    $value = 0
    if (-not [int]::TryParse($parts[$i], [ref]$value)) {
      throw (
        "Invalid version: a segment of $Source version " +
        "'$VersionText' is out of range."
      )
    }
    $numbers[$i] = $value
  }
  return [Version]::new($numbers[0], $numbers[1], $numbers[2], $numbers[3])
}

function Read-RepoVersion {
  param([string]$CsprojPath)
  if (-not [IO.File]::Exists($CsprojPath)) {
    throw (
      'Repository project file not found (install.ps1 must live in ' +
      "src/psmodule in the repository): $CsprojPath"
    )
  }
  try {
    [xml]$xml = [IO.File]::ReadAllText($CsprojPath)
  }
  catch {
    throw "Cannot parse project file: $CsprojPath"
  }
  $nodes = $xml.SelectNodes('/Project/PropertyGroup/Version')
  if ($null -eq $nodes -or $nodes.Count -ne 1) {
    throw "Project file must contain exactly one <Version>: $CsprojPath"
  }
  $versionText = $nodes[0].InnerText.Trim()
  $version = ConvertTo-StableVersion `
    -VersionText $versionText `
    -Source 'x.csproj'
  return [pscustomobject]@{ Text = $versionText; Version = $version }
}

function Test-PowerShellVersionSupported {
  param([string]$VersionText)
  $parsed = $null
  if (-not [Version]::TryParse($VersionText, [ref]$parsed)) {
    return $false
  }
  return $parsed -ge [Version]'7.6'
}

function Read-RepoModuleData {
  param([string]$Psd1Path, [string]$VersionText)

  if (-not [IO.File]::Exists($Psd1Path)) {
    throw "Repository module manifest not found: $Psd1Path"
  }
  try {
    $data = Import-PowerShellDataFile -LiteralPath $Psd1Path
  }
  catch {
    throw "Cannot read repository Omm.psd1: $($_.Exception.Message)"
  }
  if ($data -isnot [Collections.IDictionary]) {
    throw "Repository Omm.psd1 is not a valid data file: $Psd1Path"
  }

  if (-not $data.ContainsKey('ModuleVersion')) {
    throw 'Repository Omm.psd1 does not define ModuleVersion.'
  }
  $moduleVersion = [string]$data['ModuleVersion']
  if ($moduleVersion -cne $VersionText) {
    throw (
      "Repository Omm.psd1 ModuleVersion '$moduleVersion' does not " +
      "match x.csproj Version '$VersionText'."
    )
  }

  if (-not $data.ContainsKey('RequiredAssemblies')) {
    throw 'Repository Omm.psd1 does not define RequiredAssemblies.'
  }
  $assemblies = @($data['RequiredAssemblies'])
  if ($assemblies.Count -ne 1 -or [string]$assemblies[0] -cne 'Omm.dll') {
    throw "Repository Omm.psd1 RequiredAssemblies must be @('Omm.dll')."
  }

  if (-not $data.ContainsKey('PowerShellVersion')) {
    throw 'Repository Omm.psd1 does not define PowerShellVersion.'
  }
  $requiredPowerShell = [string]$data['PowerShellVersion']
  if (-not (Test-PowerShellVersionSupported $requiredPowerShell)) {
    throw (
      "Repository Omm.psd1 PowerShellVersion '$requiredPowerShell' " +
      'must be a valid version 7.6 or later.'
    )
  }

  $exportKeys = @(
    'FunctionsToExport'
    'CmdletsToExport'
    'VariablesToExport'
    'AliasesToExport'
  )
  foreach ($key in $exportKeys) {
    if (-not $data.ContainsKey($key)) {
      throw "Repository Omm.psd1 does not define $key."
    }
    if (@($data[$key]).Count -ne 0) {
      throw "Repository Omm.psd1 must leave $key empty."
    }
  }

  return $data
}

function Test-InstalledPsd1 {
  param([string]$Psd1Path, [string]$VersionText, [string]$DllName)
  if (-not [IO.File]::Exists($Psd1Path)) {
    return $false
  }
  try {
    $data = Import-PowerShellDataFile -LiteralPath $Psd1Path
  }
  catch {
    return $false
  }
  if ($data -isnot [Collections.IDictionary]) {
    return $false
  }
  if (-not $data.ContainsKey('RootModule')) {
    return $false
  }
  if ([string]$data['RootModule'] -cne 'Omm.psm1') {
    return $false
  }
  if (-not $data.ContainsKey('ModuleVersion')) {
    return $false
  }
  if ([string]$data['ModuleVersion'] -cne $VersionText) {
    return $false
  }
  if (-not $data.ContainsKey('PowerShellVersion')) {
    return $false
  }
  $installedPowerShell = [string]$data['PowerShellVersion']
  if (-not (Test-PowerShellVersionSupported $installedPowerShell)) {
    return $false
  }
  if (-not $data.ContainsKey('RequiredAssemblies')) {
    return $false
  }
  $assemblies = @($data['RequiredAssemblies'])
  if ($assemblies.Count -ne 1) {
    return $false
  }
  if ([string]$assemblies[0] -cne $DllName) {
    return $false
  }
  $exportKeys = @(
    'FunctionsToExport'
    'CmdletsToExport'
    'VariablesToExport'
    'AliasesToExport'
  )
  foreach ($key in $exportKeys) {
    if (-not $data.ContainsKey($key)) {
      return $false
    }
    if (@($data[$key]).Count -ne 0) {
      return $false
    }
  }
  return $true
}

function New-InstalledPsd1Text {
  param(
    [string]$RepoPsd1Text,
    [string]$VersionText,
    [string]$DllName
  )

  $versionPattern = "(?m)^([ \t]*ModuleVersion[ \t]*=[ \t]*)'[^'\r\n]*'"
  if ([regex]::Matches($RepoPsd1Text, $versionPattern).Count -ne 1) {
    throw (
      "Repository Omm.psd1 must contain exactly one " +
      "ModuleVersion = '...' line."
    )
  }
  $replacement = '${1}' + "'" + $VersionText + "'"
  $text = [regex]::Replace($RepoPsd1Text, $versionPattern, $replacement)

  $assemblyPattern = (
    "(?m)^([ \t]*RequiredAssemblies[ \t]*=[ \t]*)" +
    '@\([^)\r\n]*\)'
  )
  if ([regex]::Matches($text, $assemblyPattern).Count -ne 1) {
    throw (
      'Repository Omm.psd1 must contain exactly one ' +
      'RequiredAssemblies = @(...) line.'
    )
  }
  $assemblyReplacement = '${1}' + "@('" + $DllName + "')"
  $text = [regex]::Replace($text, $assemblyPattern, $assemblyReplacement)
  return $text
}

function Read-OmmMarker {
  param([string]$MarkerPath, [string]$ExpectedVersion)

  if (-not [IO.File]::Exists($MarkerPath)) {
    return $null
  }
  try {
    $text = [IO.File]::ReadAllText(
      $MarkerPath,
      [Text.UTF8Encoding]::new($false, $true)
    )
    $data = $text | ConvertFrom-Json -AsHashtable -ErrorAction Stop
  }
  catch {
    return $null
  }
  if ($data -isnot [Collections.IDictionary]) {
    return $null
  }

  $requiredKeys = @(
    'schema'
    'module'
    'version'
    'installId'
    'dll'
    'dllSha256'
    'profilePath'
  )
  foreach ($key in $requiredKeys) {
    if (-not $data.ContainsKey($key)) {
      return $null
    }
  }

  $schema = $data['schema']
  if (-not ($schema -is [int] -or $schema -is [long])) {
    return $null
  }
  if ([long]$schema -ne 1) {
    return $null
  }
  if ([string]$data['module'] -cne 'Omm') {
    return $null
  }
  if ([string]$data['version'] -cne $ExpectedVersion) {
    return $null
  }

  $installId = [string]$data['installId']
  $parsedGuid = [Guid]::Empty
  if (-not [Guid]::TryParse($installId, [ref]$parsedGuid)) {
    return $null
  }
  if ($parsedGuid -eq [Guid]::Empty) {
    return $null
  }

  $dllName = [string]$data['dll']
  if ($dllName -notmatch '^Omm(\.[0-9a-f]{8})?\.dll$') {
    return $null
  }

  $dllSha256 = [string]$data['dllSha256']
  if ($dllSha256 -notmatch '^[0-9a-f]{64}$') {
    return $null
  }

  $profilePathValue = $data['profilePath']
  if ($null -ne $profilePathValue) {
    if ($profilePathValue -isnot [string]) {
      return $null
    }
    $profilePathValue = [string]$profilePathValue
    if ([string]::IsNullOrWhiteSpace($profilePathValue)) {
      return $null
    }
    if (-not [IO.Path]::IsPathFullyQualified($profilePathValue)) {
      return $null
    }
  }
  else {
    $profilePathValue = $null
  }

  return [pscustomobject]@{
    Schema = 1
    Version = [string]$data['version']
    InstallId = $installId
    Dll = $dllName
    DllSha256 = $dllSha256
    ProfilePath = $profilePathValue
  }
}

function Write-OmmMarker {
  param(
    [string]$MarkerPath,
    [string]$VersionText,
    [string]$InstallId,
    [string]$DllName,
    [string]$DllSha256,
    $ProfilePath
  )

  $profileValue = $null
  if ($null -ne $ProfilePath) {
    $profileValue = [string]$ProfilePath
  }
  $data = [ordered]@{
    schema = 1
    module = 'Omm'
    version = $VersionText
    installId = $InstallId
    dll = $DllName
    dllSha256 = $DllSha256
    profilePath = $profileValue
  }
  $json = ($data | ConvertTo-Json -Depth 4).Replace("`r`n", "`n") + "`n"
  [IO.File]::WriteAllText(
    $MarkerPath,
    $json,
    [Text.UTF8Encoding]::new($false)
  )
}

function Get-InstalledState {
  param([string]$TargetDir, [string]$VersionText)

  $markerPath = Join-Path $TargetDir 'omm-module.json'
  $marker = Read-OmmMarker `
    -MarkerPath $markerPath `
    -ExpectedVersion $VersionText
  if ($null -eq $marker) {
    return $null
  }
  $dllPath = Join-Path $TargetDir $marker.Dll
  if (-not [IO.File]::Exists($dllPath)) {
    return $null
  }
  try {
    $actualHash = Get-Sha256Hex $dllPath
  }
  catch {
    return $null
  }
  if ($actualHash -cne $marker.DllSha256) {
    return $null
  }
  $psm1Path = Join-Path $TargetDir 'Omm.psm1'
  if (-not [IO.File]::Exists($psm1Path)) {
    return $null
  }
  $psd1Path = Join-Path $TargetDir 'Omm.psd1'
  $psd1Valid = Test-InstalledPsd1 `
    -Psd1Path $psd1Path `
    -VersionText $VersionText `
    -DllName $marker.Dll
  if (-not $psd1Valid) {
    return $null
  }
  return $marker
}

function Test-CandidateDll {
  param(
    [string]$DllPath,
    [Version]$ExpectedVersion,
    [string]$VersionText
  )
  try {
    $assemblyName = [Reflection.AssemblyName]::GetAssemblyName($DllPath)
  }
  catch {
    throw "Candidate DLL is not a valid .NET assembly: $DllPath"
  }
  if ($assemblyName.Name -cne 'Omm') {
    throw (
      "Candidate DLL assembly name is '$($assemblyName.Name)', " +
      "not 'Omm': $DllPath"
    )
  }
  $version = $assemblyName.Version
  if ($null -eq $version) {
    throw "Candidate DLL is missing an assembly version: $DllPath"
  }
  $build = if ($version.Build -lt 0) { 0 } else { $version.Build }
  $revision = if ($version.Revision -lt 0) { 0 } else { $version.Revision }
  $normalized = [Version]::new(
    $version.Major,
    $version.Minor,
    $build,
    $revision
  )
  if (-not $normalized.Equals($ExpectedVersion)) {
    throw (
      "Candidate DLL version $normalized does not match x.csproj " +
      "version $VersionText ($ExpectedVersion): $DllPath"
    )
  }
}

function Test-ExclusiveWritable {
  param([string]$Path)
  try {
    $stream = [IO.File]::Open(
      $Path,
      [IO.FileMode]::Open,
      [IO.FileAccess]::ReadWrite,
      [IO.FileShare]::None
    )
    $stream.Dispose()
    return $true
  }
  catch [IO.IOException] {
    return $false
  }
  catch [UnauthorizedAccessException] {
    return $false
  }
}

function Remove-StaleTargetTemps {
  param([string]$TargetDir)
  if (-not [IO.Directory]::Exists($TargetDir)) {
    return
  }
  foreach ($entry in @([IO.Directory]::EnumerateFiles($TargetDir))) {
    $name = [IO.Path]::GetFileName($entry)
    if ($name -cnotmatch ($script:TempDllPattern + '[^\\/]+$')) {
      continue
    }
    try {
      [IO.File]::Delete($entry)
    }
    catch {
      throw (
        "Cannot clean up a stale temporary file (it may be in use): " +
        "$entry. Close the process using it and retry."
      )
    }
  }
}

function Write-TargetDll {
  param([string]$TargetDir, [byte[]]$DllBytes, [string]$Hash)

  $defaultPath = Join-Path $TargetDir 'Omm.dll'
  if (-not [IO.File]::Exists($defaultPath)) {
    [IO.File]::WriteAllBytes($defaultPath, $DllBytes)
    return 'Omm.dll'
  }

  $existingHash = $null
  try {
    $existingHash = Get-Sha256Hex $defaultPath
  }
  catch {
    $existingHash = $null
  }
  if ($existingHash -ceq $Hash) {
    return 'Omm.dll'
  }

  if (Test-ExclusiveWritable $defaultPath) {
    $tempPath = Join-Path $TargetDir (
      'Omm.dll.tmp.' + [Guid]::NewGuid().ToString('N')
    )
    $replaced = $false
    try {
      [IO.File]::WriteAllBytes($tempPath, $DllBytes)
      try {
        [IO.File]::Move($tempPath, $defaultPath, $true)
        $replaced = $true
      }
      catch [IO.IOException] {
        $replaced = $false
      }
      catch [UnauthorizedAccessException] {
        $replaced = $false
      }
    }
    finally {
      if ([IO.File]::Exists($tempPath)) {
        try {
          [IO.File]::Delete($tempPath)
        }
        catch {
        }
      }
    }
    if ($replaced) {
      return 'Omm.dll'
    }
  }

  $fallbackName = 'Omm.' + $Hash.Substring(0, 8) + '.dll'
  $fallbackPath = Join-Path $TargetDir $fallbackName
  if ([IO.File]::Exists($fallbackPath)) {
    $fallbackHash = Get-Sha256Hex $fallbackPath
    if ($fallbackHash -cne $Hash) {
      throw "Fallback DLL already exists with different content: $fallbackPath"
    }
    return $fallbackName
  }
  [IO.File]::WriteAllBytes($fallbackPath, $DllBytes)
  return $fallbackName
}

function Invoke-ModuleSelfCheck {
  param([string]$Psd1Path)

  $pwshName = if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' }
  $pwshCandidate = Join-Path $PSHOME $pwshName
  $pwshExe = if ([IO.File]::Exists($pwshCandidate)) {
    $pwshCandidate
  }
  else {
    $pwshName
  }

  $escaped = $Psd1Path.Replace("'", "''")
  $commandTemplate = @'
Import-Module '__OMM_PSD1__' -Force -ErrorAction Stop
$names = @(
  'OmmRepository', 'OmmSliceId', 'OmmSliceAppend',
  'Omm.Storage.Repository', 'Omm.Slices.SliceId', 'Omm.Slices.SliceAppend'
)
foreach ($name in $names) {
  if ($null -eq ($name -as [type])) {
    [Console]::Error.WriteLine("missing type: $name")
    exit 1
  }
}
'@
  $command = $commandTemplate.Replace('__OMM_PSD1__', $escaped)

  $startInfo = [Diagnostics.ProcessStartInfo]::new()
  $startInfo.FileName = $pwshExe
  $startInfo.UseShellExecute = $false
  $startInfo.RedirectStandardInput = $true
  $startInfo.RedirectStandardOutput = $true
  $startInfo.RedirectStandardError = $true
  $startInfo.ArgumentList.Add('-NoProfile')
  $startInfo.ArgumentList.Add('-NonInteractive')
  $startInfo.ArgumentList.Add('-Command')
  $startInfo.ArgumentList.Add($command)

  $process = [Diagnostics.Process]::new()
  $process.StartInfo = $startInfo
  try {
    $null = $process.Start()
    $process.StandardInput.Close()
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(60000)) {
      try {
        $process.Kill($true)
      }
      catch {
      }
      throw 'Module self-check timed out.'
    }
    $tasks = [Threading.Tasks.Task[]]@($stdoutTask, $stderrTask)
    if (-not [Threading.Tasks.Task]::WaitAll($tasks, 10000)) {
      try {
        $process.Kill($true)
      }
      catch {
      }
      throw 'Timed out reading module self-check output.'
    }
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    if ($process.ExitCode -ne 0) {
      $detail = ($stdout + $stderr).Trim()
      throw (
        "Module self-check failed (exit code $($process.ExitCode)): " +
        "$detail"
      )
    }
  }
  finally {
    $process.Dispose()
  }
}

function Get-AllowedEntryName {
  param([string]$Name)
  $known = @('Omm.psd1', 'Omm.psm1', 'Omm.dll', 'omm-module.json')
  if ($known -ccontains $Name) {
    return $true
  }
  if ($Name -cmatch '^Omm\.[0-9a-f]{8}\.dll$') {
    return $true
  }
  return $Name -cmatch ($script:TempDllPattern + '[^\\/]+$')
}

function Get-OldProfileTargetPath {
  param([string]$Path)
  try {
    $full = Resolve-PathArgument `
      -Path $Path `
      -Name 'marker profilePath' `
      -Kind 'File'
    return (Resolve-ProfileTargetPath $full)
  }
  catch {
    return $null
  }
}

function Get-OldProfileRemovePlan {
  param(
    [string]$MarkerPath,
    [string]$VersionText
  )
  $markerExists = [IO.File]::Exists($MarkerPath)
  $marker = Read-OmmMarker `
    -MarkerPath $MarkerPath `
    -ExpectedVersion $VersionText
  if ($null -eq $marker) {
    if ($markerExists) {
      Write-Warning (
        'Existing module marker is invalid; previous profile block ' +
        "was not cleaned up: $MarkerPath"
      )
    }
    return $null
  }
  if ($null -eq $marker.ProfilePath) {
    return $null
  }
  $recorded = Get-OldProfileTargetPath -Path $marker.ProfilePath
  if ($null -eq $recorded) {
    Write-Warning (
      'Recorded profile path is not a valid profile file; skipping ' +
      "previous profile cleanup: $($marker.ProfilePath)"
    )
    return $null
  }
  return Get-ProfileRemovePlan -ProfilePath $recorded
}

$allowedUninstallKeys = @(
  'Uninstall'
  'ModulesPath'
  'ProfilePath'
  'Verbose'
  'Debug'
  'ErrorAction'
  'WarningAction'
  'InformationAction'
  'ProgressAction'
  'ErrorVariable'
  'WarningVariable'
  'InformationVariable'
  'OutVariable'
  'OutBuffer'
  'PipelineVariable'
  'WhatIf'
  'Confirm'
)

try {
  $bound = $PSBoundParameters

  if ($Uninstall) {
    foreach ($key in $bound.Keys) {
      if ($allowedUninstallKeys -notcontains $key) {
        throw "Uninstall mode does not accept -$key."
      }
    }

    $modulesInput = if ($bound.ContainsKey('ModulesPath')) {
      $ModulesPath
    }
    else {
      Get-DefaultModulesPath
    }
    $modulesFull = Resolve-PathArgument `
      -Path $modulesInput `
      -Name '-ModulesPath' `
      -Kind 'Directory'

    $explicitProfile = $bound.ContainsKey('ProfilePath')
    $explicitProfileFull = $null
    if ($explicitProfile) {
      $explicitProfileFull = Resolve-PathArgument `
        -Path $ProfilePath `
        -Name '-ProfilePath' `
        -Kind 'File'
    }

    $ommDir = Join-Path $modulesFull 'Omm'
    if (-not [IO.Directory]::Exists($ommDir)) {
      if ([IO.File]::Exists($ommDir)) {
        throw (
          "Module directory path is a file; cannot uninstall: $ommDir"
        )
      }
      Write-Output "Omm module not installed: $ommDir does not exist."
      exit 0
    }

    $ommAttributes = [IO.File]::GetAttributes($ommDir)
    if (($ommAttributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
      throw "Refusing to uninstall symbolic link or reparse point: $ommDir"
    }

    $versions = [Collections.Generic.List[object]]::new()
    $versionEntries = @([IO.Directory]::EnumerateFileSystemEntries($ommDir))
    foreach ($entry in $versionEntries) {
      $dirName = [IO.Path]::GetFileName($entry)
      if (-not [IO.Directory]::Exists($entry)) {
        throw (
          "Omm module directory contains unknown entry '$dirName'; " +
          "refusing to uninstall: $ommDir"
        )
      }
      $entryAttributes = [IO.File]::GetAttributes($entry)
      if (($entryAttributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw (
          'Version directory is a symbolic link or reparse point; ' +
          "refusing to uninstall: $entry"
        )
      }
      if ($dirName -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
        throw (
          "Omm module directory contains unknown directory '$dirName'; " +
          "refusing to uninstall: $ommDir"
        )
      }

      $childEntries = @([IO.Directory]::EnumerateFileSystemEntries($entry))
      $versionFiles = [Collections.Generic.List[string]]::new()
      foreach ($child in $childEntries) {
        $childName = [IO.Path]::GetFileName($child)
        if (-not (Get-AllowedEntryName $childName)) {
          throw (
            "Version directory contains unknown entry '$childName'; " +
            "refusing to uninstall: $entry"
          )
        }
        if (-not [IO.File]::Exists($child)) {
          throw (
            "Version directory contains non-file entry '$childName'; " +
            "refusing to uninstall: $entry"
          )
        }
        if (Test-EntryIsLink $child) {
          throw (
            "Version directory contains symbolic link '$childName'; " +
            "refusing to uninstall: $entry"
          )
        }
        if ($childName -cne 'omm-module.json') {
          $versionFiles.Add($child)
        }
      }

      $markerPath = Join-Path $entry 'omm-module.json'
      $marker = Read-OmmMarker `
        -MarkerPath $markerPath `
        -ExpectedVersion $dirName
      if ($null -eq $marker) {
        throw (
          "Version directory lacks a valid marker (omm-module.json): " +
          "$entry"
        )
      }
      $versions.Add([pscustomobject]@{
        Dir = $entry
        Name = $dirName
        Marker = $marker
        MarkerPath = $markerPath
        Files = $versionFiles.ToArray()
      })
    }

    $profileTargets = [Collections.Generic.List[string]]::new()
    if ($explicitProfile) {
      $profileTargets.Add($explicitProfileFull)
    }
    else {
      foreach ($version in $versions) {
        if ($null -eq $version.Marker.ProfilePath) {
          continue
        }
        $recorded = Resolve-PathArgument `
          -Path $version.Marker.ProfilePath `
          -Name 'marker profilePath' `
          -Kind 'File'
        $duplicate = $false
        foreach ($existing in $profileTargets) {
          if ([string]::Equals($existing, $recorded, $script:PathComparison)) {
            $duplicate = $true
            break
          }
        }
        if (-not $duplicate) {
          $profileTargets.Add($recorded)
        }
      }
    }

    $profilePlans = [Collections.Generic.List[object]]::new()
    $removedProfiles = [Collections.Generic.List[string]]::new()
    foreach ($profileTarget in $profileTargets) {
      $plan = Get-ProfileRemovePlan -ProfilePath $profileTarget
      $profilePlans.Add($plan)
      if ($plan.Changed) {
        $removedProfiles.Add($plan.TargetPath)
      }
    }

    if (-not $PSCmdlet.ShouldProcess($ommDir, 'Uninstall Omm module')) {
      exit 0
    }

    foreach ($version in $versions) {
      $deletePaths = [Collections.Generic.List[string]]::new()
      foreach ($filePath in $version.Files) {
        $deletePaths.Add($filePath)
      }
      $deletePaths.Add($version.MarkerPath)
      foreach ($filePath in $deletePaths) {
        if (-not [IO.File]::Exists($filePath)) {
          continue
        }
        if (-not (Test-ExclusiveWritable $filePath)) {
          throw (
            'Cannot uninstall: file is in use or not writable; close ' +
            "processes that load or lock Omm: $filePath"
          )
        }
      }
    }

    foreach ($version in $versions) {
      foreach ($filePath in $version.Files) {
        if (-not [IO.File]::Exists($filePath)) {
          continue
        }
        try {
          [IO.File]::Delete($filePath)
        }
        catch {
          throw (
            "Cannot delete file (it may be in use): " +
            "$filePath ($($_.Exception.Message))"
          )
        }
      }
    }

    for ($i = 0; $i -lt $profileTargets.Count; $i += 1) {
      Write-ProfilePlan -Plan $profilePlans[$i]
    }

    foreach ($version in $versions) {
      $markerBytes = $null
      if ([IO.File]::Exists($version.MarkerPath)) {
        try {
          $markerBytes = [IO.File]::ReadAllBytes($version.MarkerPath)
          [IO.File]::Delete($version.MarkerPath)
        }
        catch {
          throw (
            "Cannot delete marker: $($version.MarkerPath) " +
            "($($_.Exception.Message))"
          )
        }
      }
      try {
        [IO.Directory]::Delete($version.Dir, $false)
      }
      catch {
        if ($null -ne $markerBytes) {
          try {
            [IO.File]::WriteAllBytes($version.MarkerPath, $markerBytes)
          }
          catch {
          }
        }
        throw (
          "Cannot delete version directory: $($version.Dir) " +
          "($($_.Exception.Message))"
        )
      }
    }

    $remaining = @([IO.Directory]::EnumerateFileSystemEntries($ommDir))
    if ($remaining.Count -eq 0) {
      [IO.Directory]::Delete($ommDir, $false)
    }

    Write-Output "Omm module uninstalled: $ommDir"
    foreach ($removedProfile in $removedProfiles) {
      Write-Output "Removed Omm block from profile: $removedProfile"
    }
    Write-Output 'Close any PowerShell sessions that loaded Omm.'
    exit 0
  }

  if (
    $bound.ContainsKey('ProfilePath') -and
    $bound.ContainsKey('ProfileScope')
  ) {
    throw '-ProfilePath and -ProfileScope cannot be used together.'
  }
  if ($SkipProfile -and $bound.ContainsKey('ProfilePath')) {
    throw '-SkipProfile and -ProfilePath cannot be used together.'
  }
  if ($SkipProfile -and $bound.ContainsKey('ProfileScope')) {
    throw '-SkipProfile and -ProfileScope cannot be used together.'
  }
  if ($SkipBuild -and -not $bound.ContainsKey('DllPath')) {
    throw '-SkipBuild requires -DllPath.'
  }
  if ($bound.ContainsKey('DllPath') -and $bound.ContainsKey('Configuration')) {
    throw '-DllPath and -Configuration cannot be used together.'
  }
  if ([string]::IsNullOrWhiteSpace($Configuration)) {
    throw '-Configuration must not be empty.'
  }

  $repoDir = Get-NormalizedPathText ([IO.Path]::GetFullPath($PSScriptRoot))
  $csprojPath = [IO.Path]::GetFullPath(
    (Join-Path $repoDir '..' 'Omm' 'x.csproj')
  )
  $repoPsd1Path = Join-Path $repoDir 'Omm.psd1'
  $repoPsm1Path = Join-Path $repoDir 'Omm.psm1'

  $versionInfo = Read-RepoVersion -CsprojPath $csprojPath
  $versionText = $versionInfo.Text
  $version4 = $versionInfo.Version
  $null = Read-RepoModuleData -Psd1Path $repoPsd1Path -VersionText $versionText

  if (-not [IO.File]::Exists($repoPsm1Path)) {
    throw "Repository module script not found: $repoPsm1Path"
  }
  $repoPsd1Text = [IO.File]::ReadAllText($repoPsd1Path)
  $repoPsm1Bytes = [IO.File]::ReadAllBytes($repoPsm1Path)

  $modulesInput = if ($bound.ContainsKey('ModulesPath')) {
    $ModulesPath
  }
  else {
    Get-DefaultModulesPath
  }
  $modulesFull = Resolve-PathArgument `
    -Path $modulesInput `
    -Name '-ModulesPath' `
    -Kind 'Directory'
  $ommDir = Join-Path $modulesFull 'Omm'
  $targetDir = Join-Path $ommDir $versionText
  $targetPsd1Path = Join-Path $targetDir 'Omm.psd1'
  $targetPsm1Path = Join-Path $targetDir 'Omm.psm1'
  $targetDefaultDll = Join-Path $targetDir 'Omm.dll'
  $markerPath = Join-Path $targetDir 'omm-module.json'

  if ([string]::Equals($targetDir, $repoDir, $script:PathComparison)) {
    throw (
      "Target version directory cannot be the repository source: $targetDir"
    )
  }

  $candidateDllPath = $null
  $candidateHash = $null
  if ($bound.ContainsKey('DllPath')) {
    $candidateDllPath = Resolve-PathArgument `
      -Path $DllPath `
      -Name '-DllPath' `
      -Kind 'File'
    if (-not [IO.File]::Exists($candidateDllPath)) {
      throw "-DllPath file does not exist: $DllPath"
    }
    $sameAsTarget = [string]::Equals(
      $candidateDllPath,
      $targetDefaultDll,
      $script:PathComparison
    )
    if ($sameAsTarget) {
      throw (
        'Source DLL and target DLL paths are identical; refusing to ' +
        "install: $candidateDllPath"
      )
    }
    $candidateDir = Get-NormalizedPathText (
      [IO.Path]::GetDirectoryName($candidateDllPath)
    )
    $candidateName = [IO.Path]::GetFileName($candidateDllPath)
    if ([string]::Equals($candidateDir, $targetDir, $script:PathComparison) `
      -and $candidateName -match '^Omm(\.[0-9a-f]{8})?\.dll$') {
      throw (
        'Source DLL and target DLL paths are identical; refusing to ' +
        "install: $candidateDllPath"
      )
    }
    Test-CandidateDll `
      -DllPath $candidateDllPath `
      -ExpectedVersion $version4 `
      -VersionText $versionText
    $candidateHash = Get-Sha256Hex $candidateDllPath
  }

  $manageProfile = -not $SkipProfile
  $profileFull = $null
  $profilePlan = $null
  if ($manageProfile) {
    $profileInput = if ($bound.ContainsKey('ProfilePath')) {
      $ProfilePath
    }
    else {
      Get-DefaultProfilePath -Scope $ProfileScope
    }
    $profileFull = Resolve-PathArgument `
      -Path $profileInput `
      -Name '-ProfilePath' `
      -Kind 'File'
    $profilePlan = Get-ProfileInstallPlan `
      -ProfilePath $profileFull `
      -Psd1Path $targetPsd1Path
  }

  $oldProfilePlan = Get-OldProfileRemovePlan `
    -MarkerPath $markerPath `
    -VersionText $versionText
  if ($null -ne $oldProfilePlan -and $manageProfile) {
    $sameProfile = [string]::Equals(
      $oldProfilePlan.TargetPath,
      $profilePlan.TargetPath,
      $script:PathComparison
    )
    if (-not $sameProfile -and $oldProfilePlan.Exists -and
      $profilePlan.Exists) {
      $sameProfile = Test-BytesEqual `
        $oldProfilePlan.OldBytes `
        $profilePlan.OldBytes
    }
    if ($sameProfile) {
      $oldProfilePlan = $null
    }
  }

  if ([IO.File]::Exists($targetDir)) {
    throw "Target path is a file, not a module directory: $targetDir"
  }
  if ([IO.File]::Exists($ommDir)) {
    throw "Module directory path is a file: $ommDir"
  }
  if ([IO.Directory]::Exists($ommDir)) {
    $ommAttributes = [IO.File]::GetAttributes($ommDir)
    if (($ommAttributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
      throw (
        'Refusing to install into a symbolic link or reparse point: ' +
        $ommDir
      )
    }
  }

  $targetExists = [IO.Directory]::Exists($targetDir)
  if ($targetExists) {
    $targetAttributes = [IO.File]::GetAttributes($targetDir)
    if (($targetAttributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
      throw (
        'Target version directory is a symbolic link or reparse ' +
        "point: $targetDir"
      )
    }
    $targetEntries = @([IO.Directory]::EnumerateFileSystemEntries($targetDir))
    foreach ($entry in $targetEntries) {
      $entryName = [IO.Path]::GetFileName($entry)
      if (-not (Get-AllowedEntryName $entryName)) {
        throw (
          "Target version directory contains unknown entry '$entryName'; " +
          "refusing to install: $targetDir"
        )
      }
      if (-not [IO.File]::Exists($entry)) {
        throw (
          "Target version directory contains non-file entry '$entryName'; " +
          "refusing to install: $targetDir"
        )
      }
      if (Test-EntryIsLink $entry) {
        throw (
          "Target version directory contains symbolic link '$entryName'; " +
          "refusing to install: $targetDir"
        )
      }
    }
  }

  $reuse = $false
  $installedMarker = $null
  if ($targetExists -and -not $Force) {
    $installedMarker = Get-InstalledState `
      -TargetDir $targetDir `
      -VersionText $versionText
    if ($null -eq $installedMarker) {
      throw (
        'Target version directory already exists but is not a ' +
        "consistent valid installation; use -Force to overwrite: $targetDir"
      )
    }
    $dllMatches = (
      $null -eq $candidateHash -or
      $candidateHash -ceq $installedMarker.DllSha256
    )
    if (-not $dllMatches) {
      throw (
        'Target version directory already exists with different ' +
        "-DllPath content; use -Force to overwrite: $targetDir"
      )
    }
    $installedPsm1Bytes = [IO.File]::ReadAllBytes($targetPsm1Path)
    if (-not (Test-BytesEqual $installedPsm1Bytes $repoPsm1Bytes)) {
      throw (
        'Installed Omm.psm1 does not match the repository; use ' +
        "-Force to reinstall: $targetDir"
      )
    }
    $expectedPsd1Text = New-InstalledPsd1Text `
      -RepoPsd1Text $repoPsd1Text `
      -VersionText $versionText `
      -DllName $installedMarker.Dll
    $utf8 = [Text.UTF8Encoding]::new($false)
    $expectedPsd1Bytes = $utf8.GetBytes($expectedPsd1Text)
    $installedPsd1Bytes = [IO.File]::ReadAllBytes($targetPsd1Path)
    if (-not (Test-BytesEqual $installedPsd1Bytes $expectedPsd1Bytes)) {
      throw (
        'Installed Omm.psd1 does not match the current repository ' +
        "template; use -Force to reinstall: $targetDir"
      )
    }
    $reuse = $true
  }

  if (-not $reuse -and $null -eq $candidateDllPath) {
    $dotnetCommand = Get-Command `
      -Name dotnet `
      -CommandType Application `
      -ErrorAction SilentlyContinue |
      Select-Object -First 1
    if ($null -eq $dotnetCommand) {
      throw (
        'dotnet command not found; install the .NET 10 SDK or pass a ' +
        'built Omm.dll with -DllPath.'
      )
    }
  }

  $actionText = "Install Omm module $versionText"
  if ($reuse) {
    $actionText = "Reuse and configure Omm module $versionText"
  }
  if ($WhatIfPreference) {
    if ($manageProfile) {
      $profileAction = if ($profilePlan.Changed) {
        "Would add or update profile block: $($profilePlan.TargetPath)"
      }
      else {
        "Profile block already up to date: $($profilePlan.TargetPath)"
      }
      Write-Output "What if: $profileAction"
    }
    else {
      Write-Output 'What if: -SkipProfile specified; no profile configured.'
    }
    if ($null -ne $oldProfilePlan -and $oldProfilePlan.Changed) {
      Write-Output (
        'What if: Would remove Omm block from previous profile: ' +
        $oldProfilePlan.TargetPath
      )
    }
  }
  if (-not $PSCmdlet.ShouldProcess($targetDir, $actionText)) {
    exit 0
  }

  $reused = $false
  $chosenDllName = $null
  $installId = $null

  if ($reuse) {
    Remove-StaleTargetTemps -TargetDir $targetDir
    $reused = $true
    $installId = $installedMarker.InstallId
    $chosenDllName = $installedMarker.Dll
    $desiredProfile = if ($manageProfile) { $profileFull } else { $null }
    if ($null -ne $oldProfilePlan) {
      Write-ProfilePlan -Plan $oldProfilePlan
    }
    if ($desiredProfile -cne $installedMarker.ProfilePath) {
      Write-OmmMarker `
        -MarkerPath $markerPath `
        -VersionText $versionText `
        -InstallId $installId `
        -DllName $chosenDllName `
        -DllSha256 $installedMarker.DllSha256 `
        -ProfilePath $desiredProfile
    }
  }
  else {
    $dllBytes = $null
    $dllHash = $null
    if ($null -ne $candidateDllPath) {
      $dllBytes = [IO.File]::ReadAllBytes($candidateDllPath)
      $dllHash = Get-BytesSha256Hex -Bytes $dllBytes
    }
    else {
      $tempDir = Join-Path ([IO.Path]::GetTempPath()) (
        'omm-psmodule-build-' + [Guid]::NewGuid().ToString('N')
      )
      try {
        $null = [IO.Directory]::CreateDirectory($tempDir)
        $publishArgs = @(
          'publish'
          $csprojPath
          '-c'
          $Configuration
          '-o'
          $tempDir
          '--nologo'
        )
        $publishOutput = & dotnet @publishArgs 2>&1
        $publishExit = $LASTEXITCODE
        if ($publishExit -ne 0) {
          $detail = ($publishOutput | ForEach-Object { "$_" }) -join "`n"
          throw "dotnet publish failed (exit code $publishExit):`n$detail"
        }
        $builtDll = Join-Path $tempDir 'Omm.dll'
        if (-not [IO.File]::Exists($builtDll)) {
          throw 'dotnet publish did not produce Omm.dll.'
        }
        Test-CandidateDll `
          -DllPath $builtDll `
          -ExpectedVersion $version4 `
          -VersionText $versionText
        $builtBytes = [IO.File]::ReadAllBytes($builtDll)
        $dllHash = Get-BytesSha256Hex -Bytes $builtBytes
        $dllBytes = $builtBytes
      }
      finally {
        if ([IO.Directory]::Exists($tempDir)) {
          Remove-Item -LiteralPath $tempDir `
            -Recurse -Force -ErrorAction SilentlyContinue
        }
      }
    }

    if ($null -eq $dllBytes -or $null -eq $dllHash) {
      throw 'No candidate DLL was obtained.'
    }

    if (-not [IO.Directory]::Exists($targetDir)) {
      $null = [IO.Directory]::CreateDirectory($targetDir)
    }
    Remove-StaleTargetTemps -TargetDir $targetDir
    $chosenDllName = Write-TargetDll `
      -TargetDir $targetDir `
      -DllBytes $dllBytes `
      -Hash $dllHash
    if ([IO.File]::Exists($markerPath)) {
      try {
        [IO.File]::Delete($markerPath)
      }
      catch {
        throw (
          "Cannot replace old marker: $markerPath " +
          "($($_.Exception.Message))"
        )
      }
    }
    [IO.File]::WriteAllBytes($targetPsm1Path, $repoPsm1Bytes)

    $installedPsd1Text = New-InstalledPsd1Text `
      -RepoPsd1Text $repoPsd1Text `
      -VersionText $versionText `
      -DllName $chosenDllName
    [IO.File]::WriteAllText(
      $targetPsd1Path,
      $installedPsd1Text,
      [Text.UTF8Encoding]::new($false)
    )
    $psd1Valid = Test-InstalledPsd1 `
      -Psd1Path $targetPsd1Path `
      -VersionText $versionText `
      -DllName $chosenDllName
    if (-not $psd1Valid) {
      throw "Post-install Omm.psd1 readback check failed: $targetPsd1Path"
    }

    Invoke-ModuleSelfCheck -Psd1Path $targetPsd1Path

    if ($null -ne $oldProfilePlan) {
      Write-ProfilePlan -Plan $oldProfilePlan
    }

    $installId = [Guid]::NewGuid().ToString()
    $plannedProfile = if ($manageProfile) { $profileFull } else { $null }
    Write-OmmMarker `
      -MarkerPath $markerPath `
      -VersionText $versionText `
      -InstallId $installId `
      -DllName $chosenDllName `
      -DllSha256 $dllHash `
      -ProfilePath $plannedProfile

    $stalePattern = '^Omm\.[0-9a-f]{8}\.dll$'
    $staleEntries = @([IO.Directory]::EnumerateFiles($targetDir))
    foreach ($stalePath in $staleEntries) {
      $staleName = [IO.Path]::GetFileName($stalePath)
      if ($staleName -cnotmatch $stalePattern) {
        continue
      }
      if ($staleName -ceq $chosenDllName) {
        continue
      }
      try {
        [IO.File]::Delete($stalePath)
      }
      catch [IO.IOException] {
        Write-Warning "Old Omm dynamic library is in use; skipping: $staleName"
      }
      catch [UnauthorizedAccessException] {
        Write-Warning "Old Omm dynamic library is in use; skipping: $staleName"
      }
    }
  }

  if ($manageProfile) {
    Write-ProfilePlan -Plan $profilePlan
  }

  if ($reused) {
    Write-Output "Omm module reused: $targetDir"
  }
  else {
    Write-Output "Omm module installed: $targetDir"
  }
  if ($null -ne $oldProfilePlan -and $oldProfilePlan.Changed) {
    Write-Output (
      'Removed Omm block from previous profile: ' +
      $oldProfilePlan.TargetPath
    )
  }
  if ($manageProfile) {
    Write-Output "Profile configured: $profileFull"
    Write-Output 'Open a new PowerShell session to load Omm.'
  }
  else {
    Write-Output 'Profile not modified (-SkipProfile).'
    Write-Output 'To import manually in PowerShell, run:'
    $escapedPsd1 = $targetPsd1Path.Replace("'", "''")
    Write-Output "Import-Module '$escapedPsd1'"
  }
  $loadedModules = @(Get-Module -Name 'Omm' -ErrorAction SilentlyContinue)
  if ($loadedModules.Count -gt 0) {
    if ($manageProfile) {
      Write-Output (
        'The current PowerShell session already loaded Omm; ' +
        'open a new shell to use the newly installed module.'
      )
    }
    else {
      Write-Output (
        'The current PowerShell session already loaded Omm; ' +
        'restart the session and import manually for the new module.'
      )
    }
  }
  exit 0
}
catch {
  [Console]::Error.WriteLine("Omm: $($_.Exception.Message)")
  exit 1
}
