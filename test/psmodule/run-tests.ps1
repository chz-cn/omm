<#
.SYNOPSIS
Runs the Omm PowerShell module test suite.

.DESCRIPTION
Exercises install.ps1, Omm.psd1, Omm.psm1, and the README examples using
only temporary modules and profile directories. No Pester is required.
Cases run in parallel worker processes; -Worker and its parameters are
internal to the runner.
#>
#Requires -Version 7.6
[CmdletBinding()]
param(
  [switch]$Worker,
  [string]$WorkerRoot = '',
  [string]$WorkerResult = '',
  [string]$WorkerCasesJson = '',
  [string]$BaseDllPath = '',
  [string]$LockDllPath = '',
  [string]$NextDllPath = '',
  [string]$BaseInstalledPath = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
# Trim startup work in the many short-lived PowerShell child processes.
$env:POWERSHELL_TELEMETRY_OPTOUT = '1'
$env:POWERSHELL_UPDATECHECK = 'Off'
$env:DOTNET_EnableDiagnostics = '0'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'

$script:AssertCount = 0
$script:LockProcesses = [Collections.Generic.List[object]]::new()
$script:LockLocker = $null
$script:SharedProfileInstalled = $null
$script:WorkerMode = [bool]$Worker
$script:SelectedCases = @()
$script:ResultPath = ''
$script:ResultsDir = ''
$script:CaseNote = ''
$script:BaseInstalled = ''
$script:BaseFallbackInstalled = ''
$script:NextDll = ''

$script:RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$script:PsmoduleDir = Join-Path $script:RepoRoot 'src/psmodule'
$script:InstallScript = Join-Path $script:PsmoduleDir 'install.ps1'
$script:RepoPsd1 = Join-Path $script:PsmoduleDir 'Omm.psd1'
$script:RepoPsm1 = Join-Path $script:PsmoduleDir 'Omm.psm1'
$script:Readme = Join-Path $script:PsmoduleDir 'README.md'
$script:Csproj = Join-Path $script:RepoRoot 'src/Omm/x.csproj'
$script:ModuleVersion = [string](
  Import-PowerShellDataFile -LiteralPath $script:RepoPsd1
).ModuleVersion
$script:TestRoot = Join-Path ([IO.Path]::GetTempPath()) (
  'omm-psmodule-tests-' + [Guid]::NewGuid().ToString('N')
)

function Get-PwshExe {
  $name = if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' }
  $candidate = Join-Path $PSHOME $name
  if ([IO.File]::Exists($candidate)) {
    return $candidate
  }
  return $name
}

function Invoke-Process {
  param(
    [Parameter(Mandatory)][string]$FilePath,
    [string[]]$Arguments = @(),
    [hashtable]$Environment = $null,
    [int]$TimeoutMilliseconds = 300000
  )
  $startInfo = [Diagnostics.ProcessStartInfo]::new()
  $startInfo.FileName = $FilePath
  $startInfo.UseShellExecute = $false
  $startInfo.RedirectStandardInput = $true
  $startInfo.RedirectStandardOutput = $true
  $startInfo.RedirectStandardError = $true
  foreach ($argument in $Arguments) {
    $startInfo.ArgumentList.Add($argument)
  }
  if ($null -ne $Environment) {
    foreach ($key in $Environment.Keys) {
      $startInfo.Environment[[string]$key] = [string]$Environment[$key]
    }
  }
  $process = [Diagnostics.Process]::new()
  $process.StartInfo = $startInfo
  try {
    $null = $process.Start()
    $process.StandardInput.Close()
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($TimeoutMilliseconds)) {
      try {
        $process.Kill($true)
      }
      catch {
      }
      throw "process timed out after $TimeoutMilliseconds ms: $FilePath"
    }
    $tasks = [Threading.Tasks.Task[]]@($stdoutTask, $stderrTask)
    if (-not [Threading.Tasks.Task]::WaitAll($tasks, 10000)) {
      try {
        $process.Kill($true)
      }
      catch {
      }
      throw "process output read timed out: $FilePath"
    }
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    $exitCode = $process.ExitCode
  }
  finally {
    $process.Dispose()
  }
  return [pscustomobject]@{
    ExitCode = $exitCode
    StdOut = $stdout
    StdErr = $stderr
    Output = ($stdout + $stderr)
  }
}

function Start-AsyncProcess {
  param(
    [Parameter(Mandatory)][string]$FilePath,
    [string[]]$Arguments = @(),
    [int]$TimeoutMilliseconds = 300000
  )
  $startInfo = [Diagnostics.ProcessStartInfo]::new()
  $startInfo.FileName = $FilePath
  $startInfo.UseShellExecute = $false
  $startInfo.RedirectStandardInput = $true
  $startInfo.RedirectStandardOutput = $true
  $startInfo.RedirectStandardError = $true
  foreach ($argument in $Arguments) {
    $startInfo.ArgumentList.Add($argument)
  }
  $process = [Diagnostics.Process]::new()
  $process.StartInfo = $startInfo
  $null = $process.Start()
  $process.StandardInput.Close()
  $stdoutTask = $process.StandardOutput.ReadToEndAsync()
  $stderrTask = $process.StandardError.ReadToEndAsync()
  return [pscustomobject]@{
    Process = $process
    StdOutTask = $stdoutTask
    StdErrTask = $stderrTask
    DeadlineUtc = [DateTime]::UtcNow.AddMilliseconds($TimeoutMilliseconds)
    FilePath = $FilePath
  }
}

function Wait-AsyncProcess {
  param($Handle)
  $process = $Handle.Process
  try {
    $remaining = [int](
      $Handle.DeadlineUtc - [DateTime]::UtcNow
    ).TotalMilliseconds
    if ($remaining -lt 1) {
      $remaining = 1
    }
    if (-not $process.WaitForExit($remaining)) {
      try {
        $process.Kill($true)
      }
      catch {
      }
      throw "process timed out: $($Handle.FilePath)"
    }
    $tasks = [Threading.Tasks.Task[]]@(
      $Handle.StdOutTask, $Handle.StdErrTask
    )
    if (-not [Threading.Tasks.Task]::WaitAll($tasks, 10000)) {
      try {
        $process.Kill($true)
      }
      catch {
      }
      throw "process output read timed out: $($Handle.FilePath)"
    }
    $stdout = $Handle.StdOutTask.GetAwaiter().GetResult()
    $stderr = $Handle.StdErrTask.GetAwaiter().GetResult()
    $exitCode = $process.ExitCode
    return [pscustomobject]@{
      ExitCode = $exitCode
      StdOut = $stdout
      StdErr = $stderr
      Output = ($stdout + $stderr)
    }
  }
  finally {
    $process.Dispose()
  }
}

function Stop-AsyncProcess {
  param($Handle)
  if ($null -eq $Handle) {
    return
  }
  try {
    $process = $Handle.Process
    if (-not $process.HasExited) {
      $process.Kill($true)
    }
  }
  catch {
  }
}

function Invoke-IsolatedRunspace {
  param([string]$CommandText)
  $runspace = [runspacefactory]::CreateRunspace()
  $runspace.Open()
  $shell = [powershell]::Create()
  $shell.Runspace = $runspace
  $output = @()
  $warnings = @()
  $errorRecords = @()
  $lastExit = $null
  $exitCode = 0
  $failure = ''
  $errorText = ''
  $oldError = [Console]::Error
  $errorWriter = [IO.StringWriter]::new()
  try {
    $null = $shell.AddScript($commandText)
    [Console]::SetError($errorWriter)
    try {
      $raw = $shell.Invoke()
      if ($null -ne $raw) {
        $output = @($raw)
      }
    }
    catch {
      $failure = $_.Exception.Message
    }
    $warnings = @(
      $shell.Streams.Warning | ForEach-Object { 'WARNING: ' + [string]$_ }
    )
    $errorRecords = @(
      $shell.Streams.Error | ForEach-Object { [string]$_ }
    )
    $lastExit = $runspace.SessionStateProxy.GetVariable('LASTEXITCODE')
    if ($null -ne $lastExit) {
      $exitCode = [int]$lastExit
    }
  }
  finally {
    [Console]::SetError($oldError)
    $errorText = $errorWriter.ToString()
    $shell.Dispose()
    $runspace.Close()
    $runspace.Dispose()
  }

  $stdoutLines = [Collections.Generic.List[string]]::new()
  foreach ($item in $output) {
    $stdoutLines.Add([string]$item)
  }
  foreach ($line in $warnings) {
    $stdoutLines.Add($line)
  }
  $stdout = $stdoutLines -join "`n"
  $stderrLines = [Collections.Generic.List[string]]::new()
  if ($errorText.Length -gt 0) {
    $stderrLines.Add($errorText.TrimEnd())
  }
  foreach ($record in $errorRecords) {
    $stderrLines.Add($record)
  }
  if ($failure.Length -gt 0) {
    $stderrLines.Add($failure)
  }
  $stderr = $stderrLines -join "`n"
  if ($null -eq $lastExit) {
    if ($failure.Length -gt 0 -or $errorRecords.Count -gt 0) {
      $exitCode = 1
    }
  }
  if ($failure.Length -gt 0 -and $exitCode -eq 0) {
    $exitCode = 1
  }
  return [pscustomobject]@{
    ExitCode = $exitCode
    StdOut = $stdout
    StdErr = $stderr
    Output = ($stdout + $stderr)
  }
}

function Invoke-Install {
  param(
    [string[]]$Arguments = @(),
    [string]$ScriptPath = $script:InstallScript,
    [string]$Prelude = ''
  )
  $tokens = [Collections.Generic.List[string]]::new()
  $tokens.Add("'" + $ScriptPath.Replace("'", "''") + "'")
  foreach ($argument in $Arguments) {
    if ($argument -match '^-[A-Za-z][A-Za-z0-9]*(:(\$true|\$false))?$') {
      $tokens.Add($argument)
    }
    else {
      $tokens.Add("'" + $argument.Replace("'", "''") + "'")
    }
  }
  $commandText = '& ' + ($tokens -join ' ')
  if ($Prelude.Length -gt 0) {
    $commandText = $Prelude + "`n" + $commandText
  }
  return Invoke-IsolatedRunspace -CommandText $commandText
}

function Get-LockDllPath {
  param([string]$Psd1Path)
  $data = Import-PowerShellDataFile -LiteralPath $Psd1Path
  $assemblies = @($data.RequiredAssemblies)
  if ($assemblies.Count -ne 1) {
    throw "lock manifest must list one assembly: $Psd1Path"
  }
  $directory = [IO.Path]::GetDirectoryName($Psd1Path)
  return (Join-Path $directory ([string]$assemblies[0]))
}

function Get-LockLocker {
  if ($null -ne $script:LockLocker) {
    if (-not $script:LockLocker.Process.HasExited) {
      return $script:LockLocker
    }
    Stop-LockLocker
  }
  $lockerScript = @'
$stream = $null
while ($true) {
  $line = [Console]::In.ReadLine()
  if ($null -eq $line -or $line -eq 'exit') { break }
  if ($line -eq 'unlock') {
    if ($null -ne $stream) { $stream.Dispose(); $stream = $null }
    [Console]::Out.WriteLine('unlocked')
    [Console]::Out.Flush()
    continue
  }
  try {
    $path = [Text.Encoding]::UTF8.GetString(
      [Convert]::FromBase64String($line)
    )
    if ($null -ne $stream) { $stream.Dispose() }
    $stream = [IO.File]::Open(
      $path,
      [IO.FileMode]::Open,
      [IO.FileAccess]::Read,
      [IO.FileShare]::Read
    )
    [Console]::Out.WriteLine('locked')
  }
  catch {
    [Console]::Out.WriteLine('error ' + $_.Exception.Message)
  }
  [Console]::Out.Flush()
}
if ($null -ne $stream) { $stream.Dispose() }
'@
  $startInfo = [Diagnostics.ProcessStartInfo]::new()
  $startInfo.FileName = Get-PwshExe
  $startInfo.UseShellExecute = $false
  $startInfo.RedirectStandardInput = $true
  $startInfo.RedirectStandardOutput = $true
  $startInfo.RedirectStandardError = $true
  $encoded = [Convert]::ToBase64String(
    [Text.Encoding]::Unicode.GetBytes($lockerScript)
  )
  foreach ($argument in @(
    '-NoProfile'
    '-NonInteractive'
    '-EncodedCommand'
    $encoded
  )) {
    $startInfo.ArgumentList.Add($argument)
  }
  $process = [Diagnostics.Process]::new()
  $process.StartInfo = $startInfo
  $null = $process.Start()
  $script:LockLocker = [pscustomobject]@{ Process = $process }
  return $script:LockLocker
}

function Stop-LockLocker {
  $locker = $script:LockLocker
  $script:LockLocker = $null
  if ($null -eq $locker) {
    return
  }
  $process = $locker.Process
  try {
    if (-not $process.HasExited) {
      try {
        $process.StandardInput.WriteLine('exit')
      }
      catch {
      }
      if (-not $process.WaitForExit(3000)) {
        try {
          $process.Kill($true)
        }
        catch {
        }
      }
    }
  }
  catch {
  }
  try {
    $process.Dispose()
  }
  catch {
  }
}

function Start-LockProcess {
  param([string]$Psd1Path = '', [string]$DllPath = '')
  $dllPath = $DllPath
  if ([string]::IsNullOrEmpty($dllPath)) {
    $dllPath = Get-LockDllPath $Psd1Path
  }
  if (-not [IO.File]::Exists($dllPath)) {
    throw "lock target DLL does not exist: $dllPath"
  }
  $locker = Get-LockLocker
  $encodedPath = [Convert]::ToBase64String(
    [Text.Encoding]::UTF8.GetBytes($dllPath)
  )
  $reply = ''
  try {
    $locker.Process.StandardInput.WriteLine($encodedPath)
    $reply = $locker.Process.StandardOutput.ReadLine()
  }
  catch {
    $reply = 'error ' + $_.Exception.Message
  }
  if ($reply -ne 'locked') {
    Stop-LockLocker
    throw "lock holder failed for [$dllPath]: [$reply]"
  }
  $token = [pscustomobject]@{
    Psd1Path = $Psd1Path
    DllPath = $dllPath
    Locker = $locker
    Released = $false
  }
  $script:LockProcesses.Add($token)
  return $token
}

function Stop-LockProcess {
  param($Process)
  if ($null -eq $Process) {
    return
  }
  if (-not $Process.Released) {
    $Process.Released = $true
    $locker = $Process.Locker
    try {
      if ($null -ne $locker -and -not $locker.Process.HasExited) {
        $locker.Process.StandardInput.WriteLine('unlock')
        $reply = $locker.Process.StandardOutput.ReadLine()
        if ($reply -ne 'unlocked') {
          Stop-LockLocker
        }
      }
    }
    catch {
      Stop-LockLocker
    }
  }
  $null = $script:LockProcesses.Remove($Process)
}

function Assert-True {
  param([bool]$Condition, [string]$Message)
  $script:AssertCount += 1
  if (-not $Condition) {
    throw "Assert failed: $Message"
  }
}

function Assert-Equal {
  param($Actual, $Expected, [string]$Message)
  $script:AssertCount += 1
  if ($Actual -ne $Expected) {
    throw (
      "Assert failed: $Message`n  expected: [$Expected]`n" +
      "  actual:   [$Actual]"
    )
  }
}

function Assert-Contains {
  param([string]$Text, [string]$Needle, [string]$Message)
  $script:AssertCount += 1
  if (-not $Text.Contains($Needle)) {
    throw "Assert failed: $Message`n  missing: [$Needle]`n  in:      [$Text]"
  }
}

function Assert-Success {
  param($Result, [string]$Message)
  $script:AssertCount += 1
  if ($Result.ExitCode -ne 0) {
    throw (
      "Assert failed: $Message (exit $($Result.ExitCode))`n" +
      "stdout: $($Result.StdOut)`nstderr: $($Result.StdErr)"
    )
  }
}

function Assert-Failure {
  param($Result, [string]$Message)
  $script:AssertCount += 1
  if ($Result.ExitCode -ne 1) {
    throw (
      "Assert failed: $Message (expected exit 1, got $($Result.ExitCode))`n" +
      "stdout: $($Result.StdOut)`nstderr: $($Result.StdErr)"
    )
  }
  if (-not $Result.StdErr.Contains('Omm: ')) {
    throw (
      "Assert failed: $Message (stderr missing 'Omm: ' prefix)`n" +
      "stdout: $($Result.StdOut)`nstderr: $($Result.StdErr)"
    )
  }
}

function Invoke-TestCase {
  param([string]$Name, [scriptblock]$Body)
  if ($script:SelectedCases -cnotcontains $Name) {
    return
  }
  $assertBase = $script:AssertCount
  $script:CaseNote = ''
  $status = 'PASS'
  $message = ''
  $watch = [Diagnostics.Stopwatch]::StartNew()
  try {
    & $Body
  }
  catch {
    $status = 'FAIL'
    $message = $_.Exception.Message
  }
  $watch.Stop()
  $record = [ordered]@{
    Name = $Name
    Status = $status
    Ms = $watch.ElapsedMilliseconds
    Asserts = ($script:AssertCount - $assertBase)
    Message = $message
    Note = $script:CaseNote
  }
  $line = $record | ConvertTo-Json -Compress -Depth 4
  [IO.File]::AppendAllText(
    $script:ResultPath,
    $line + "`n",
    [Text.UTF8Encoding]::new($false)
  )
}

function Get-TestSha256 {
  param([string]$Path)
  $bytes = [IO.File]::ReadAllBytes($Path)
  $hash = [Security.Cryptography.SHA256]::HashData($bytes)
  return [Convert]::ToHexString($hash).ToLowerInvariant()
}

function Get-OptionalHash {
  param([string]$Path)
  if ([string]::IsNullOrEmpty($Path) -or -not [IO.File]::Exists($Path)) {
    return ''
  }
  return Get-TestSha256 $Path
}

function Get-TextSha256 {
  param([string]$Text)
  $bytes = [Text.Encoding]::UTF8.GetBytes($Text.ToLowerInvariant())
  $hash = [Security.Cryptography.SHA256]::HashData($bytes)
  return [Convert]::ToHexString($hash).ToLowerInvariant()
}

function Test-CanSkipRestore {
  param([string]$ArtifactsDir)
  $objDir = Join-Path $ArtifactsDir 'obj'
  if (-not [IO.Directory]::Exists($objDir)) {
    return $false
  }
  $assets = @(
    Get-ChildItem -LiteralPath $objDir -Recurse -File `
      -Filter 'project.assets.json' -ErrorAction SilentlyContinue
  )
  if ($assets.Count -lt 1) {
    return $false
  }
  $restoredAt = $assets[0].LastWriteTimeUtc
  foreach ($input in @(
    $script:Csproj
    (Join-Path $script:RepoRoot 'Directory.Build.props')
    (Join-Path $script:RepoRoot 'global.json')
  )) {
    if ([IO.File]::Exists($input) -and
      [IO.File]::GetLastWriteTimeUtc($input) -gt $restoredAt) {
      return $false
    }
  }
  return $true
}

function Start-Publish {
  param(
    [string]$OutDir,
    [string]$ArtifactsDir,
    [string[]]$ExtraArgs = @()
  )
  $publishArgs = [Collections.Generic.List[string]]::new()
  foreach ($argument in @(
    'publish', $script:Csproj, '-c', 'Release', '-o', $OutDir, '--nologo',
    "-p:ArtifactsPath=$ArtifactsDir"
  )) {
    $publishArgs.Add($argument)
  }
  foreach ($argument in $ExtraArgs) {
    $publishArgs.Add($argument)
  }
  if (Test-CanSkipRestore $ArtifactsDir) {
    $publishArgs.Add('--no-restore')
  }
  return Start-AsyncProcess -FilePath 'dotnet' -Arguments $publishArgs.ToArray()
}

function Remove-TestRoot {
  param([string]$Path)
  if (-not [IO.Directory]::Exists($Path)) {
    return
  }
  try {
    [IO.Directory]::Delete($Path, $true)
  }
  catch {
    Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue
  }
}

function Read-MarkerData {
  param([string]$Path)
  $text = [IO.File]::ReadAllText($Path)
  return ($text | ConvertFrom-Json -AsHashtable)
}

function Read-Utf8Text {
  param([string]$Path)
  $bytes = [IO.File]::ReadAllBytes($Path)
  return [Text.UTF8Encoding]::new($false, $true).GetString($bytes)
}

function Get-ExpectedBlock {
  param([string]$Psd1Path, [string]$Eol = "`n")
  $escaped = $Psd1Path.Replace("'", "''")
  return (@(
    '# >>> omm module >>>'
    "Import-Module '$escaped' -ErrorAction Stop"
    '# <<< omm module <<<'
  ) -join $Eol)
}

function New-CaseDir {
  param([string]$Name)
  $dir = Join-Path $script:TestRoot $Name
  if (-not [IO.Directory]::Exists($dir)) {
    $null = [IO.Directory]::CreateDirectory($dir)
  }
  return $dir
}

function Copy-BaseInstalled {
  param([string]$ModulesPath)
  $target = Join-Path (Join-Path $ModulesPath 'Omm') $script:ModuleVersion
  $null = [IO.Directory]::CreateDirectory($target)
  Copy-Item -Path (Join-Path $script:BaseInstalled '*') `
    -Destination $target -Recurse -Force
  return $target
}

function Initialize-FallbackFixture {
  $fallbackRoot = Join-Path $script:TestRoot 'fallback-installed'
  $fallbackTarget = Copy-BaseInstalled -ModulesPath $fallbackRoot
  $fallbackName = 'Omm.' + $script:LockHash.Substring(0, 8) + '.dll'
  $fallbackPath = Join-Path $fallbackTarget $fallbackName
  Copy-Item -LiteralPath $script:LockDll -Destination $fallbackPath
  $psd1Path = Join-Path $fallbackTarget 'Omm.psd1'
  $psd1Text = [IO.File]::ReadAllText($psd1Path)
  $assemblyPattern = (
    "(?m)^([ \t]*RequiredAssemblies[ \t]*=[ \t]*)" +
    '@\([^)\r\n]*\)'
  )
  if ([regex]::Matches($psd1Text, $assemblyPattern).Count -ne 1) {
    throw "fallback fixture psd1 is malformed: $psd1Path"
  }
  $psd1Text = [regex]::Replace(
    $psd1Text,
    $assemblyPattern,
    '${1}' + "@('" + $fallbackName + "')"
  )
  [IO.File]::WriteAllText(
    $psd1Path,
    $psd1Text,
    [Text.UTF8Encoding]::new($false)
  )
  $markerPath = Join-Path $fallbackTarget 'omm-module.json'
  $marker = Read-MarkerData $markerPath
  $marker['dll'] = $fallbackName
  $marker['dllSha256'] = $script:LockHash
  $marker['installId'] = [Guid]::NewGuid().ToString()
  $markerText = ($marker | ConvertTo-Json -Depth 4).Replace(
    "`r`n", "`n"
  ) + "`n"
  [IO.File]::WriteAllText(
    $markerPath,
    $markerText,
    [Text.UTF8Encoding]::new($false)
  )
  return $fallbackTarget
}

function Get-FallbackFixture {
  if (
    -not [string]::IsNullOrEmpty($script:BaseFallbackInstalled) -and
    [IO.Directory]::Exists($script:BaseFallbackInstalled)
  ) {
    return $script:BaseFallbackInstalled
  }
  $target = Initialize-FallbackFixture
  $script:BaseFallbackInstalled = $target
  return $target
}

function New-InstalledCase {
  param([string]$Name)
  $caseDir = New-CaseDir $Name
  $modules = Join-Path $caseDir 'Modules'
  $target = Copy-BaseInstalled -ModulesPath $modules
  $markerPath = Join-Path $target 'omm-module.json'
  Assert-True (
    Test-Path -LiteralPath $markerPath
  ) "bootstrap install ($Name)"
  return [pscustomobject]@{
    Dir = $caseDir
    Modules = $modules
    Target = $target
    Psd1 = (Join-Path $target 'Omm.psd1')
    Psm1 = (Join-Path $target 'Omm.psm1')
    Marker = (Join-Path $target 'omm-module.json')
  }
}

function Get-SharedProfileInstalled {
  if ($null -eq $script:SharedProfileInstalled) {
    $script:SharedProfileInstalled = New-InstalledCase 'profile-shared'
  }
  return $script:SharedProfileInstalled
}

function Invoke-ProfileInstall {
  param($Installed, [string]$ProfilePath)
  return Invoke-Install -Arguments @(
    '-ModulesPath', $Installed.Modules,
    '-ProfilePath', $ProfilePath,
    '-DllPath', $script:BaseDll
  )
}

function New-FallbackInstalled {
  param([string]$Name)
  $caseDir = New-CaseDir $Name
  $modules = Join-Path $caseDir 'Modules'
  $target = Join-Path (Join-Path $modules 'Omm') $script:ModuleVersion
  $null = [IO.Directory]::CreateDirectory($target)
  $fixture = Get-FallbackFixture
  Copy-Item -Path (Join-Path $fixture '*') `
    -Destination $target -Recurse -Force
  $psd1 = Join-Path $target 'Omm.psd1'
  $profile = Join-Path $caseDir 'profile.ps1'
  $original = "# fallback`n"
  [IO.File]::WriteAllText(
    $profile,
    $original,
    [Text.UTF8Encoding]::new($false)
  )
  $init = Invoke-Install -Arguments @(
    '-ModulesPath', $modules,
    '-ProfilePath', $profile
  )
  Assert-Success $init "base install with profile ($Name)"
  $fallbackName = 'Omm.' + $script:LockHash.Substring(0, 8) + '.dll'
  $fallbackPath = Join-Path $target $fallbackName
  Assert-True (Test-Path -LiteralPath $fallbackPath) "fallback created ($Name)"
  return [pscustomobject]@{
    Installed = [pscustomobject]@{
      Dir = $caseDir
      Modules = $modules
      Target = $target
      Psd1 = $psd1
      Psm1 = (Join-Path $target 'Omm.psm1')
      Marker = (Join-Path $target 'omm-module.json')
    }
    Profile = $profile
    Original = $original
    FallbackName = $fallbackName
    FallbackPath = $fallbackPath
  }
}

function Get-NextTestVersion {
  param([string]$VersionText)
  $parts = @($VersionText.Split('.'))
  $minor = [int]$parts[1] + 1
  $parts[1] = [string]$minor
  return ($parts -join '.')
}

function New-RepoCopy {
  param(
    [string]$Name,
    [string]$VersionText = '',
    [string]$Psd1Version = $null,
    [scriptblock]$MutatePsd1 = $null
  )
  if ([string]::IsNullOrEmpty($VersionText)) {
    $VersionText = $script:ModuleVersion
  }
  $root = Join-Path $script:TestRoot $Name
  $srcPsmodule = Join-Path $root 'src/psmodule'
  $srcOmm = Join-Path $root 'src/Omm'
  $null = [IO.Directory]::CreateDirectory($srcPsmodule)
  $null = [IO.Directory]::CreateDirectory($srcOmm)
  foreach ($file in @('Omm.psd1', 'Omm.psm1', 'install.ps1')) {
    $sourceFile = Join-Path $script:PsmoduleDir $file
    $destFile = Join-Path $srcPsmodule $file
    Copy-Item -LiteralPath $sourceFile -Destination $destFile
  }
  $csprojText = [IO.File]::ReadAllText($script:Csproj)
  $csprojText = [regex]::Replace(
    $csprojText,
    '<Version>[^<]*</Version>',
    "<Version>$VersionText</Version>"
  )
  [IO.File]::WriteAllText(
    (Join-Path $srcOmm 'x.csproj'),
    $csprojText,
    [Text.UTF8Encoding]::new($false)
  )
  $psd1Path = Join-Path $srcPsmodule 'Omm.psd1'
  $psd1Text = [IO.File]::ReadAllText($psd1Path)
  if (-not [string]::IsNullOrEmpty($Psd1Version)) {
    $psd1Text = [regex]::Replace(
      $psd1Text,
      "ModuleVersion = '[^']*'",
      "ModuleVersion = '$Psd1Version'"
    )
  }
  if ($null -ne $MutatePsd1) {
    $psd1Text = & $MutatePsd1 $psd1Text
  }
  [IO.File]::WriteAllText(
    $psd1Path,
    $psd1Text,
    [Text.UTF8Encoding]::new($false)
  )
  return [pscustomobject]@{
    Root = $root
    Script = (Join-Path $srcPsmodule 'install.ps1')
  }
}

function Start-CaseWorker {
  param(
    [int]$Index,
    [string[]]$Cases,
    [string]$BaseDllPath = '',
    [string]$LockDllPath = '',
    [string]$NextDllPath = '',
    [string]$BaseInstalledPath = ''
  )
  $resultPath = Join-Path $script:ResultsDir "worker-$Index.jsonl"
  $casesJson = ConvertTo-Json -InputObject @($Cases) -Compress
  $workerArgs = [Collections.Generic.List[string]]::new()
  foreach ($argument in @(
    '-NoProfile'
    '-NonInteractive'
    '-File'
    $PSCommandPath
    '-Worker'
    '-WorkerRoot'
    (Join-Path $script:TestRoot "w$Index")
    '-WorkerResult'
    $resultPath
    '-WorkerCasesJson'
    $casesJson
  )) {
    $workerArgs.Add([string]$argument)
  }
  if (-not [string]::IsNullOrEmpty($BaseDllPath)) {
    $workerArgs.Add('-BaseDllPath')
    $workerArgs.Add($BaseDllPath)
  }
  if (-not [string]::IsNullOrEmpty($LockDllPath)) {
    $workerArgs.Add('-LockDllPath')
    $workerArgs.Add($LockDllPath)
  }
  if (-not [string]::IsNullOrEmpty($NextDllPath)) {
    $workerArgs.Add('-NextDllPath')
    $workerArgs.Add($NextDllPath)
  }
  if (-not [string]::IsNullOrEmpty($BaseInstalledPath)) {
    $workerArgs.Add('-BaseInstalledPath')
    $workerArgs.Add($BaseInstalledPath)
  }
  $handle = $null
  $startError = ''
  try {
    $handle = Start-AsyncProcess -FilePath (Get-PwshExe) `
      -Arguments $workerArgs.ToArray()
  }
  catch {
    $startError = $_.Exception.Message
  }
  return [pscustomobject]@{
    Index = $Index
    Cases = @($Cases)
    ResultPath = $resultPath
    Handle = $handle
    StartError = $startError
    Issue = ''
  }
}

$script:NextVersion = Get-NextTestVersion -VersionText $script:ModuleVersion

# Group 0 runs alone in a worker started before the fixture publishes so the
# real dotnet publish overlaps setup. Other groups are split into short
# workers so that no single worker carries a long tail.
$script:CaseGroups = [Collections.Generic.List[object]]::new()
$script:CaseGroups.Add(@(
  'install: real publish installs layout and profile'
))
$script:CaseGroups.Add(@(
  'install: falls back to hash DLL when Omm.dll is locked'
  'install: repeat install reuses files and imports twice'
  'uninstall: removes fallback DLL and restores profile'
  'uninstall: locked DLL keeps profile and marker'
  'version: repo manifest rejects bad fields'
  'whatif: locked uninstall preview is safe'
))
$script:CaseGroups.Add(@(
  'install: versions coexist across an upgrade'
  'process: timeout kills hung child and reads large output'
  'profile: SkipProfile reinstall removes the recorded block'
  'uninstall: locked fallback DLL fails and retries safely'
  'profile: spaces, CJK, and single quotes in path work'
  'profile: uninstall removes middle block separator cleanly'
  'profile: existing syntax error is rejected without writes'
))
$script:CaseGroups.Add(@(
  'install: self-check failure requires Force'
  'profile: preserves CRLF, UTF-8 BOM, and UTF-16 LE BOM'
  'profile: preserves UTF-16 BE BOM'
  'profile: symlinked profile updates the link target'
  'profile: replaces block and skips identical writes'
  'profile: malformed blocks are rejected unchanged'
  'profile: invalid encodings and lone CR rejected'
  'uninstall: missing profile and ProfilePath override'
  'whatif: prechecks only and changes no files'
  'version: manifest and DLL mismatches are rejected'
  'profile: old Import-Module Omm line warns'
))
$script:CaseGroups.Add(@(
  'install: skips a locked stale fallback DLL with a warning'
  'install: reuses locked Omm.dll when content is identical'
  'parameters: conflicting switches are rejected'
  'uninstall: removes files and restores profile'
  'version: prerelease and build metadata are rejected'
  'uninstall: rejects markers with wrong field types'
  'help: install.ps1 exposes parameter help'
))
$script:CaseGroups.Add(@(
  'install: removes stale unlocked fallback DLLs'
  'version: PowerShellVersion must be 7.6 or later'
  'profile: reinstall with another profile moves the block'
  'readme: runnable examples match expected output'
  'defaults: CurrentUserAllHosts scope uses isolated profile'
  'version: out-of-range version segment is rejected'
))
$script:CaseGroups.Add(@(
  'install: reuse rejects different DLL and changed files'
  'profile: invalid marker and recorded path skip cleanup'
  'whatif: explicit false still performs the install'
  'defaults: derived paths use isolated environment'
  'profile: creates nested profile accepts empty'
  'install: symlinked Omm module directory is rejected'
  'metadata: csproj and manifest agree'
))
$script:CaseGroups.Add(@(
  'version: four-part numeric version is accepted'
  'profile: aliased profile path keeps block on reinstall'
  'paths: roots, parents, files, dirs are rejected'
  'uninstall: rejects bad markers and unknown files'
  'install: cleans stale temps and rejects symlinked entries'
  'imports: direct repo manifest and psm1 fail clearly'
))

if ($script:WorkerMode) {
  $script:TestRoot = $WorkerRoot
  $script:BaseDll = $BaseDllPath
  $script:LockDll = $LockDllPath
  $script:NextDll = $NextDllPath
  $script:BaseInstalled = $BaseInstalledPath
  $script:BaseHash = Get-OptionalHash $script:BaseDll
  $script:LockHash = Get-OptionalHash $script:LockDll
  $script:ResultPath = $WorkerResult
  $script:SelectedCases = @(
    ($WorkerCasesJson | ConvertFrom-Json) | ForEach-Object { [string]$_ }
  )
  $null = [IO.Directory]::CreateDirectory($script:TestRoot)
}
else {
  $runWatch = [Diagnostics.Stopwatch]::StartNew()
  $null = [IO.Directory]::CreateDirectory($script:TestRoot)
  $script:ResultsDir = Join-Path $script:TestRoot 'results'
  $null = [IO.Directory]::CreateDirectory($script:ResultsDir)
  $setupError = $null
  $basePublish = $null
  $lockPublish = $null
  $nextPublish = $null
  $earlyWorker = $null
  try {
    # The real publish case does not need fixtures; start it first so its
    # dotnet publish runs while the fixture DLLs are being built below.
    $earlyWorker = Start-CaseWorker -Index 0 `
      -Cases @($script:CaseGroups[0])
    $baseOut = Join-Path $script:TestRoot 'publish-base'
    $lockOut = Join-Path $script:TestRoot 'publish-lock'
    $nextOut = Join-Path $script:TestRoot 'publish-next'
    # Each publish uses its own artifacts directory so that the three
    # builds can run in parallel and stay isolated from other checkouts.
    # The directories live in a per-repository build cache so that repeated
    # runs reuse incremental state instead of recompiling from scratch.
    $cacheRoot = Join-Path ([IO.Path]::GetTempPath()) 'omm-psmodule-test-build'
    $repoKey = Get-TextSha256 $script:RepoRoot
    $artifactsRoot = Join-Path $cacheRoot $repoKey.Substring(0, 16)
    $baseArtifacts = Join-Path $artifactsRoot 'base'
    $lockArtifacts = Join-Path $artifactsRoot 'lock'
    $nextArtifacts = Join-Path $artifactsRoot 'next'
    $basePublish = Start-Publish -OutDir $baseOut `
      -ArtifactsDir $baseArtifacts
    $lockPublish = Start-Publish -OutDir $lockOut `
      -ArtifactsDir $lockArtifacts `
      -ExtraArgs @('-p:InformationalVersion=lock-test')
    $nextPublish = Start-Publish -OutDir $nextOut `
      -ArtifactsDir $nextArtifacts `
      -ExtraArgs @("-p:Version=$($script:NextVersion)")
    $baseResult = Wait-AsyncProcess $basePublish
    $basePublish = $null
    if ($baseResult.ExitCode -ne 0) {
      throw "publish base failed: $($baseResult.Output)"
    }
    $script:BaseDll = Join-Path $baseOut 'Omm.dll'
    $installedRoot = Join-Path $script:TestRoot 'base-installed'
    $bootstrap = Invoke-Install -Arguments @(
      '-ModulesPath', $installedRoot,
      '-DllPath', $script:BaseDll,
      '-SkipProfile'
    )
    if ($bootstrap.ExitCode -ne 0) {
      throw "bootstrap install failed: $($bootstrap.Output)"
    }
    $script:BaseInstalled = Join-Path (Join-Path $installedRoot 'Omm') (
      $script:ModuleVersion
    )
    if (-not [IO.Directory]::Exists($script:BaseInstalled)) {
      throw "bootstrap install missing: $script:BaseInstalled"
    }
    $lockResult = Wait-AsyncProcess $lockPublish
    $lockPublish = $null
    if ($lockResult.ExitCode -ne 0) {
      throw "publish lock failed: $($lockResult.Output)"
    }
    $script:LockDll = Join-Path $lockOut 'Omm.dll'
    $nextResult = Wait-AsyncProcess $nextPublish
    $nextPublish = $null
    if ($nextResult.ExitCode -ne 0) {
      throw "publish next failed: $($nextResult.Output)"
    }
    $script:NextDll = Join-Path $nextOut 'Omm.dll'
    if (-not [IO.File]::Exists($script:NextDll)) {
      throw "publish next missing DLL: $($script:NextDll)"
    }
    $script:BaseHash = Get-TestSha256 $script:BaseDll
    $script:LockHash = Get-TestSha256 $script:LockDll
    if ($script:BaseHash -ceq $script:LockHash) {
      throw 'base and lock publish outputs are identical'
    }
  }
  catch {
    $setupError = $_.Exception.Message
  }
  finally {
    Stop-AsyncProcess $basePublish
    Stop-AsyncProcess $lockPublish
    Stop-AsyncProcess $nextPublish
    Stop-LockLocker
  }
  if ($null -ne $setupError) {
    if ($null -ne $earlyWorker) {
      Stop-AsyncProcess $earlyWorker.Handle
    }
    Write-Host "SETUP FAILED: $setupError"
    Remove-TestRoot $script:TestRoot
    exit 1
  }

  $workers = [Collections.Generic.List[object]]::new()
  $totalCases = 0
  $totalAsserts = 0
  $failedCases = [Collections.Generic.List[string]]::new()
  try {
    $workers.Add($earlyWorker)
    for ($i = 1; $i -lt $script:CaseGroups.Count; $i += 1) {
      $workers.Add((Start-CaseWorker -Index $i `
        -Cases @($script:CaseGroups[$i]) `
        -BaseDllPath $script:BaseDll `
        -LockDllPath $script:LockDll `
        -NextDllPath $script:NextDll `
        -BaseInstalledPath $script:BaseInstalled))
    }

    $resultByName = @{}
    $issueByWorker = @{}
    foreach ($workerState in $workers) {
      $issue = ''
      if ($workerState.StartError.Length -gt 0) {
        $issue = "worker $($workerState.Index) failed to start: " +
          $workerState.StartError
      }
      elseif ($null -ne $workerState.Handle) {
        $handle = $workerState.Handle
        try {
          $completed = Wait-AsyncProcess $handle
          if ($completed.ExitCode -ne 0) {
            $detail = $completed.StdErr.Trim()
            $issue = "worker $($workerState.Index) exited " +
              "$($completed.ExitCode): $detail"
          }
        }
        catch {
          $detail = $_.Exception.Message
          $issue = "worker $($workerState.Index) failed: $detail"
        }
        finally {
          $workerState.Handle = $null
        }
      }
      $workerState.Issue = $issue
      $issueByWorker[$workerState.Index] = $issue
      if ([IO.File]::Exists($workerState.ResultPath)) {
        foreach ($line in [IO.File]::ReadAllLines($workerState.ResultPath)) {
          if ([string]::IsNullOrWhiteSpace($line)) {
            continue
          }
          $row = $line | ConvertFrom-Json
          $resultByName[[string]$row.Name] = $row
        }
      }
    }

    $ownerByName = @{}
    $expected = [Collections.Generic.List[string]]::new()
    for ($i = 0; $i -lt $script:CaseGroups.Count; $i += 1) {
      foreach ($name in $script:CaseGroups[$i]) {
        $expected.Add($name)
        $ownerByName[$name] = $i
      }
    }
    foreach ($name in $expected) {
      $totalCases += 1
      $row = $resultByName[$name]
      if ($null -eq $row) {
        $issue = $issueByWorker[$ownerByName[$name]]
        if ([string]::IsNullOrEmpty($issue)) {
          $issue = 'no test result reported'
        }
        $failedCases.Add("${name}: $issue")
        Write-Host ("[FAIL] {0} (missing)" -f $name)
        Write-Host ("       " + $issue)
        continue
      }
      $totalAsserts += [int]$row.Asserts
      if ([string]$row.Status -eq 'PASS') {
        $note = [string]$row.Note
        $suffix = ''
        if ($note.Length -gt 0) {
          $suffix = " ($note)"
        }
        Write-Host (
          "[PASS] {0} ({1} ms){2}" -f $name, [long]$row.Ms, $suffix
        )
      }
      else {
        $message = [string]$row.Message
        $failedCases.Add("${name}: $message")
        Write-Host ("[FAIL] {0} ({1} ms)" -f $name, [long]$row.Ms)
        Write-Host ("       " + $message)
      }
    }
    foreach ($workerState in $workers) {
      if ($workerState.Issue.Length -eq 0) {
        continue
      }
      $allReported = $true
      foreach ($name in @($workerState.Cases)) {
        if ($null -eq $resultByName[$name]) {
          $allReported = $false
        }
      }
      if ($allReported) {
        $failedCases.Add("worker $($workerState.Index): $($workerState.Issue)")
      }
    }
  }
  finally {
    foreach ($workerState in $workers) {
      Stop-AsyncProcess $workerState.Handle
    }
    Stop-LockLocker
    Remove-TestRoot $script:TestRoot
  }

  $runWatch.Stop()
  Write-Host ''
  if ($failedCases.Count -eq 0) {
    Write-Host ("All {0} tests passed ({1} assertions) in {2:N1}s" -f (
      $totalCases, $totalAsserts, $runWatch.Elapsed.TotalSeconds
    ))
    exit 0
  }
  Write-Host ("{0} of {1} tests failed ({2} assertions) in {3:N1}s" -f (
    $failedCases.Count, $totalCases, $totalAsserts,
    $runWatch.Elapsed.TotalSeconds
  ))
  foreach ($failure in $failedCases) {
    Write-Host ("  - " + $failure)
  }
  exit 1
}

try {
  Invoke-TestCase 'metadata: csproj and manifest agree' {
    [xml]$csprojXml = [IO.File]::ReadAllText($script:Csproj)
    $versionNode = $csprojXml.SelectSingleNode(
      '/Project/PropertyGroup/Version'
    )
    Assert-True ($null -ne $versionNode) 'csproj has Version'
    $csprojVersion = $versionNode.InnerText.Trim()
    $data = Import-PowerShellDataFile -LiteralPath $script:RepoPsd1
    Assert-Equal $data.ModuleVersion $csprojVersion 'ModuleVersion matches'
    Assert-Equal $data.RootModule 'Omm.psm1' 'RootModule'
    Assert-Equal $data.PowerShellVersion '7.6' 'PowerShellVersion'
    $assemblies = @($data.RequiredAssemblies)
    Assert-Equal $assemblies.Count 1 'one required assembly'
    Assert-Equal $assemblies[0] 'Omm.dll' 'RequiredAssemblies value'
    foreach ($key in @(
      'FunctionsToExport',
      'CmdletsToExport',
      'VariablesToExport',
      'AliasesToExport'
    )) {
      Assert-Equal (@($data[$key]).Count) 0 "$key is empty"
    }
    $guid = [Guid]::Empty
    $hasGuid = [Guid]::TryParse([string]$data.GUID, [ref]$guid)
    Assert-True ($hasGuid -and $guid -ne [Guid]::Empty) 'GUID is valid'
    Assert-Equal $data.Author 'Omm contributors' 'Author'
    Assert-Equal $data.CompanyName 'Omm contributors' 'CompanyName'
    Assert-Equal $data.Copyright '(c) Omm contributors' 'Copyright'
    $psData = $data.PrivateData.PSData
    $tags = (@($psData.Tags)) -join ','
    Assert-Equal $tags 'omm,memory,markdown,powershell' 'Tags'
    $projectUri = $psData.ProjectUri
    Assert-Equal $projectUri 'https://github.com/chz-cn/omm' 'ProjectUri'
    Assert-Equal (
      $psData.LicenseUri
    ) 'https://github.com/chz-cn/omm/blob/main/LICENSE' 'LicenseUri'
    $psm1Lines = [IO.File]::ReadAllLines($script:RepoPsm1)
    Assert-Equal $psm1Lines[0] '#Requires -Version 7.6' 'psm1 requires 7.6'
    $psm1Text = [IO.File]::ReadAllText($script:RepoPsm1)
    Assert-Contains $psm1Text 'Set-StrictMode -Version Latest' 'strict mode'
    Assert-Contains (
      $psm1Text
    ) 'System.Management.Automation.TypeAccelerators' 'psm1 accelerators'
    $psd1Text = [IO.File]::ReadAllText($script:RepoPsd1)
    Assert-Contains $psd1Text (
      "RequiredAssemblies = @('Omm.dll')"
    ) 'psd1 line'
  }

  Invoke-TestCase 'imports: direct repo manifest and psm1 fail clearly' {
    $escapedPsd1 = $script:RepoPsd1.Replace("'", "''")
    $directManifest = Invoke-IsolatedRunspace -CommandText (
      "Import-Module '$escapedPsd1' -Force"
    )
    Assert-True (
      $directManifest.ExitCode -ne 0
    ) 'direct psd1 import fails'

    $escapedPsm1 = $script:RepoPsm1.Replace("'", "''")
    $directPsm1 = Invoke-IsolatedRunspace -CommandText (
      "Import-Module '$escapedPsm1' -Force"
    )
    Assert-True ($directPsm1.ExitCode -ne 0) 'direct psm1 import fails'
    Assert-Contains $directPsm1.Output (
      'install.ps1'
    ) 'points to install.ps1'
    $psm1Out = $directPsm1.Output
    Assert-Contains $psm1Out (
      'Omm.Storage.Repository'
    ) 'names missing type'
  }

  Invoke-TestCase 'install: real publish installs layout and profile' {
    $caseDir = New-CaseDir 'install-real'
    $modules = Join-Path $caseDir 'Modules'
    $profile = Join-Path $caseDir 'profile.ps1'
    $result = Invoke-Install -Arguments @(
      '-ModulesPath', $modules, '-ProfilePath', $profile
    )
    Assert-Success $result 'install with real dotnet publish'

    $target = Join-Path (Join-Path $modules 'Omm') $script:ModuleVersion
    $psd1 = Join-Path $target 'Omm.psd1'
    $psm1 = Join-Path $target 'Omm.psm1'
    $dll = Join-Path $target 'Omm.dll'
    $markerPath = Join-Path $target 'omm-module.json'
    foreach ($path in @($psd1, $psm1, $dll, $markerPath)) {
    Assert-True (Test-Path -LiteralPath $path) "installed file exists: $path"
    }
    $psm1Hash = Get-TestSha256 $psm1
    $repoPsm1Hash = Get-TestSha256 $script:RepoPsm1
    Assert-Equal $psm1Hash $repoPsm1Hash 'psm1 verbatim'

    $installedData = Import-PowerShellDataFile -LiteralPath $psd1
    Assert-Equal $installedData.ModuleVersion (
      $script:ModuleVersion
    ) 'installed ModuleVersion'
    Assert-Equal (
      (@($installedData.RequiredAssemblies)) -join ','
    ) 'Omm.dll' 'installed RequiredAssemblies'
    $psVersion = $installedData.PowerShellVersion
    Assert-Equal $psVersion '7.6' 'installed PowerShellVersion'
    Assert-Equal $installedData.RootModule 'Omm.psm1' 'installed RootModule'
    foreach ($key in @(
      'FunctionsToExport',
      'CmdletsToExport',
      'VariablesToExport',
      'AliasesToExport'
    )) {
      Assert-Equal (@($installedData[$key]).Count) 0 "installed $key empty"
    }

    $marker = Read-MarkerData $markerPath
    Assert-Equal ([long]$marker['schema']) 1 'marker schema'
    Assert-Equal $marker['module'] 'Omm' 'marker module'
    Assert-Equal $marker['version'] $script:ModuleVersion 'marker version'
    $guid = [Guid]::Empty
    Assert-True (
      [Guid]::TryParse([string]$marker['installId'], [ref]$guid) -and
      $guid -ne [Guid]::Empty
    ) 'marker installId is a GUID'
    Assert-Equal $marker['dll'] 'Omm.dll' 'marker dll'
    Assert-True (
      [string]$marker['dllSha256'] -cmatch '^[0-9a-f]{64}$'
    ) 'marker hash is 64 lowercase hex'
    $dllHash = Get-TestSha256 $dll
    Assert-Equal $marker['dllSha256'] $dllHash 'marker hash matches dll'
    Assert-Equal $marker['profilePath'] $profile 'marker profilePath'

    $profileBytes = [IO.File]::ReadAllBytes($profile)
    Assert-True ($profileBytes[0] -eq [byte][char]'#') 'new profile has no BOM'
    Assert-True (-not ($profileBytes -contains 13)) 'new profile uses LF'
    $profileText = Read-Utf8Text $profile
    $expectedProfile = (Get-ExpectedBlock -Psd1Path $psd1) + "`n"
    Assert-Equal $profileText $expectedProfile 'profile block exact'
    $beginMarker = '# >>> omm module >>>'
    $beginCount = [regex]::Matches(
      $profileText,
      [regex]::Escape($beginMarker)
    ).Count
    Assert-Equal $beginCount 1 'single begin marker'

    $cmdTemplate = @'
Import-Module '__PSD1__' -Force
$names = @(
  'OmmRepository', 'OmmSliceId', 'OmmSliceAppend',
  'Omm.Storage.Repository', 'Omm.Slices.SliceId', 'Omm.Slices.SliceAppend'
)
foreach ($n in $names) {
  if ($null -eq ($n -as [type])) { throw "missing type: $n" }
}
$cmds = @(Get-Command -Module Omm)
if ($cmds.Count -ne 0) { throw 'module exported commands' }
$root = Join-Path ([IO.Path]::GetTempPath()) (
  'omm-child-' + [Guid]::NewGuid().ToString('N')
)
try {
  $null = [IO.Directory]::CreateDirectory((Join-Path $root 'identities/alice'))
  $open = [OmmRepository]::TryOpen($root)
  if ($open.Item2 -ne [Omm.Slices.OpenRepositoryError]::None) {
    throw "open failed: $($open.Item2)"
  }
  $created = $open.Item1.CreateSliceAppend('alice', [OmmSliceAppend]::Divider)
  if ($created.Error -ne [Omm.Slices.CreateSliceError]::None) {
    throw "create failed: $($created.Error)"
  }
  if (-not $created.Meta.Id.IsValid) { throw 'invalid slice id' }
  if (-not ([OmmSliceId]::New.Invoke()).IsValid) { throw 'invalid new id' }
  Write-Output 'child-ok'
}
finally {
  Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
}
'@
    $command = $cmdTemplate.Replace('__PSD1__', $psd1.Replace("'", "''"))
    $child = Invoke-IsolatedRunspace -CommandText $command
    Assert-Success $child 'child import and TryOpen'
    Assert-Contains $child.StdOut 'child-ok' 'child output'
  }

  Invoke-TestCase 'install: repeat install reuses files and imports twice' {
    $installed = New-InstalledCase 'idempotent'
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $first = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $first 'first install with profile'
    $markerBefore = [IO.File]::ReadAllText($installed.Marker)
    $profileBefore = [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    $markerData = Read-MarkerData $installed.Marker
    $installIdBefore = [string]$markerData['installId']
    $dllHashBefore = Get-TestSha256 (Join-Path $installed.Target 'Omm.dll')

    $second = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules, '-ProfilePath', $profile
    )
    Assert-Success $second 'repeat install reuses existing module'
    Assert-Contains $second.StdOut (
      $installed.Target
    ) 'repeat output mentions target'
    $markerData2 = Read-MarkerData $installed.Marker
    $installId2 = $markerData2['installId']
    Assert-Equal $installId2 $installIdBefore 'installId kept'
    Assert-Equal (
      [IO.File]::ReadAllText($installed.Marker)
    ) $markerBefore 'marker unchanged'
    Assert-Equal (
      Get-TestSha256 (Join-Path $installed.Target 'Omm.dll')
    ) $dllHashBefore 'dll unchanged'
    Assert-Equal (
      [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    ) $profileBefore 'profile unchanged'
    Assert-Equal (
      [regex]::Matches(
        (Read-Utf8Text $profile),
        [regex]::Escape('# >>> omm module >>>')
      ).Count
    ) 1 'profile still has one block'

    $forceTemplate = @'
Import-Module '__PSD1__' -Force
Import-Module '__PSD1__' -Force
foreach ($n in @('OmmRepository', 'OmmSliceId', 'OmmSliceAppend')) {
  if ($null -eq ($n -as [type])) { throw "missing accelerator: $n" }
}
Write-Output 'force-ok'
'@
    $forceCommand = $forceTemplate.Replace(
      '__PSD1__',
      $installed.Psd1.Replace("'", "''")
    )
    $forceChild = Invoke-IsolatedRunspace -CommandText $forceCommand
    Assert-Success $forceChild 'Import-Module -Force twice'
    Assert-Contains $forceChild.StdOut 'force-ok' 'force import output'
  }

  Invoke-TestCase 'install: falls back to hash DLL when Omm.dll is locked' {
    $installed = New-InstalledCase 'lock-fallback'
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $init = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $init 'base install with profile'
    $profileBefore = [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))

    $lockProcess = Start-LockProcess -Psd1Path $installed.Psd1
    try {
      $forced = Invoke-Install -Arguments @(
        '-ModulesPath', $installed.Modules,
        '-ProfilePath', $profile,
        '-DllPath', $script:LockDll,
        '-Force'
      )
      Assert-Success $forced 'force install with different DLL while locked'
    }
    finally {
      Stop-LockProcess $lockProcess
    }

    $fallbackName = 'Omm.' + $script:LockHash.Substring(0, 8) + '.dll'
    $fallbackPath = Join-Path $installed.Target $fallbackName
    Assert-True (Test-Path -LiteralPath $fallbackPath) 'fallback DLL created'
    $fallbackHash = Get-TestSha256 $fallbackPath
    Assert-Equal $fallbackHash $script:LockHash 'fallback hash'
    Assert-Equal (
      Get-TestSha256 (Join-Path $installed.Target 'Omm.dll')
    ) $script:BaseHash 'original Omm.dll untouched'
    $psd1Data = Import-PowerShellDataFile -LiteralPath $installed.Psd1
    Assert-Equal (
      (@($psd1Data.RequiredAssemblies)) -join ','
    ) $fallbackName 'installed psd1 points at fallback'
    $marker = Read-MarkerData $installed.Marker
    Assert-Equal $marker['dll'] $fallbackName 'marker dll is fallback'
    Assert-Equal $marker['dllSha256'] $script:LockHash 'marker lock hash'
    $fallbackFiles = @(
      Get-ChildItem -LiteralPath $installed.Target -File |
        Where-Object { $_.Name -cmatch '^Omm\.[0-9a-f]{8}\.dll$' }
    )
    Assert-Equal $fallbackFiles.Count 1 'exactly one fallback DLL'
    Assert-Equal (
      [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    ) $profileBefore 'profile unchanged when psd1 path is the same'
  }

  Invoke-TestCase 'install: reuses locked Omm.dll when content is identical' {
    $installed = New-InstalledCase 'lock-same'
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $init = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $init 'base install with profile'

    $lockProcess = Start-LockProcess -Psd1Path $installed.Psd1
    try {
      $forced = Invoke-Install -Arguments @(
        '-ModulesPath', $installed.Modules,
        '-ProfilePath', $profile,
        '-DllPath', $script:BaseDll,
        '-Force'
      )
      Assert-Success $forced 'force install with identical DLL while locked'
    }
    finally {
      Stop-LockProcess $lockProcess
    }

    Assert-Equal (
      Get-TestSha256 (Join-Path $installed.Target 'Omm.dll')
    ) $script:BaseHash 'Omm.dll content kept'
    $fallbackFiles = @(
      Get-ChildItem -LiteralPath $installed.Target -File |
        Where-Object { $_.Name -cmatch '^Omm\.[0-9a-f]{8}\.dll$' }
    )
    Assert-Equal $fallbackFiles.Count 0 'no fallback DLL created'
    $psd1Data = Import-PowerShellDataFile -LiteralPath $installed.Psd1
    Assert-Equal (
      (@($psd1Data.RequiredAssemblies)) -join ','
    ) 'Omm.dll' 'psd1 stays on Omm.dll'
    $marker = Read-MarkerData $installed.Marker
    Assert-Equal $marker['dll'] 'Omm.dll' 'marker dll stays Omm.dll'
    Assert-Equal $marker['dllSha256'] $script:BaseHash 'marker hash unchanged'
  }

  Invoke-TestCase 'install: removes stale unlocked fallback DLLs' {
    $installed = New-InstalledCase 'cleanup-old'
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $init = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $init 'base install with profile'
    $fallbackName = 'Omm.' + $script:LockHash.Substring(0, 8) + '.dll'
    $fallbackPath = Join-Path $installed.Target $fallbackName
    $fixture = Get-FallbackFixture
    Copy-Item -LiteralPath (Join-Path $fixture $fallbackName) `
      -Destination $fallbackPath
    Assert-True (Test-Path -LiteralPath $fallbackPath) 'fallback DLL exists'

    $back = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll,
      '-Force'
    )
    Assert-Success $back 'base reinstall after unlock'
    $fallbackExists = Test-Path -LiteralPath $fallbackPath
    Assert-True (-not $fallbackExists) 'fallback removed'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
    ) 'Omm.dll present'
    $psd1Data = Import-PowerShellDataFile -LiteralPath $installed.Psd1
    Assert-Equal (
      (@($psd1Data.RequiredAssemblies)) -join ','
    ) 'Omm.dll' 'psd1 back on Omm.dll'
    $marker = Read-MarkerData $installed.Marker
    Assert-Equal $marker['dll'] 'Omm.dll' 'marker back on Omm.dll'
  }

  Invoke-TestCase 'install: skips a locked stale fallback DLL with a warning' {
    $installed = New-InstalledCase 'cleanup-locked'
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $init = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $init 'base install with profile'

    $fallbackName = 'Omm.' + $script:LockHash.Substring(0, 8) + '.dll'
    $fallbackPath = Join-Path $installed.Target $fallbackName
    $fixture = Get-FallbackFixture
    Copy-Item -LiteralPath (Join-Path $fixture $fallbackName) `
      -Destination $fallbackPath
    Assert-True (Test-Path -LiteralPath $fallbackPath) 'fallback DLL exists'

    $lock = Start-LockProcess -DllPath $fallbackPath
    try {
      $back = Invoke-Install -Arguments @(
        '-ModulesPath', $installed.Modules,
        '-ProfilePath', $profile,
        '-DllPath', $script:BaseDll,
        '-Force'
      )
      Assert-Success $back 'base reinstall while old fallback is locked'
    }
    finally {
      Stop-LockProcess $lock
    }

    Assert-Contains $back.Output $fallbackName 'warning names the skipped DLL'
    Assert-True (Test-Path -LiteralPath $fallbackPath) 'locked fallback kept'
    Assert-Equal (
      Get-TestSha256 (Join-Path $installed.Target 'Omm.dll')
    ) $script:BaseHash 'Omm.dll is base content'
    $psd1Data = Import-PowerShellDataFile -LiteralPath $installed.Psd1
    Assert-Equal (
      (@($psd1Data.RequiredAssemblies)) -join ','
    ) 'Omm.dll' 'psd1 points at Omm.dll'
    $marker = Read-MarkerData $installed.Marker
    Assert-Equal $marker['dll'] 'Omm.dll' 'marker dll is Omm.dll'
  }

  Invoke-TestCase 'install: reuse rejects different DLL and changed files' {
    $installed = New-InstalledCase 'reuse-mismatch'
    $markerBefore = [IO.File]::ReadAllText($installed.Marker)
    $dllPath = Join-Path $installed.Target 'Omm.dll'
    $dllHash = Get-TestSha256 $dllPath

    $same = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-DllPath', $script:BaseDll,
      '-SkipProfile'
    )
    Assert-Success $same 'reuse with identical DLL succeeds'
    Assert-Contains $same.StdOut (
      'Omm module reused:'
    ) 'identical DLL reports reuse'

    $diff = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-DllPath', $script:LockDll,
      '-SkipProfile'
    )
    Assert-Failure $diff 'reuse with different DLL rejected'
    Assert-Contains $diff.StdErr '-Force' 'different DLL asks for Force'
    Assert-Equal (Get-TestSha256 $dllPath) $dllHash 'dll kept after mismatch'
    $markerAfter = [IO.File]::ReadAllText($installed.Marker)
    Assert-Equal $markerAfter $markerBefore 'marker kept after mismatch'

    $copy = New-RepoCopy -Name 'reuse-psm1-change'
    $copyMods = Join-Path $copy.Root 'Modules'
    $null = Copy-BaseInstalled -ModulesPath $copyMods
    $copyArgs = @(
      '-ModulesPath', $copyMods,
      '-SkipProfile',
      '-DllPath', $script:BaseDll
    )
    $first = Invoke-Install -ScriptPath $copy.Script -Arguments $copyArgs
    Assert-Success $first 'install from repo copy'
    $copyTarget = Join-Path (Join-Path $copyMods 'Omm') (
      $script:ModuleVersion
    )
    $copyPsm1 = Join-Path $copyTarget 'Omm.psm1'
    $copyPsd1 = Join-Path $copyTarget 'Omm.psd1'
    $psm1Before = Get-TestSha256 $copyPsm1
    $psd1Before = Get-TestSha256 $copyPsd1

    $repoCopyPsm1 = Join-Path $copy.Root 'src/psmodule/Omm.psm1'
    [IO.File]::AppendAllText(
      $repoCopyPsm1,
      "`n# changed`n",
      [Text.UTF8Encoding]::new($false)
    )
    $psm1Changed = Invoke-Install -ScriptPath $copy.Script -Arguments $copyArgs
    Assert-Failure $psm1Changed 'changed psm1 rejected without Force'
    Assert-Contains $psm1Changed.StdErr '-Force' 'changed psm1 asks for Force'
    Assert-Equal (Get-TestSha256 $copyPsm1) $psm1Before 'installed psm1 kept'
    Assert-Equal (Get-TestSha256 $copyPsd1) $psd1Before 'installed psd1 kept'

    $repoCopyPsd1 = Join-Path $copy.Root 'src/psmodule/Omm.psd1'
    $psd1Text = [IO.File]::ReadAllText($repoCopyPsd1)
    $psd1Text = $psd1Text.Replace(
      "Author = 'Omm contributors'",
      "Author = 'Omm contributors 2'"
    )
    [IO.File]::WriteAllText(
      $repoCopyPsd1,
      $psd1Text,
      [Text.UTF8Encoding]::new($false)
    )
    $psd1Changed = Invoke-Install -ScriptPath $copy.Script -Arguments $copyArgs
    Assert-Failure $psd1Changed 'changed psd1 rejected without Force'
    Assert-Contains $psd1Changed.StdErr '-Force' 'changed psd1 asks for Force'
    Assert-Equal (Get-TestSha256 $copyPsd1) $psd1Before 'psd1 kept on change'

    $forced = Invoke-Install -ScriptPath $copy.Script -Arguments (
      $copyArgs + @('-Force')
    )
    Assert-Success $forced 'Force updates changed psm1 and psd1'
    Assert-Equal (
      Get-TestSha256 $copyPsm1
    ) (Get-TestSha256 $repoCopyPsm1) 'psm1 updated by Force'
    $forcedPsd1Text = Read-Utf8Text $copyPsd1
    Assert-Contains $forcedPsd1Text (
      "Author = 'Omm contributors 2'"
    ) 'psd1 updated by Force'
  }

  Invoke-TestCase 'install: self-check failure requires Force' {
    $copy = New-RepoCopy -Name 'selfcheck-failure'
    $copyMods = Join-Path $copy.Root 'Modules'
    $copyArgs = @(
      '-ModulesPath', $copyMods,
      '-SkipProfile',
      '-DllPath', $script:BaseDll
    )
    $copyPsm1 = Join-Path $copy.Root 'src/psmodule/Omm.psm1'
    [IO.File]::WriteAllText(
      $copyPsm1,
      "throw 'selfcheck boom'`n",
      [Text.UTF8Encoding]::new($false)
    )
    $failed = Invoke-Install -ScriptPath $copy.Script -Arguments $copyArgs
    Assert-Failure $failed 'broken psm1 fails self-check'
    $target = Join-Path (Join-Path $copyMods 'Omm') $script:ModuleVersion
    $marker = Join-Path $target 'omm-module.json'
    Assert-True (
      -not (Test-Path -LiteralPath $marker)
    ) 'marker absent after failure'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $target 'Omm.psd1')
    ) 'diagnostic psd1 kept after failure'

    $retry = Invoke-Install -ScriptPath $copy.Script -Arguments $copyArgs
    Assert-Failure $retry 'retry without Force still fails'
    Assert-Contains $retry.StdErr '-Force' 'retry asks for Force'
    Assert-True (-not (Test-Path -LiteralPath $marker)) 'marker still absent'

    Copy-Item -LiteralPath $script:RepoPsm1 -Destination $copyPsm1 -Force
    $forced = Invoke-Install -ScriptPath $copy.Script -Arguments (
      $copyArgs + @('-Force')
    )
    Assert-Success $forced 'Force install succeeds after fixing psm1'
    Assert-True (Test-Path -LiteralPath $marker) 'marker written after success'
  }

  Invoke-TestCase 'install: cleans stale temps and rejects symlinked entries' {
    $installed = New-InstalledCase 'temp-residue'
    $tempName = 'Omm.dll.tmp.' + [Guid]::NewGuid().ToString('N')
    $tempPath = Join-Path $installed.Target $tempName
    [IO.File]::WriteAllText($tempPath, 'stale')
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-DllPath', $script:BaseDll,
      '-SkipProfile'
    )
    Assert-Success $res 'reuse cleans stale temp file'
    Assert-True (-not (Test-Path -LiteralPath $tempPath)) 'temp file removed'

    $temp2 = Join-Path $installed.Target (
      'Omm.dll.tmp.' + [Guid]::NewGuid().ToString('N')
    )
    [IO.File]::WriteAllText($temp2, 'stale2')
    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Success $uninstall 'uninstall cleans stale temp file'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $installed.Modules 'Omm'))
    ) 'module dir removed with temp residue'

    $linkCase = New-CaseDir 'install-symlink-child'
    $linkMods = Join-Path $linkCase 'Modules'
    $linkTargetDir = Join-Path (Join-Path $linkMods 'Omm') (
      $script:ModuleVersion
    )
    $null = [IO.Directory]::CreateDirectory($linkTargetDir)
    $outside = Join-Path $linkCase 'outside.txt'
    [IO.File]::WriteAllText($outside, 'outside')
    $linkPath = Join-Path $linkTargetDir 'Omm.psm1'
    $created = $false
    try {
      $null = New-Item -ItemType SymbolicLink `
        -Path $linkPath -Target $outside -ErrorAction Stop
      $created = $true
    }
    catch {
      $created = $false
    }
    if (-not $created) {
      $script:CaseNote = 'skipped: symbolic links unavailable'
      return
    }
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $linkMods,
      '-DllPath', $script:BaseDll,
      '-SkipProfile',
      '-Force'
    )
    Assert-Failure $res 'symlinked target child rejected'
    Assert-Contains $res.StdErr 'symbolic link' 'symlink rejection names link'
    Assert-Equal (
      [IO.File]::ReadAllText($outside)
    ) 'outside' 'link target untouched'
  }

  Invoke-TestCase 'uninstall: removes files and restores profile' {
    $installed = New-InstalledCase 'uninstall-basic'
    $caseDir = $installed.Dir
    $modules = $installed.Modules
    $profile = Join-Path $caseDir 'profile.ps1'
    $original = "# my profile`nSet-Alias ll Get-ChildItem`n"
    [IO.File]::WriteAllText(
      $profile,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $install = Invoke-Install -Arguments @(
      '-ModulesPath', $modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $install 'install before uninstall'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
    ) 'module installed'
    $withBlock = Read-Utf8Text $profile
    Assert-True (
      $withBlock.StartsWith($original)
    ) 'profile keeps original'
    Assert-Contains $withBlock '# >>> omm module >>>' 'profile got block'

    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $modules
    )
    Assert-Success $uninstall 'uninstall succeeds'
    Assert-Contains $uninstall.StdOut (
      "Removed Omm block from profile: $profile"
    ) 'uninstall output reports removed profile block'
    Assert-Contains $uninstall.StdOut (
      'loaded Omm'
    ) 'uninstall output reminds to close shells'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $modules 'Omm'))
    ) 'Omm directory removed'
    Assert-Equal (Read-Utf8Text $profile) $original 'profile restored exactly'

    $uninstallAgain = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $modules
    )
    Assert-Success $uninstallAgain 'second uninstall succeeds'
    Assert-Equal (Read-Utf8Text $profile) $original 'profile still restored'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $modules 'Omm'))
    ) 'Omm directory still absent'
  }

  Invoke-TestCase 'uninstall: missing profile and ProfilePath override' {
    $installed = New-InstalledCase 'uninstall-missing-profile'
    $profile = Join-Path $installed.Dir 'gone.ps1'
    $install = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $install 'install with profile to delete'
    [IO.File]::Delete($profile)
    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Success $uninstall 'uninstall succeeds when profile is missing'
    $profileExists = Test-Path -LiteralPath $profile
    Assert-True (-not $profileExists) 'missing profile not recreated'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $installed.Modules 'Omm'))
    ) 'module removed with missing profile'

    $overrideCase = New-InstalledCase 'uninstall-override'
    $recorded = Join-Path $overrideCase.Dir 'recorded.ps1'
    $override = Join-Path $overrideCase.Dir 'override.ps1'
    $original = "# recorded`n"
    [IO.File]::WriteAllText(
      $recorded,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $install2 = Invoke-Install -Arguments @(
      '-ModulesPath', $overrideCase.Modules,
      '-ProfilePath', $recorded,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $install2 'install with recorded profile'
    $recordedWithBlock = Read-Utf8Text $recorded
    [IO.File]::WriteAllText(
      $override,
      $recordedWithBlock,
      [Text.UTF8Encoding]::new($false)
    )
    $uninstall2 = Invoke-Install -Arguments @(
      '-Uninstall',
      '-ModulesPath', $overrideCase.Modules,
      '-ProfilePath', $override
    )
    Assert-Success $uninstall2 'uninstall with -ProfilePath override'
    $overrideText = Read-Utf8Text $override
    Assert-Equal $overrideText $original 'override block removed'
    Assert-Equal (
      Read-Utf8Text $recorded
    ) $recordedWithBlock 'recorded profile untouched by override'
  }

  Invoke-TestCase 'uninstall: locked DLL keeps profile and marker' {
    $installed = New-InstalledCase 'uninstall-locked'
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $original = "# locked`n"
    [IO.File]::WriteAllText(
      $profile,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $install = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $install 'install before locked uninstall'
    $profileBefore = [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    $markerBefore = [IO.File]::ReadAllText($installed.Marker)

    $lockProcess = Start-LockProcess -Psd1Path $installed.Psd1
    try {
      $uninstall = Invoke-Install -Arguments @(
        '-Uninstall', '-ModulesPath', $installed.Modules
      )
      Assert-Failure $uninstall 'uninstall rejects loaded DLL'
    }
    finally {
      Stop-LockProcess $lockProcess
    }

    Assert-Equal (
      [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    ) $profileBefore 'profile unchanged after failed uninstall'
    Assert-Equal (
      [IO.File]::ReadAllText($installed.Marker)
    ) $markerBefore 'marker kept'
    Assert-True (Test-Path -LiteralPath $installed.Psd1) 'psd1 kept'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
    ) 'dll kept'

    $after = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Success $after 'uninstall succeeds after lock released'
    $restored = Read-Utf8Text $profile
    Assert-Equal $restored $original 'profile restored after retry'
  }

  Invoke-TestCase 'uninstall: removes fallback DLL and restores profile' {
    $state = New-FallbackInstalled 'uninstall-fallback'
    $installed = $state.Installed
    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Success $uninstall 'uninstall with leftover fallback DLL succeeds'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $installed.Modules 'Omm'))
    ) 'module directory removed with fallback'
    Assert-Equal (
      Read-Utf8Text $state.Profile
    ) $state.Original 'profile restored with fallback present'
  }

  Invoke-TestCase 'uninstall: locked fallback DLL fails and retries safely' {
    $state = New-FallbackInstalled 'uninstall-fallback-locked'
    $installed = $state.Installed
    $profileBefore = [Convert]::ToHexString(
      [IO.File]::ReadAllBytes($state.Profile)
    )
    $markerBefore = [IO.File]::ReadAllText($installed.Marker)
    $lock = Start-LockProcess -Psd1Path $installed.Psd1
    try {
      $failed = Invoke-Install -Arguments @(
        '-Uninstall', '-ModulesPath', $installed.Modules
      )
      Assert-Failure $failed 'uninstall rejects locked fallback DLL'
      Assert-Contains $failed.StdErr (
        $state.FallbackName
      ) 'error names locked fallback'
    }
    finally {
      Stop-LockProcess $lock
    }
    Assert-Equal (
      [Convert]::ToHexString([IO.File]::ReadAllBytes($state.Profile))
    ) $profileBefore 'profile kept when fallback locked'
    $markerAfter = [IO.File]::ReadAllText($installed.Marker)
    Assert-Equal $markerAfter $markerBefore 'marker kept when fallback locked'
    Assert-True (
      Test-Path -LiteralPath $state.FallbackPath
    ) 'fallback kept when locked'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
    ) 'Omm.dll kept when fallback locked'
    $retry = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Success $retry 'uninstall succeeds after fallback unlock'
    Assert-Equal (
      Read-Utf8Text $state.Profile
    ) $state.Original 'profile restored after fallback retry'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $installed.Modules 'Omm'))
    ) 'module directory removed after fallback retry'
  }

  Invoke-TestCase 'uninstall: rejects markers with wrong field types' {
    $installed = New-InstalledCase 'uninstall-marker-types'
    $originalData = Read-MarkerData $installed.Marker
    $cases = @(
      @{ Name = 'schema-string'; Key = 'schema'; Value = '1' }
      @{ Name = 'installId-number'; Key = 'installId'; Value = 123 }
      @{ Name = 'profilePath-number'; Key = 'profilePath'; Value = 42 }
    )
    foreach ($case in $cases) {
      $data = @{}
      foreach ($key in $originalData.Keys) {
        $data[$key] = $originalData[$key]
      }
      $data[$case.Key] = $case.Value
      $text = ($data | ConvertTo-Json -Depth 4) + "`n"
      [IO.File]::WriteAllText(
        $installed.Marker,
        $text,
        [Text.UTF8Encoding]::new($false)
      )
      $res = Invoke-Install -Arguments @(
        '-Uninstall', '-ModulesPath', $installed.Modules
      )
      Assert-Failure $res "wrong marker field type rejected: $($case.Name)"
      Assert-True (
        Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
      ) "dll kept on bad marker: $($case.Name)"
    }
  }

  Invoke-TestCase 'uninstall: rejects bad markers and unknown files' {
    $caseA = New-CaseDir 'uninstall-no-marker'
    $modsA = Join-Path $caseA 'Modules'
    $targetA = Join-Path (Join-Path $modsA 'Omm') $script:ModuleVersion
    $null = [IO.Directory]::CreateDirectory($targetA)
    [IO.File]::WriteAllText((Join-Path $targetA 'Omm.psd1'), '@{}')
    [IO.File]::WriteAllText((Join-Path $targetA 'Omm.psm1'), '')
    $resA = Invoke-Install -Arguments @('-Uninstall', '-ModulesPath', $modsA)
    Assert-Failure $resA 'missing marker rejected'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $targetA 'Omm.psd1')
    ) 'psd1 kept on missing marker'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $targetA 'Omm.psm1')
    ) 'psm1 kept on missing marker'

    $installed = New-InstalledCase 'uninstall-unknown'
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $install = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $install 'install before unknown-file uninstall'
    $profileBefore = [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    $unknown = Join-Path $installed.Target 'notes.txt'
    [IO.File]::WriteAllText($unknown, 'keep me')
    $resB = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Failure $resB 'unknown file rejected'
    Assert-True (Test-Path -LiteralPath $unknown) 'unknown file kept'
    Assert-True (Test-Path -LiteralPath $installed.Marker) 'marker kept'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
    ) 'dll kept on unknown file'
    Assert-Equal (
      [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    ) $profileBefore 'profile unchanged on unknown file'
    [IO.File]::Delete($unknown)

    $marker = Read-MarkerData $installed.Marker
    $marker['installId'] = 'not-a-guid'
    $badMarkerText = ($marker | ConvertTo-Json -Depth 4) + "`n"
    [IO.File]::WriteAllText(
      $installed.Marker,
      $badMarkerText,
      [Text.UTF8Encoding]::new($false)
    )
    $resC = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Failure $resC 'invalid marker rejected'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
    ) 'dll kept on invalid marker'

    $installed2 = New-InstalledCase 'uninstall-unknown-dir'
    $null = [IO.Directory]::CreateDirectory(
      (Join-Path (Join-Path $installed2.Modules 'Omm') 'mystery')
    )
    $resD = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed2.Modules
    )
    Assert-Failure $resD 'unknown directory rejected'
    $versionKept = Test-Path -LiteralPath $installed2.Marker
    Assert-True $versionKept 'version kept on unknown dir'
  }

  Invoke-TestCase 'paths: roots, parents, files, dirs are rejected' {
    $caseDir = New-CaseDir 'path-safety'
    $rootPath = [IO.Path]::GetPathRoot($caseDir)
    $rootVariants = [Collections.Generic.List[string]]::new()
    $rootVariants.Add($rootPath)
    $rootTrim = $rootPath.TrimEnd([char[]]@('\', '/'))
    if ($rootTrim.Length -gt 0) {
      $rootVariants.Add($rootTrim)
      $rootVariants.Add($rootTrim + '/')
      $rootVariants.Add($rootTrim + '\')
      $rootVariants.Add($rootTrim + '\\')
    }
    if ($IsWindows) {
      $rootVariants.Add('\\server\share\')
      $rootVariants.Add('\\server\share')
    }
    foreach ($rootVariant in $rootVariants) {
      $res = Invoke-Install -Arguments @(
        '-ModulesPath', $rootVariant,
        '-SkipProfile',
        '-DllPath', $script:BaseDll
      )
      Assert-Failure $res "root ModulesPath rejected: $rootVariant"
    }

    $dotdot = Join-Path $caseDir 'sub/../Modules'
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $dotdot, '-SkipProfile', '-DllPath', $script:BaseDll
    )
    Assert-Failure $res 'parent segment ModulesPath rejected'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $caseDir 'sub'))
    ) 'nothing created for rejected parent segment'

    $fileMods = Join-Path $caseDir 'module-file.txt'
    [IO.File]::WriteAllText($fileMods, 'not a directory')
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $fileMods, '-SkipProfile', '-DllPath', $script:BaseDll
    )
    Assert-Failure $res 'file ModulesPath rejected'
    $fileModsText = [IO.File]::ReadAllText($fileMods)
    Assert-Equal $fileModsText 'not a directory' 'file untouched'

    $mods = Join-Path $caseDir 'Modules'
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $mods,
      '-ProfilePath', (Join-Path $caseDir 'p/../profile.ps1'),
      '-DllPath', $script:BaseDll
    )
    Assert-Failure $res 'parent segment ProfilePath rejected'
    Assert-True (-not (Test-Path -LiteralPath $mods)) 'no module dir written'

    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $mods,
      '-ProfilePath', $rootPath,
      '-DllPath', $script:BaseDll
    )
    Assert-Failure $res 'root ProfilePath rejected'
    if ($IsWindows) {
      $res = Invoke-Install -Arguments @(
        '-ModulesPath', $mods,
        '-ProfilePath', '\\server\share\',
        '-DllPath', $script:BaseDll
      )
      Assert-Failure $res 'trailing-slash UNC ProfilePath rejected'
    }

    $profileDir = Join-Path $caseDir 'profile-dir'
    $null = [IO.Directory]::CreateDirectory($profileDir)
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $mods,
      '-ProfilePath', $profileDir,
      '-DllPath', $script:BaseDll
    )
    Assert-Failure $res 'directory ProfilePath rejected'
    $modsExists = Test-Path -LiteralPath $mods
    Assert-True (-not $modsExists) 'no module dir for profile dir'

    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $mods,
      '-SkipProfile',
      '-DllPath', (Join-Path $caseDir 'pub/../Omm.dll')
    )
    Assert-Failure $res 'parent segment DllPath rejected'

    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $mods,
      '-SkipProfile',
      '-DllPath', (Join-Path $caseDir 'missing.dll')
    )
    Assert-Failure $res 'missing DllPath rejected'
    $modsExists = Test-Path -LiteralPath $mods
    Assert-True (-not $modsExists) 'no module dir after DllPath errors'

    $res = Invoke-Install -Arguments @('-Uninstall', '-ModulesPath', $rootPath)
    Assert-Failure $res 'uninstall root rejected'
    $res = Invoke-Install -Arguments @('-Uninstall', '-ModulesPath', $dotdot)
    Assert-Failure $res 'uninstall parent segment rejected'
    $res = Invoke-Install -Arguments @('-Uninstall', '-ModulesPath', $fileMods)
    Assert-Failure $res 'uninstall file rejected'
  }

  Invoke-TestCase 'profile: creates nested profile accepts empty' {
    $installed = New-InstalledCase 'profile-basic'
    $block = Get-ExpectedBlock -Psd1Path $installed.Psd1

    $nested = Join-Path $installed.Dir 'nested folder/deep/my profile.ps1'
    $res = Invoke-ProfileInstall $installed $nested
    Assert-Success $res 'install creates nested profile'
    $bytes = [IO.File]::ReadAllBytes($nested)
    Assert-True ($bytes[0] -ne 0xEF) 'new profile has no BOM'
    Assert-True (-not ($bytes -contains 13)) 'new profile uses LF'
    Assert-Equal (Read-Utf8Text $nested) ($block + "`n") 'new profile content'

    $empty = Join-Path $installed.Dir 'empty.ps1'
    [IO.File]::WriteAllBytes($empty, [byte[]]@())
    $res = Invoke-ProfileInstall $installed $empty
    Assert-Success $res 'install into empty file'
    $emptyText = Read-Utf8Text $empty
    Assert-Equal $emptyText ($block + "`n") 'empty file becomes block'

    $noNewline = Join-Path $installed.Dir 'no-newline.ps1'
    $original = 'Set-Alias ll Get-ChildItem'
    [IO.File]::WriteAllText(
      $noNewline,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $res = Invoke-ProfileInstall $installed $noNewline
    Assert-Success $res 'install into no-newline profile'
    Assert-Equal (
      Read-Utf8Text $noNewline
    ) ($original + "`n`n" + $block) 'no-newline profile keeps no final newline'

    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Success $uninstall 'uninstall after no-newline profile'
    Assert-Equal (
      Read-Utf8Text $noNewline
    ) $original 'no-newline profile restored exactly'
  }

  Invoke-TestCase 'profile: preserves CRLF, UTF-8 BOM, and UTF-16 LE BOM' {
    $installed = Get-SharedProfileInstalled
    $block = Get-ExpectedBlock -Psd1Path $installed.Psd1
    $blockCrlf = Get-ExpectedBlock -Psd1Path $installed.Psd1 -Eol "`r`n"

    $crlf = Join-Path $installed.Dir 'crlf.ps1'
    $original = "a=1`r`nb=2`r`n"
    [IO.File]::WriteAllText($crlf, $original, [Text.UTF8Encoding]::new($false))
    $res = Invoke-ProfileInstall $installed $crlf
    Assert-Success $res 'install into CRLF profile'
    $crlfText = Read-Utf8Text $crlf
    Assert-Equal (
      $crlfText
    ) ($original + "`r`n" + $blockCrlf + "`r`n") 'CRLF preserved'
    Assert-True ($crlfText -notmatch "(?<!`r)`n") 'no bare LF introduced'

    $utf8Bom = Join-Path $installed.Dir 'utf8bom.ps1'
    $bom = [byte[]](0xEF, 0xBB, 0xBF)
    $body = [Text.UTF8Encoding]::new($false).GetBytes("hello`n")
    $inputBytes = [byte[]]::new($bom.Length + $body.Length)
    [Array]::Copy($bom, 0, $inputBytes, 0, $bom.Length)
    [Array]::Copy($body, 0, $inputBytes, $bom.Length, $body.Length)
    [IO.File]::WriteAllBytes($utf8Bom, $inputBytes)
    $res = Invoke-ProfileInstall $installed $utf8Bom
    Assert-Success $res 'install into UTF-8 BOM profile'
    $afterBytes = [IO.File]::ReadAllBytes($utf8Bom)
    Assert-True (
      $afterBytes.Length -ge 3 -and $afterBytes[0] -eq 0xEF -and
      $afterBytes[1] -eq 0xBB -and $afterBytes[2] -eq 0xBF
    ) 'UTF-8 BOM kept'
    $afterText = [Text.UTF8Encoding]::new($false, $true).GetString(
      $afterBytes, 3, $afterBytes.Length - 3
    )
    $expectedBomText = "hello`n`n" + $block + "`n"
    Assert-Equal $afterText $expectedBomText 'UTF-8 BOM body updated'

    $utf16 = Join-Path $installed.Dir 'utf16le.ps1'
    $text16 = "hello`r`n"
    $preamble = [Text.Encoding]::Unicode.GetPreamble()
    $body16 = [Text.Encoding]::Unicode.GetBytes($text16)
    $bytes16 = [byte[]]::new($preamble.Length + $body16.Length)
    [Array]::Copy($preamble, 0, $bytes16, 0, $preamble.Length)
    [Array]::Copy($body16, 0, $bytes16, $preamble.Length, $body16.Length)
    [IO.File]::WriteAllBytes($utf16, $bytes16)
    $res = Invoke-ProfileInstall $installed $utf16
    Assert-Success $res 'install into UTF-16 LE profile'
    $after16 = [IO.File]::ReadAllBytes($utf16)
    Assert-True (
      $after16[0] -eq 0xFF -and $after16[1] -eq 0xFE
    ) 'UTF-16 LE BOM kept'
    $after16Text = [Text.Encoding]::Unicode.GetString(
      $after16, 2, $after16.Length - 2
    )
    Assert-Equal (
      $after16Text
    ) ($text16 + "`r`n" + $blockCrlf + "`r`n") 'UTF-16 LE content updated'
  }

  Invoke-TestCase 'profile: preserves UTF-16 BE BOM' {
    $installed = Get-SharedProfileInstalled
    $blockCrlf = Get-ExpectedBlock -Psd1Path $installed.Psd1 -Eol "`r`n"
    $profile = Join-Path $installed.Dir 'utf16be.ps1'
    $text = "hello`r`n"
    $body = [Text.Encoding]::BigEndianUnicode.GetBytes($text)
    $bytes = [byte[]]::new(2 + $body.Length)
    $bytes[0] = 0xFE
    $bytes[1] = 0xFF
    [Array]::Copy($body, 0, $bytes, 2, $body.Length)
    [IO.File]::WriteAllBytes($profile, $bytes)
    $res = Invoke-ProfileInstall $installed $profile
    Assert-Success $res 'install into UTF-16 BE profile'
    $after = [IO.File]::ReadAllBytes($profile)
    Assert-True (
      $after.Length -ge 2 -and $after[0] -eq 0xFE -and $after[1] -eq 0xFF
    ) 'UTF-16 BE BOM kept'
    $afterText = [Text.Encoding]::BigEndianUnicode.GetString(
      $after, 2, $after.Length - 2
    )
    Assert-Equal (
      $afterText
    ) ($text + "`r`n" + $blockCrlf + "`r`n") 'UTF-16 BE content updated'
  }

  Invoke-TestCase 'profile: symlinked profile updates the link target' {
    $installed = Get-SharedProfileInstalled
    $target = Join-Path $installed.Dir 'symlink-target.ps1'
    $link = Join-Path $installed.Dir 'symlink-profile.ps1'
    $original = "# symlink target`n"
    [IO.File]::WriteAllText(
      $target,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $created = $false
    try {
      $null = New-Item -ItemType SymbolicLink `
        -Path $link -Target $target -ErrorAction Stop
      $created = $true
    }
    catch {
      $created = $false
    }
    if (-not $created) {
      $script:CaseNote = 'skipped: symbolic links unavailable'
      return
    }
    $res = Invoke-ProfileInstall $installed $link
    Assert-Success $res 'install through symlinked profile'
    Assert-True (
      $null -ne [IO.FileInfo]::new($link).LinkTarget
    ) 'profile symlink kept'
    $block = Get-ExpectedBlock -Psd1Path $installed.Psd1
    Assert-Equal (
      Read-Utf8Text $target
    ) ($original + "`n" + $block + "`n") 'link target updated'
  }

  Invoke-TestCase 'profile: replaces block and skips identical writes' {
    $installed = Get-SharedProfileInstalled
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $oldBlock = @(
      '# >>> omm module >>>'
      "Import-Module 'C:\old\Omm.psd1' -ErrorAction Stop"
      '# <<< omm module <<<'
    ) -join "`n"
    $content = "# top`n`n$oldBlock`n`n# bottom`n"
    [IO.File]::WriteAllText(
      $profile,
      $content,
      [Text.UTF8Encoding]::new($false)
    )
    $res = Invoke-ProfileInstall $installed $profile
    Assert-Success $res 'install replaces existing block'
    $text = Read-Utf8Text $profile
    $expectedBlock = Get-ExpectedBlock -Psd1Path $installed.Psd1
    $expectedText = "# top`n`n" + $expectedBlock + "`n`n# bottom`n"
    Assert-Equal $text $expectedText 'block replaced in place'
    Assert-True (-not $text.Contains('C:\old')) 'old psd1 path removed'
    Assert-Equal (
      [regex]::Matches($text, [regex]::Escape('# >>> omm module >>>')).Count
    ) 1 'one block after replacement'

    $bytesBefore = [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    $res2 = Invoke-ProfileInstall $installed $profile
    Assert-Success $res2 'second install with same profile'
    $bytesAfter = [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
    Assert-Equal $bytesAfter $bytesBefore 'identical profile not rewritten'
  }

  Invoke-TestCase 'profile: uninstall removes middle block separator cleanly' {
    $installed = New-InstalledCase 'profile-middle-block'
    $profile = Join-Path $installed.Dir 'middle.ps1'
    $block = Get-ExpectedBlock -Psd1Path $installed.Psd1
    $content = "# top`n`n$block`n`n# bottom`n"
    [IO.File]::WriteAllText(
      $profile,
      $content,
      [Text.UTF8Encoding]::new($false)
    )
    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall',
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile
    )
    Assert-Success $uninstall 'uninstall with middle block succeeds'
    Assert-Equal (
      Read-Utf8Text $profile
    ) "# top`n`n# bottom`n" 'block separator removed, no extra blank line'
  }

  Invoke-TestCase 'profile: malformed blocks are rejected unchanged' {
    $installed = Get-SharedProfileInstalled
    $block = Get-ExpectedBlock -Psd1Path $installed.Psd1
    $cases = [ordered]@{
      'begin-only' = "# top`n# >>> omm module >>>`nImport-Module 'x'`n"
      'end-only' = "# top`n# <<< omm module <<<`n"
      'wrong-order' = "# top`n# <<< omm module <<<`n# >>> omm module >>>`n"
      'two-blocks' = "$block`n$block`n"
      'three-begins' = (
        "# >>> omm module >>>`n# >>> omm module >>>`n" +
        "# <<< omm module <<<`n"
      )
    }
    foreach ($name in $cases.Keys) {
      $profile = Join-Path $installed.Dir ($name + '.ps1')
      [IO.File]::WriteAllText(
        $profile,
        $cases[$name],
        [Text.UTF8Encoding]::new($false)
      )
      $before = [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
      $res = Invoke-ProfileInstall $installed $profile
      Assert-Failure $res "malformed profile rejected: $name"
      Assert-Equal (
        [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
      ) $before "malformed profile unchanged: $name"
      Assert-Contains $res.StdErr $profile "error names profile: $name"
    }
  }

  Invoke-TestCase 'profile: spaces, CJK, and single quotes in path work' {
    $caseDir = New-CaseDir 'profile-special'
    $cjk = -join [char[]]@(0x4E2D, 0x6587)
    $modules = Join-Path $caseDir "Mods it's $cjk"
    $dir = Join-Path $caseDir ("prof dir $cjk it's")
    $null = [IO.Directory]::CreateDirectory($dir)
    $profile = Join-Path $dir "my 'profile'.ps1"
    $null = Copy-BaseInstalled -ModulesPath $modules
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $res 'install with special module and profile paths'
    $psd1 = Join-Path (
      Join-Path (Join-Path $modules 'Omm') $script:ModuleVersion
    ) 'Omm.psd1'
    $expected = (Get-ExpectedBlock -Psd1Path $psd1) + "`n"
    $text = Read-Utf8Text $profile
    Assert-Equal $text $expected 'block escapes quotes and keeps CJK'
    Assert-True ($text.Contains("''")) 'single quotes doubled in block'

    $tokens = $null
    $errors = $null
    $null = [Management.Automation.Language.Parser]::ParseFile(
      $profile, [ref]$tokens, [ref]$errors
    )
    Assert-Equal $errors.Count 0 'special profile parses'

    $escapedProfile = $profile.Replace("'", "''")
    $child = Invoke-IsolatedRunspace -CommandText "& '$escapedProfile'"
    Assert-Success $child 'child shell runs the generated profile'
  }

  Invoke-TestCase 'profile: invalid encodings and lone CR rejected' {
    $installed = Get-SharedProfileInstalled
    $cases = @(
      @{
        Name = 'invalid-utf8'
        Bytes = [byte[]](0x68, 0x69, 0xFF, 0x0A)
      }
      @{
        Name = 'utf16-no-bom'
        Bytes = [Text.Encoding]::Unicode.GetBytes("hello`n")
      }
      @{
        Name = 'lone-cr'
        Bytes = [Text.Encoding]::ASCII.GetBytes("a`rb`n")
      }
      @{
        Name = 'utf32-le'
        Bytes = [byte[]](
          0xFF, 0xFE, 0x00, 0x00, 0x61, 0x00, 0x00, 0x00
        )
      }
      @{
        Name = 'nul-byte'
        Bytes = [byte[]](0x61, 0x00, 0x62)
      }
    )
    foreach ($case in $cases) {
      $profile = Join-Path $installed.Dir ($case.Name + '.ps1')
      [IO.File]::WriteAllBytes($profile, $case.Bytes)
      $before = [Convert]::ToHexString($case.Bytes)
      $res = Invoke-ProfileInstall $installed $profile
      Assert-Failure $res "invalid profile rejected: $($case.Name)"
      Assert-Equal (
        [Convert]::ToHexString([IO.File]::ReadAllBytes($profile))
      ) $before "invalid profile unchanged: $($case.Name)"
    }
  }

  Invoke-TestCase 'profile: existing syntax error is rejected without writes' {
    $caseDir = New-CaseDir 'profile-syntax-error'
    $modules = Join-Path $caseDir 'Modules'
    $profile = Join-Path $caseDir 'bad.ps1'
    $bad = "function {`n"
    [IO.File]::WriteAllText($profile, $bad, [Text.UTF8Encoding]::new($false))
    $before = Read-Utf8Text $profile
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Failure $res 'profile with syntax error rejected'
    Assert-Equal (Read-Utf8Text $profile) $before 'bad profile unchanged'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $modules 'Omm'))
    ) 'no module written for syntax error'
  }

  Invoke-TestCase 'profile: old Import-Module Omm line warns' {
    $installed = New-InstalledCase 'profile-old-import'
    $caseDir = $installed.Dir
    $modules = $installed.Modules
    $profile = Join-Path $caseDir 'profile.ps1'
    $original = "Import-Module Omm`nWrite-Output 'hi'`n"
    [IO.File]::WriteAllText(
      $profile,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $res = Invoke-Install -Arguments @(
      '-ModulesPath', $modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $res 'install with old import line succeeds'
    Assert-Contains $res.Output 'Import-Module Omm' 'warning mentions old line'
    Assert-Contains $res.Output $profile 'warning mentions profile path'
    $warnings = [regex]::Matches(
      $res.Output,
      [regex]::Escape('Old Import-Module Omm line')
    ).Count
    Assert-Equal $warnings 1 'old import warning printed once'
    $text = Read-Utf8Text $profile
    Assert-True ($text.StartsWith($original)) 'old line kept in profile'
    Assert-Contains $text '# >>> omm module >>>' 'new block appended'
  }

  Invoke-TestCase 'parameters: conflicting switches are rejected' {
    $caseDir = New-CaseDir 'params'
    $modules = Join-Path $caseDir 'Modules'
    $profile = Join-Path $caseDir 'profile.ps1'
    $conflicts = @(
      @{
        Name = 'SkipBuild without DllPath'
        Arguments = @(
          '-SkipBuild',
          '-ModulesPath', $modules,
          '-ProfilePath', $profile
        )
      }
      @{
        Name = 'DllPath with explicit Configuration'
        Arguments = @(
          '-DllPath', $script:BaseDll, '-Configuration', 'Release',
          '-ModulesPath', $modules, '-ProfilePath', $profile
        )
      }
      @{
        Name = 'Uninstall with Force'
        Arguments = @('-Uninstall', '-Force', '-ModulesPath', $modules)
      }
      @{
        Name = 'Uninstall with SkipProfile'
        Arguments = @('-Uninstall', '-SkipProfile', '-ModulesPath', $modules)
      }
      @{
        Name = 'Uninstall with DllPath'
        Arguments = @(
          '-Uninstall',
          '-DllPath', $script:BaseDll,
          '-ModulesPath', $modules
        )
      }
      @{
        Name = 'ProfilePath with ProfileScope'
        Arguments = @(
          '-ProfilePath', $profile, '-ProfileScope', 'CurrentUserAllHosts',
          '-ModulesPath', $modules, '-DllPath', $script:BaseDll
        )
      }
      @{
        Name = 'SkipProfile with ProfilePath'
        Arguments = @(
          '-SkipProfile', '-ProfilePath', $profile,
          '-ModulesPath', $modules, '-DllPath', $script:BaseDll
        )
      }
      @{
        Name = 'SkipProfile with ProfileScope'
        Arguments = @(
          '-SkipProfile', '-ProfileScope', 'CurrentUserAllHosts',
          '-ModulesPath', $modules, '-DllPath', $script:BaseDll
        )
      }
    )
    foreach ($conflict in $conflicts) {
      $res = Invoke-Install -Arguments $conflict.Arguments
      Assert-Failure $res "conflict rejected: $($conflict.Name)"
      Assert-True (
        -not (Test-Path -LiteralPath (Join-Path $modules 'Omm'))
      ) "no module written: $($conflict.Name)"
      Assert-True (
        -not (Test-Path -LiteralPath $profile)
      ) "no profile written: $($conflict.Name)"
    }
    $null = Copy-BaseInstalled -ModulesPath $modules
    $ok = Invoke-Install -Arguments @(
      '-SkipBuild', '-DllPath', $script:BaseDll,
      '-ModulesPath', $modules, '-ProfilePath', $profile
    )
    Assert-Success $ok 'SkipBuild with DllPath is accepted'
  }

  Invoke-TestCase 'version: manifest and DLL mismatches are rejected' {
    $copyA = New-RepoCopy `
      -Name 'version-psd1-mismatch' `
      -VersionText $script:NextVersion
    $modsA = Join-Path $copyA.Root 'Modules'
    $resA = Invoke-Install -ScriptPath $copyA.Script -Arguments @(
      '-ModulesPath', $modsA,
      '-ProfilePath', (Join-Path $copyA.Root 'profile.ps1'),
      '-DllPath', $script:BaseDll
    )
    Assert-Failure $resA 'csproj and psd1 version mismatch rejected'
    Assert-Contains $resA.StdErr 'ModuleVersion' 'mismatch names ModuleVersion'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $modsA 'Omm'))
    ) 'nothing written on manifest mismatch'

    $copyB = New-RepoCopy `
      -Name 'version-dll-mismatch' `
      -VersionText $script:NextVersion `
      -Psd1Version $script:NextVersion
    $modsB = Join-Path $copyB.Root 'Modules'
    $resB = Invoke-Install -ScriptPath $copyB.Script -Arguments @(
      '-ModulesPath', $modsB,
      '-ProfilePath', (Join-Path $copyB.Root 'profile.ps1'),
      '-DllPath', $script:BaseDll
    )
    Assert-Failure $resB 'DLL version mismatch rejected'
    Assert-Contains $resB.StdErr (
      $script:NextVersion
    ) 'DLL mismatch names expected version'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $modsB 'Omm'))
    ) 'nothing written on DLL mismatch'

    $originalCsproj = [IO.File]::ReadAllText($script:Csproj)
    $versionTag = "<Version>$($script:ModuleVersion)</Version>"
    Assert-Contains $originalCsproj $versionTag 'original csproj untouched'
    $originalData = Import-PowerShellDataFile -LiteralPath $script:RepoPsd1
    Assert-Equal $originalData.ModuleVersion (
      $script:ModuleVersion
    ) 'original psd1 untouched'
  }

  Invoke-TestCase 'version: prerelease and build metadata are rejected' {
    $badVersions = @(
      ($script:NextVersion + '-rc.1')
      ($script:NextVersion + '+build.5')
    )
    foreach ($bad in $badVersions) {
      $name = 'version-bad-' + ($bad -replace '[^0-9a-zA-Z]', '-')
      $copy = New-RepoCopy -Name $name -VersionText $bad
      $mods = Join-Path $copy.Root 'Modules'
      $res = Invoke-Install -ScriptPath $copy.Script -Arguments @(
        '-ModulesPath', $mods, '-SkipProfile', '-DllPath', $script:BaseDll
      )
      Assert-Failure $res "prerelease version rejected: $bad"
      Assert-Contains $res.StdErr $bad "prerelease error names version: $bad"
      Assert-True (
        -not (Test-Path -LiteralPath (Join-Path $mods 'Omm'))
      ) "nothing written for prerelease: $bad"
    }
  }

  Invoke-TestCase 'version: out-of-range version segment is rejected' {
    $baseParts = @($script:ModuleVersion.Split('.'))
    $overflowVersion = (@($baseParts[0..2]) -join '.') + '.99999999999'
    $copy = New-RepoCopy `
      -Name 'version-overflow' `
      -VersionText $overflowVersion `
      -Psd1Version $overflowVersion
    $mods = Join-Path $copy.Root 'Modules'
    $res = Invoke-Install -ScriptPath $copy.Script -Arguments @(
      '-ModulesPath', $mods, '-SkipProfile', '-DllPath', $script:BaseDll
    )
    Assert-Failure $res 'version segment overflow rejected'
    Assert-Contains $res.StdErr 'out of range' 'overflow error names range'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $mods 'Omm'))
    ) 'nothing written for overflow version'
  }

  Invoke-TestCase 'version: repo manifest rejects bad fields' {
    $mutators = @(
      @{
        Name = 'version-export'
        Mutate = {
          param($text)
          $text.Replace(
            'FunctionsToExport = @()',
            "FunctionsToExport = @('Get-Omm')"
          )
        }
        Token = 'FunctionsToExport'
      }
      @{
        Name = 'version-assembly'
        Mutate = {
          param($text)
          $text.Replace(
            "RequiredAssemblies = @('Omm.dll')",
            "RequiredAssemblies = @('Other.dll')"
          )
        }
        Token = 'RequiredAssemblies'
      }
      @{
        Name = 'version-psver'
        Mutate = {
          param($text)
          $text.Replace(
            "PowerShellVersion = '7.6'",
            "PowerShellVersion = '7.4'"
          )
        }
        Token = 'PowerShellVersion'
      }
    )
    foreach ($mutator in $mutators) {
      $copy = New-RepoCopy -Name $mutator.Name -MutatePsd1 $mutator.Mutate
      $mods = Join-Path $copy.Root 'Modules'
      $res = Invoke-Install -ScriptPath $copy.Script -Arguments @(
        '-ModulesPath', $mods, '-SkipProfile', '-DllPath', $script:BaseDll
      )
      Assert-Failure $res "repo psd1 rejected: $($mutator.Name)"
      $token = $mutator.Token
      Assert-Contains $res.StdErr $token "error names $token"
      Assert-True (
        -not (Test-Path -LiteralPath (Join-Path $mods 'Omm'))
      ) "nothing written: $($mutator.Name)"
    }
  }

  Invoke-TestCase 'version: four-part numeric version is accepted' {
    $fourPart = $script:ModuleVersion
    if (@($fourPart.Split('.')).Count -eq 3) {
      $fourPart = $fourPart + '.0'
    }
    $copy = New-RepoCopy `
      -Name 'version-four-part' `
      -VersionText $fourPart `
      -Psd1Version $fourPart
    $mods = Join-Path $copy.Root 'Modules'
    $res = Invoke-Install -ScriptPath $copy.Script -Arguments @(
      '-ModulesPath', $mods, '-SkipProfile', '-DllPath', $script:BaseDll
    )
    Assert-Success $res 'four-part version install succeeds'
    $target = Join-Path (Join-Path $mods 'Omm') $fourPart
    Assert-True (
      Test-Path -LiteralPath (Join-Path $target 'Omm.dll')
    ) "installed under $fourPart"
    $installedPsd1 = Join-Path $target 'Omm.psd1'
    $data = Import-PowerShellDataFile -LiteralPath $installedPsd1
    Assert-Equal $data.ModuleVersion $fourPart 'four-part ModuleVersion'
  }

  Invoke-TestCase 'readme: runnable examples match expected output' {
    $installed = New-InstalledCase 'readme'
    $readmeText = [IO.File]::ReadAllText($script:Readme)
    $pattern = '(?ms)<!-- runnable -->\r?\n```powershell\r?\n(.*?)\r?\n```'
    $blocks = [regex]::Matches($readmeText, $pattern)
    Assert-Equal $blocks.Count 2 'README has two runnable blocks'

    $expectedOutputs = @(
      (
        'path is null: True|create: None|append: None|' +
        'identity mismatch: IdentityMismatch|' +
        'plain append: NotAppendMode|read identity: alice|' +
        'append style: Divider|archived: False'
      )
      'new id valid: True|parsed matches: True'
    )
    $escapedPsd1 = $installed.Psd1.Replace("'", "''")
    for ($index = 0; $index -lt $blocks.Count; $index += 1) {
      $scriptPath = Join-Path $installed.Dir ("readme-block-$index.ps1")
      $scriptText = "Import-Module '$escapedPsd1' -Force`n" +
        $blocks[$index].Groups[1].Value + "`n"
      [IO.File]::WriteAllText(
        $scriptPath,
        $scriptText,
        [Text.UTF8Encoding]::new($false)
      )
      $escapedScript = $scriptPath.Replace("'", "''")
      $child = Invoke-IsolatedRunspace -CommandText "& '$escapedScript'"
      Assert-Success $child "README block $index runs"
      $actualText = $child.StdOut.Replace("`r`n", "`n").TrimEnd("`n")
      $actualLines = @($actualText -split "`n")
      Assert-Equal (
        ($actualLines -join '|')
      ) $expectedOutputs[$index] "README block $index output"
    }
  }

  Invoke-TestCase 'whatif: prechecks only and changes no files' {
    $caseDir = New-CaseDir 'whatif'
    $modules = Join-Path $caseDir 'Modules'
    $profile = Join-Path $caseDir 'profile.ps1'
    $res = Invoke-Install -Arguments @(
      '-WhatIf', '-ModulesPath', $modules, '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $res 'WhatIf install with DllPath exits 0'
    Assert-Contains $res.StdOut (
      "What if: Would add or update profile block: $profile"
    ) 'WhatIf prints profile plan'
    $modulesExist = Test-Path -LiteralPath $modules
    Assert-True (-not $modulesExist) 'WhatIf writes no modules'
    $profileExists = Test-Path -LiteralPath $profile
    Assert-True (-not $profileExists) 'WhatIf writes no profile'

    $modules2 = Join-Path $caseDir 'Modules2'
    $profile2 = Join-Path $caseDir 'profile2.ps1'
    $res2 = Invoke-Install -Arguments @(
      '-WhatIf', '-ModulesPath', $modules2, '-ProfilePath', $profile2
    )
    Assert-Success $res2 'WhatIf install without DllPath exits 0'
    $modules2Exist = Test-Path -LiteralPath $modules2
    Assert-True (-not $modules2Exist) 'WhatIf does not build'
    $profile2Exists = Test-Path -LiteralPath $profile2
    Assert-True (-not $profile2Exists) 'WhatIf leaves profile absent'

    $installed = New-InstalledCase 'whatif-installed'
    $profile3 = Join-Path $installed.Dir 'profile.ps1'
    $install = Invoke-Install -Arguments @(
      '-ModulesPath', $installed.Modules,
      '-ProfilePath', $profile3,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $install 'install before WhatIf uninstall'
    $markerBefore = [IO.File]::ReadAllText($installed.Marker)
    $profileBefore = Read-Utf8Text $profile3
    $res3 = Invoke-Install -Arguments @(
      '-Uninstall', '-WhatIf', '-ModulesPath', $installed.Modules
    )
    Assert-Success $res3 'WhatIf uninstall exits 0'
    $markerExists = Test-Path -LiteralPath $installed.Marker
    Assert-True $markerExists 'WhatIf uninstall keeps marker'
    $dllExists = Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
    Assert-True $dllExists 'WhatIf uninstall keeps dll'
    $profile3Text = Read-Utf8Text $profile3
    Assert-Equal $profile3Text $profileBefore 'WhatIf uninstall keeps profile'
    Assert-Equal (
      [IO.File]::ReadAllText($installed.Marker)
    ) $markerBefore 'WhatIf uninstall keeps marker content'
  }

  Invoke-TestCase 'whatif: locked uninstall preview is safe' {
    $installed = New-InstalledCase 'whatif-locked'
    $lock = Start-LockProcess -Psd1Path $installed.Psd1
    try {
      $res = Invoke-Install -Arguments @(
        '-Uninstall', '-WhatIf', '-ModulesPath', $installed.Modules
      )
      Assert-Success $res 'WhatIf uninstall with locked DLL succeeds'
    }
    finally {
      Stop-LockProcess $lock
    }
    Assert-True (Test-Path -LiteralPath $installed.Marker) 'marker kept'
    Assert-True (Test-Path -LiteralPath $installed.Psd1) 'psd1 kept'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $installed.Target 'Omm.dll')
    ) 'dll kept'
  }

  Invoke-TestCase 'defaults: derived paths use isolated environment' {
    $fakeHome = New-CaseDir 'defaults-home'
    $savedEnv = @{
      HOME = $env:HOME
      USERPROFILE = $env:USERPROFILE
      PSModulePath = $env:PSModulePath
    }
    try {
      $env:HOME = $fakeHome
      $env:USERPROFILE = $fakeHome
      $env:PSModulePath = (Join-Path $fakeHome 'IsolatedModules')
      $escapedHome = $fakeHome.Replace("'", "''")
      $homePrelude = "`$HOME = '$escapedHome'"
      $defaultModules = Join-Path $fakeHome 'IsolatedModules'
      $defaultTarget = Copy-BaseInstalled -ModulesPath $defaultModules
      $modulesRes = Invoke-Install -Prelude $homePrelude -Arguments @(
        '-DllPath', $script:BaseDll, '-SkipProfile'
      )
      Assert-Success $modulesRes 'install with default ModulesPath'
      Assert-Contains $modulesRes.StdOut (
        'Omm module reused:'
      ) 'default ModulesPath selects existing module'
      Assert-Contains $modulesRes.StdOut (
        $defaultTarget
      ) 'default ModulesPath target is inside isolated home'
      Assert-Contains $modulesRes.StdOut (
        'Profile not modified'
      ) 'SkipProfile output says profile unchanged'
      Assert-Contains $modulesRes.StdOut (
        "Import-Module '"
      ) 'SkipProfile output shows manual import'
      $markers = @(
        Get-ChildItem -LiteralPath $fakeHome -Recurse -File `
          -Filter 'omm-module.json'
      )
      Assert-Equal $markers.Count 1 'default ModulesPath installs under home'
      Assert-True (
        $markers[0].FullName.StartsWith($fakeHome)
      ) 'default ModulesPath is inside isolated home'

      $fakeProfile = Join-Path $fakeHome 'default-profile.ps1'
      $fakeMods = Join-Path $fakeHome 'ExplicitModules'
      $null = Copy-BaseInstalled -ModulesPath $fakeMods
      $escapedProfile = $fakeProfile.Replace("'", "''")
      $profilePrelude = "`$HOME = '$escapedHome'; " +
        "`$PROFILE = '$escapedProfile'"
      $profileRes = Invoke-Install -Prelude $profilePrelude -Arguments @(
        '-ModulesPath', $fakeMods, '-DllPath', $script:BaseDll
      )
      Assert-Success $profileRes 'install with default profile path'
      Assert-Contains $profileRes.StdOut (
        "Profile configured: $fakeProfile"
      ) 'default profile path target'
      Assert-True (
        Test-Path -LiteralPath $fakeProfile
      ) 'default profile path comes from $PROFILE'
      Assert-Contains (
        Read-Utf8Text $fakeProfile
      ) '# >>> omm module >>>' 'default profile got omm block'
    }
    finally {
      foreach ($key in @($savedEnv.Keys)) {
        $value = $savedEnv[$key]
        if ($null -eq $value) {
          Remove-Item -LiteralPath "Env:$key" -ErrorAction SilentlyContinue
        }
        else {
          Set-Item -LiteralPath "Env:$key" -Value $value
        }
      }
    }
  }

  Invoke-TestCase 'help: install.ps1 exposes parameter help' {
    $help = Get-Help $script:InstallScript -Parameter Uninstall
    Assert-True ($null -ne $help) 'Get-Help -Parameter Uninstall succeeds'
    $helpText = [string]::Join(' ', @($help.Description.Text))
    Assert-Contains $helpText (
      'Removes every installed version'
    ) 'parameter help returns description'
  }

  Invoke-TestCase 'process: timeout kills hung child and reads large output' {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $threw = $false
    try {
      $null = Invoke-Process -FilePath (Get-PwshExe) -Arguments @(
        '-NoProfile', '-NonInteractive', '-Command', 'Start-Sleep -Seconds 30'
      ) -TimeoutMilliseconds 500
    }
    catch {
      $threw = $true
    }
    $watch.Stop()
    Assert-True $threw 'hung child raises timeout'
    Assert-True ($watch.ElapsedMilliseconds -lt 10000) 'timeout is prompt'

    $bigCommand = "[Console]::Out.WriteLine('x' * 200000); " +
      "[Console]::Error.WriteLine('y' * 200000)"
    $big = Invoke-Process -FilePath (Get-PwshExe) -Arguments @(
      '-NoProfile', '-NonInteractive', '-Command', $bigCommand
    ) -TimeoutMilliseconds 30000
    Assert-Success $big 'large stdout and stderr complete'
    Assert-True ($big.StdOut.Length -ge 200000) 'large stdout captured'
    Assert-True ($big.StdErr.Length -ge 200000) 'large stderr captured'
  }

  Invoke-TestCase 'profile: reinstall with another profile moves the block' {
    $installed = New-InstalledCase 'profile-switch'
    $profileA = Join-Path $installed.Dir 'profile-a.ps1'
    $profileB = Join-Path $installed.Dir 'profile-b.ps1'
    $originalA = "# profile A`nSet-Alias a Get-ChildItem`n"
    $originalB = "# profile B`nWrite-Output 'b'`n"
    [IO.File]::WriteAllText(
      $profileA,
      $originalA,
      [Text.UTF8Encoding]::new($false)
    )
    [IO.File]::WriteAllText(
      $profileB,
      $originalB,
      [Text.UTF8Encoding]::new($false)
    )
    $block = Get-ExpectedBlock -Psd1Path $installed.Psd1

    $first = Invoke-ProfileInstall $installed $profileA
    Assert-Success $first 'install with profile A'
    Assert-Equal (
      Read-Utf8Text $profileA
    ) ($originalA + "`n" + $block + "`n") 'profile A got the block'
    $markerBefore = Read-MarkerData $installed.Marker
    Assert-Equal $markerBefore['profilePath'] $profileA 'marker records A'

    $second = Invoke-ProfileInstall $installed $profileB
    Assert-Success $second 'reinstall with profile B'
    Assert-Contains $second.StdOut (
      "Removed Omm block from previous profile: $profileA"
    ) 'reinstall output reports A cleanup'
    Assert-Contains $second.StdOut (
      "Profile configured: $profileB"
    ) 'reinstall output names B'
    Assert-Equal (
      Read-Utf8Text $profileA
    ) $originalA 'profile A restored exactly'
    Assert-Equal (
      Read-Utf8Text $profileB
    ) ($originalB + "`n" + $block + "`n") 'profile B got the block'
    $profileAText = Read-Utf8Text $profileA
    Assert-True (
      -not $profileAText.Contains('# >>> omm module >>>')
    ) 'profile A has no Omm marker left'
    $markerAfter = Read-MarkerData $installed.Marker
    Assert-Equal $markerAfter['profilePath'] $profileB 'marker records B'
    Assert-Equal $markerAfter['installId'] (
      $markerBefore['installId']
    ) 'installId kept on profile switch'

    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Success $uninstall 'uninstall after profile switch'
    Assert-Contains $uninstall.StdOut (
      "Removed Omm block from profile: $profileB"
    ) 'uninstall removes B block'
    Assert-Equal (
      Read-Utf8Text $profileB
    ) $originalB 'profile B restored exactly'
    Assert-Equal (
      Read-Utf8Text $profileA
    ) $originalA 'profile A still original'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $installed.Modules 'Omm'))
    ) 'module directory removed after switch uninstall'
  }

  Invoke-TestCase 'profile: SkipProfile reinstall removes the recorded block' {
    $installed = New-InstalledCase 'skip-profile-remove'
    $profile = Join-Path $installed.Dir 'profile.ps1'
    $original = "# skip profile`nSet-Alias ll Get-ChildItem`n"
    [IO.File]::WriteAllText(
      $profile,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $first = Invoke-ProfileInstall $installed $profile
    Assert-Success $first 'install with profile'
    $block = Get-ExpectedBlock -Psd1Path $installed.Psd1
    Assert-Equal (
      Read-Utf8Text $profile
    ) ($original + "`n" + $block + "`n") 'profile got the block'
    $markerBefore = [IO.File]::ReadAllText($installed.Marker)
    $markerDataBefore = Read-MarkerData $installed.Marker
    Assert-Equal (
      $markerDataBefore['profilePath']
    ) $profile 'marker records profile'

    $skipArgs = @(
      '-ModulesPath', $installed.Modules,
      '-DllPath', $script:BaseDll,
      '-SkipProfile'
    )
    $second = Invoke-Install -Arguments $skipArgs
    Assert-Success $second 'reinstall with SkipProfile'
    Assert-Contains $second.StdOut (
      "Removed Omm block from previous profile: $profile"
    ) 'SkipProfile output reports old block removal'
    Assert-Contains $second.StdOut (
      'Profile not modified (-SkipProfile).'
    ) 'SkipProfile output says profile unchanged'
    Assert-Equal (
      Read-Utf8Text $profile
    ) $original 'profile restored to original'
    $markerAfter = Read-MarkerData $installed.Marker
    Assert-True (
      $null -eq $markerAfter['profilePath']
    ) 'marker profilePath cleared'
    Assert-Equal $markerAfter['installId'] (
      $markerDataBefore['installId']
    ) 'installId kept on SkipProfile'
    $markerCleared = [IO.File]::ReadAllText($installed.Marker)
    Assert-True (
      $markerCleared -ne $markerBefore
    ) 'marker rewritten without profile'

    $third = Invoke-Install -Arguments $skipArgs
    Assert-Success $third 'repeat SkipProfile reinstall'
    Assert-True (
      -not $third.StdOut.Contains('Removed Omm block')
    ) 'repeat SkipProfile removes no block'
    Assert-Equal (
      [IO.File]::ReadAllText($installed.Marker)
    ) $markerCleared 'cleared marker unchanged on repeat'
    Assert-Equal (
      Read-Utf8Text $profile
    ) $original 'profile still original on repeat'

    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $installed.Modules
    )
    Assert-Success $uninstall 'uninstall after SkipProfile'
    Assert-True (
      -not $uninstall.StdOut.Contains('Removed Omm block from profile')
    ) 'uninstall has no profile block to remove'
    Assert-Equal (
      Read-Utf8Text $profile
    ) $original 'profile untouched by uninstall'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $installed.Modules 'Omm'))
    ) 'module removed after SkipProfile uninstall'
  }

  Invoke-TestCase 'profile: aliased profile path keeps block on reinstall' {
    $installed = New-InstalledCase 'profile-alias'
    $realDir = Join-Path $installed.Dir 'real-profile'
    $null = [IO.Directory]::CreateDirectory($realDir)
    $target = Join-Path $realDir 'profile.ps1'
    $original = "# alias target`nSet-Alias ll Get-ChildItem`n"
    [IO.File]::WriteAllText(
      $target,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $aliasDir = Join-Path $installed.Dir 'alias-profile'
    $created = $false
    foreach ($kind in @('Junction', 'SymbolicLink')) {
      try {
        $null = New-Item -ItemType $kind -Path $aliasDir `
          -Target $realDir -ErrorAction Stop
        $created = $true
        break
      }
      catch {
        $created = $false
      }
    }
    if (-not $created) {
      $script:CaseNote = 'skipped: symbolic links unavailable'
      return
    }
    try {
      $alias = Join-Path $aliasDir 'profile.ps1'
      $block = Get-ExpectedBlock -Psd1Path $installed.Psd1
      $expected = $original + "`n" + $block + "`n"
      $first = Invoke-ProfileInstall $installed $alias
      Assert-Success $first 'install through alias'
      Assert-Equal (
        Read-Utf8Text $target
      ) $expected 'alias install writes target block'
      $markerFirst = Read-MarkerData $installed.Marker
      Assert-Equal (
        $markerFirst['profilePath']
      ) $alias 'marker records alias path'

      $second = Invoke-ProfileInstall $installed $target
      Assert-Success $second 'reuse install with real profile path'
      Assert-True (
        -not $second.StdOut.Contains('Removed Omm block')
      ) 'alias reinstall reports no block removal'
      Assert-Contains $second.StdOut (
        "Profile configured: $target"
      ) 'real path reinstall names profile'
      Assert-Equal (
        Read-Utf8Text $target
      ) $expected 'reuse reinstall keeps block'
      $markerSecond = Read-MarkerData $installed.Marker
      Assert-Equal (
        $markerSecond['profilePath']
      ) $target 'marker records real path'

      $bytesBefore = [Convert]::ToHexString(
        [IO.File]::ReadAllBytes($target)
      )
      $third = Invoke-ProfileInstall $installed $target
      Assert-Success $third 'repeat real path install'
      Assert-Equal (
        [Convert]::ToHexString([IO.File]::ReadAllBytes($target))
      ) $bytesBefore 'repeat real path install is idempotent'

      $aliasMarker = Read-MarkerData $installed.Marker
      $aliasMarker['profilePath'] = $alias
      $aliasMarkerText = ($aliasMarker | ConvertTo-Json -Depth 4).Replace(
        "`r`n", "`n"
      ) + "`n"
      [IO.File]::WriteAllText(
        $installed.Marker,
        $aliasMarkerText,
        [Text.UTF8Encoding]::new($false)
      )
      $forced = Invoke-Install -Arguments @(
        '-ModulesPath', $installed.Modules,
        '-ProfilePath', $target,
        '-DllPath', $script:BaseDll,
        '-Force'
      )
      Assert-Success $forced 'force install with real profile path'
      Assert-True (
        -not $forced.StdOut.Contains('Removed Omm block')
      ) 'force reinstall reports no block removal'
      Assert-Equal (
        Read-Utf8Text $target
      ) $expected 'force reinstall keeps block'
      $beginCount = [regex]::Matches(
        (Read-Utf8Text $target),
        [regex]::Escape('# >>> omm module >>>')
      ).Count
      Assert-Equal $beginCount 1 'one block after force reinstall'
      $markerForced = Read-MarkerData $installed.Marker
      Assert-Equal (
        $markerForced['profilePath']
      ) $target 'force marker records real path'
    }
    finally {
      if ([IO.Directory]::Exists($aliasDir)) {
        try {
          [IO.Directory]::Delete($aliasDir, $false)
        }
        catch {
        }
      }
    }
  }

  Invoke-TestCase 'profile: invalid marker and recorded path skip cleanup' {
    $corrupt = New-InstalledCase 'profile-corrupt-marker'
    $corruptProfile = Join-Path $corrupt.Dir 'profile.ps1'
    $corruptOriginal = "# corrupt marker`nSet-Alias ll Get-ChildItem`n"
    $block = Get-ExpectedBlock -Psd1Path $corrupt.Psd1
    [IO.File]::WriteAllText(
      $corruptProfile,
      $corruptOriginal + "`n" + $block + "`n",
      [Text.UTF8Encoding]::new($false)
    )
    $profileBefore = [Convert]::ToHexString(
      [IO.File]::ReadAllBytes($corruptProfile)
    )
    [IO.File]::WriteAllText(
      $corrupt.Marker,
      'not a valid marker',
      [Text.UTF8Encoding]::new($false)
    )
    $corruptSecond = Invoke-Install -Arguments @(
      '-ModulesPath', $corrupt.Modules,
      '-ProfilePath', $corruptProfile,
      '-DllPath', $script:BaseDll,
      '-Force'
    )
    Assert-Success $corruptSecond 'force install with corrupt marker'
    Assert-Contains $corruptSecond.Output (
      'Existing module marker is invalid'
    ) 'corrupt marker warning names marker'
    Assert-Equal (
      [Convert]::ToHexString([IO.File]::ReadAllBytes($corruptProfile))
    ) $profileBefore 'corrupt marker leaves profile untouched'
    $repaired = Read-MarkerData $corrupt.Marker
    Assert-Equal (
      $repaired['profilePath']
    ) $corruptProfile 'force install rewrites valid marker'

    $badInstalled = New-InstalledCase 'profile-bad-path'
    $sentinel = Join-Path $badInstalled.Dir 'keep.txt'
    [IO.File]::WriteAllText(
      $sentinel,
      'keep',
      [Text.UTF8Encoding]::new($false)
    )
    $badPaths = @(
      @{ Name = 'dir'; Path = $badInstalled.Dir }
      @{ Name = 'root'; Path = [IO.Path]::GetPathRoot($badInstalled.Dir) }
    )
    foreach ($case in $badPaths) {
      $marker = Read-MarkerData $badInstalled.Marker
      $marker['profilePath'] = $case.Path
      $markerText = ($marker | ConvertTo-Json -Depth 4).Replace(
        "`r`n", "`n"
      ) + "`n"
      [IO.File]::WriteAllText(
        $badInstalled.Marker,
        $markerText,
        [Text.UTF8Encoding]::new($false)
      )
      $second = Invoke-Install -Arguments @(
        '-ModulesPath', $badInstalled.Modules,
        '-SkipProfile',
        '-DllPath', $script:BaseDll
      )
      Assert-Success $second (
        "skip profile with bad recorded path ($($case.Name))"
      )
      Assert-Contains $second.Output (
        'Recorded profile path is not a valid profile file'
      ) "bad recorded path warns ($($case.Name))"
      Assert-Equal (
        Read-Utf8Text $sentinel
      ) 'keep' "bad recorded path touches no content ($($case.Name))"
      $cleared = Read-MarkerData $badInstalled.Marker
      Assert-True (
        $null -eq $cleared['profilePath']
      ) "bad recorded path cleared in marker ($($case.Name))"
    }
  }

  Invoke-TestCase 'install: versions coexist across an upgrade' {
    $caseDir = New-CaseDir 'upgrade-coexist'
    $modules = Join-Path $caseDir 'Modules'
    $profile = Join-Path $caseDir 'profile.ps1'
    $original = "# upgrade profile`nSet-Alias ll Get-ChildItem`n"
    [IO.File]::WriteAllText(
      $profile,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $oldInstall = Invoke-Install -Arguments @(
      '-ModulesPath', $modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $oldInstall 'install current version'
    $ommDir = Join-Path $modules 'Omm'
    $oldTarget = Join-Path $ommDir $script:ModuleVersion
    $oldPsd1 = Join-Path $oldTarget 'Omm.psd1'
    $oldMarker = Join-Path $oldTarget 'omm-module.json'
    $oldMarkerText = [IO.File]::ReadAllText($oldMarker)
    Assert-Equal (
      Read-Utf8Text $profile
    ) ($original + "`n" + (Get-ExpectedBlock -Psd1Path $oldPsd1) + "`n") (
      'current version block in profile'
    )

    $copy = New-RepoCopy `
      -Name 'upgrade-next' `
      -VersionText $script:NextVersion `
      -Psd1Version $script:NextVersion
    $upgrade = Invoke-Install -ScriptPath $copy.Script -Arguments @(
      '-ModulesPath', $modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:NextDll
    )
    Assert-Success $upgrade 'install next version over current'
    $newTarget = Join-Path $ommDir $script:NextVersion
    $newPsd1 = Join-Path $newTarget 'Omm.psd1'
    Assert-Contains $upgrade.StdOut (
      "Omm module installed: $newTarget"
    ) 'upgrade output names new target'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $oldTarget 'Omm.dll')
    ) 'old version DLL kept'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $newTarget 'Omm.dll')
    ) 'new version DLL installed'
    Assert-Equal (
      [IO.File]::ReadAllText($oldMarker)
    ) $oldMarkerText 'old marker untouched by upgrade'
    $newMarker = Read-MarkerData (Join-Path $newTarget 'omm-module.json')
    Assert-Equal $newMarker['version'] $script:NextVersion 'new marker version'
    Assert-Equal $newMarker['profilePath'] $profile 'new marker profile'
    $upgradedText = Read-Utf8Text $profile
    Assert-Equal $upgradedText (
      $original + "`n" + (Get-ExpectedBlock -Psd1Path $newPsd1) + "`n"
    ) 'profile now points at new version'
    Assert-Equal (
      [regex]::Matches($upgradedText, [regex]::Escape('# >>> omm module >>>')).Count
    ) 1 'single profile block after upgrade'

    $back = Invoke-Install -Arguments @(
      '-ModulesPath', $modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $back 'install current version after upgrade'
    Assert-Contains $back.StdOut 'Omm module reused:' 'current version reused'
    Assert-Equal (
      Read-Utf8Text $profile
    ) ($original + "`n" + (Get-ExpectedBlock -Psd1Path $oldPsd1) + "`n") (
      'profile points back at current version'
    )
    Assert-Equal (
      [IO.File]::ReadAllText($oldMarker)
    ) $oldMarkerText 'old marker still untouched after switch back'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $newTarget 'Omm.dll')
    ) 'new version directory kept after switch back'

    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $modules
    )
    Assert-Success $uninstall 'uninstall removes both versions'
    Assert-Contains $uninstall.StdOut (
      "Removed Omm block from profile: $profile"
    ) 'uninstall removes shared profile block once'
    Assert-Equal (
      Read-Utf8Text $profile
    ) $original 'profile restored after multi-version uninstall'
    Assert-True (
      -not (Test-Path -LiteralPath $ommDir)
    ) 'module directory removed with both versions'
  }

  Invoke-TestCase 'defaults: CurrentUserAllHosts scope uses isolated profile' {
    $caseDir = New-CaseDir 'allhosts-scope'
    $modules = Join-Path $caseDir 'Modules'
    $null = Copy-BaseInstalled -ModulesPath $modules
    $fakeDir = Join-Path $caseDir 'fake docs'
    $null = [IO.Directory]::CreateDirectory($fakeDir)
    $hostProfile = Join-Path $fakeDir 'Microsoft.PowerShell_profile.ps1'
    $allHostsProfile = Join-Path $fakeDir 'profile.ps1'
    $original = "# all hosts`n"
    [IO.File]::WriteAllText(
      $allHostsProfile,
      $original,
      [Text.UTF8Encoding]::new($false)
    )
    $escapedHost = $hostProfile.Replace("'", "''")
    $prelude = "`$PROFILE = '$escapedHost'"
    $install = Invoke-Install -Prelude $prelude -Arguments @(
      '-ProfileScope', 'CurrentUserAllHosts',
      '-ModulesPath', $modules,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $install 'install with CurrentUserAllHosts scope'
    Assert-Contains $install.StdOut (
      "Profile configured: $allHostsProfile"
    ) 'all hosts default path derived from profile directory'
    $target = Join-Path (Join-Path $modules 'Omm') $script:ModuleVersion
    $psd1 = Join-Path $target 'Omm.psd1'
    $block = Get-ExpectedBlock -Psd1Path $psd1
    Assert-Equal (
      Read-Utf8Text $allHostsProfile
    ) ($original + "`n" + $block + "`n") 'all hosts profile got the block'
    Assert-True (
      -not (Test-Path -LiteralPath $hostProfile)
    ) 'current host profile untouched'
    $marker = Read-MarkerData (Join-Path $target 'omm-module.json')
    Assert-Equal $marker['profilePath'] (
      $allHostsProfile
    ) 'marker records all hosts profile'

    $uninstall = Invoke-Install -Arguments @(
      '-Uninstall', '-ModulesPath', $modules
    )
    Assert-Success $uninstall 'uninstall with all hosts profile'
    Assert-Contains $uninstall.StdOut (
      "Removed Omm block from profile: $allHostsProfile"
    ) 'uninstall removes all hosts block'
    Assert-Equal (
      Read-Utf8Text $allHostsProfile
    ) $original 'all hosts profile restored exactly'
    Assert-True (
      -not (Test-Path -LiteralPath (Join-Path $modules 'Omm'))
    ) 'module removed after all hosts uninstall'
  }

  Invoke-TestCase 'install: symlinked Omm module directory is rejected' {
    $caseDir = New-CaseDir 'omm-dir-link'
    $modules = Join-Path $caseDir 'Modules'
    $null = [IO.Directory]::CreateDirectory($modules)
    $outside = Join-Path $caseDir 'outside'
    $null = [IO.Directory]::CreateDirectory($outside)
    $keepPath = Join-Path $outside 'keep.txt'
    [IO.File]::WriteAllText($keepPath, 'outside')
    $ommDir = Join-Path $modules 'Omm'
    $created = $false
    foreach ($kind in @('SymbolicLink', 'Junction')) {
      try {
        $null = New-Item -ItemType $kind -Path $ommDir -Target $outside `
          -ErrorAction Stop
        $created = $true
        break
      }
      catch {
        $created = $false
      }
    }
    if (-not $created) {
      $script:CaseNote = 'skipped: symbolic links unavailable'
      return
    }
    try {
      $linkAttributes = [IO.File]::GetAttributes($ommDir)
      Assert-True (
        ($linkAttributes -band [IO.FileAttributes]::ReparsePoint) -ne 0
      ) 'Omm entry is a reparse point'
      $res = Invoke-Install -Arguments @(
        '-ModulesPath', $modules,
        '-DllPath', $script:BaseDll,
        '-SkipProfile'
      )
      Assert-Failure $res 'install into linked Omm directory rejected'
      Assert-Contains $res.StdErr (
        'Refusing to install into a symbolic link or reparse point'
      ) 'install refusal names the link'
      Assert-Contains $res.StdErr $ommDir 'install refusal names link path'
      Assert-Equal (
        @([IO.Directory]::EnumerateFileSystemEntries($outside)).Count
      ) 1 'install writes nothing through the link'

      $uninstall = Invoke-Install -Arguments @(
        '-Uninstall', '-ModulesPath', $modules
      )
      Assert-Failure $uninstall 'uninstall of linked Omm directory rejected'
      Assert-Contains $uninstall.StdErr (
        'Refusing to uninstall symbolic link or reparse point'
      ) 'uninstall refusal matches install protection'
      Assert-Contains $uninstall.StdErr $ommDir 'uninstall refusal names path'
      Assert-Equal (
        @([IO.Directory]::EnumerateFileSystemEntries($outside)).Count
      ) 1 'uninstall deletes nothing through the link'
      Assert-Equal (
        [IO.File]::ReadAllText($keepPath)
      ) 'outside' 'link target content kept'
      $linkAfter = [IO.File]::GetAttributes($ommDir)
      Assert-True (
        ($linkAfter -band [IO.FileAttributes]::ReparsePoint) -ne 0
      ) 'link entry itself kept'
    }
    finally {
      if ([IO.Directory]::Exists($ommDir)) {
        [IO.Directory]::Delete($ommDir, $false)
      }
    }
  }

  Invoke-TestCase 'version: PowerShellVersion must be 7.6 or later' {
    foreach ($badVersion in @('7.5', '7.5.9', 'abc')) {
      $name = 'psver-bad-' + ($badVersion -replace '[^0-9a-zA-Z]', '-')
      $mutate = {
        param($text)
        $text.Replace(
          "PowerShellVersion = '7.6'",
          "PowerShellVersion = '$badVersion'"
        )
      }.GetNewClosure()
      $copy = New-RepoCopy -Name $name -MutatePsd1 $mutate
      $mods = Join-Path $copy.Root 'Modules'
      $res = Invoke-Install -ScriptPath $copy.Script -Arguments @(
        '-ModulesPath', $mods, '-SkipProfile', '-DllPath', $script:BaseDll
      )
      Assert-Failure $res "PowerShellVersion rejected: $badVersion"
      Assert-Contains $res.StdErr (
        "PowerShellVersion '$badVersion'"
      ) "error names PowerShellVersion: $badVersion"
      Assert-Contains $res.StdErr (
        'must be a valid version 7.6 or later'
      ) "error states minimum version: $badVersion"
      Assert-True (
        -not (Test-Path -LiteralPath (Join-Path $mods 'Omm'))
      ) "nothing written for bad PowerShellVersion: $badVersion"
    }

    $psVersion = $PSVersionTable.PSVersion
    $currentVersion = '{0}.{1}.{2}' -f (
      $psVersion.Major
    ), $psVersion.Minor, $psVersion.Patch
    $accepted = {
      param($text)
      $text.Replace(
        "PowerShellVersion = '7.6'",
        "PowerShellVersion = '$currentVersion'"
      )
    }.GetNewClosure()
    $copyOk = New-RepoCopy -Name 'psver-current' -MutatePsd1 $accepted
    $modsOk = Join-Path $copyOk.Root 'Modules'
    $okArgs = @(
      '-ModulesPath', $modsOk, '-SkipProfile', '-DllPath', $script:BaseDll
    )
    $resOk = Invoke-Install -ScriptPath $copyOk.Script -Arguments $okArgs
    Assert-Success $resOk "PowerShellVersion $currentVersion accepted"
    $targetOk = Join-Path (Join-Path $modsOk 'Omm') $script:ModuleVersion
    $installedPsd1 = Join-Path $targetOk 'Omm.psd1'
    $installedData = Import-PowerShellDataFile -LiteralPath $installedPsd1
    Assert-Equal (
      $installedData.PowerShellVersion
    ) $currentVersion "installed manifest keeps $currentVersion"
    $reused = Invoke-Install -ScriptPath $copyOk.Script -Arguments $okArgs
    Assert-Success $reused (
      "reuse accepts installed PowerShellVersion $currentVersion"
    )
    Assert-Contains $reused.StdOut (
      'Omm module reused:'
    ) "installed $currentVersion manifest is still valid"
  }

  Invoke-TestCase 'whatif: explicit false still performs the install' {
    $caseDir = New-CaseDir 'whatif-explicit'
    $modules = Join-Path $caseDir 'Modules'
    $profile = Join-Path $caseDir 'profile.ps1'
    $res = Invoke-Install -Arguments @(
      '-WhatIf:$false',
      '-ModulesPath', $modules,
      '-ProfilePath', $profile,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $res '-WhatIf:$false install succeeds'
    Assert-True (
      -not $res.Output.Contains('What if:')
    ) '-WhatIf:$false prints no plan'
    $target = Join-Path (Join-Path $modules 'Omm') $script:ModuleVersion
    Assert-True (
      Test-Path -LiteralPath (Join-Path $target 'Omm.dll')
    ) '-WhatIf:$false installs module'
    Assert-True (
      Test-Path -LiteralPath (Join-Path $target 'omm-module.json')
    ) '-WhatIf:$false writes marker'
    Assert-Contains (
      Read-Utf8Text $profile
    ) '# >>> omm module >>>' '-WhatIf:$false updates profile'

    $modules2 = Join-Path $caseDir 'Modules2'
    $profile2 = Join-Path $caseDir 'profile2.ps1'
    $preview = Invoke-Install -Arguments @(
      '-WhatIf:$true',
      '-ModulesPath', $modules2,
      '-ProfilePath', $profile2,
      '-DllPath', $script:BaseDll
    )
    Assert-Success $preview '-WhatIf:$true exits 0'
    Assert-Contains $preview.StdOut (
      "What if: Would add or update profile block: $profile2"
    ) '-WhatIf:$true prints profile plan'
    Assert-True (
      -not (Test-Path -LiteralPath $modules2)
    ) '-WhatIf:$true writes no modules'
    Assert-True (
      -not (Test-Path -LiteralPath $profile2)
    ) '-WhatIf:$true writes no profile'
  }
}
finally {
  foreach ($process in @($script:LockProcesses)) {
    Stop-LockProcess $process
  }
  Stop-LockLocker
}

if ($script:WorkerMode) {
  exit 0
}
