<#
.SYNOPSIS
Runs the Omm PowerShell module test suite.

.DESCRIPTION
Checks the module manifest, the isolated module layout produced by
dotnet publish, PowerShell autoloading from an isolated PSModulePath,
and the basic slice API called through the type accelerators.

The suite is self-contained, needs no Pester, creates every temporary
file under one unique directory in the system temp folder, and removes
that directory when it finishes. It never reads or writes the user's
profile or real module directories.
#>
#Requires -Version 7.6

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# Trim startup and build work in this process and its child processes.
$env:POWERSHELL_TELEMETRY_OPTOUT = '1'
$env:POWERSHELL_UPDATECHECK = 'Off'
$env:DOTNET_EnableDiagnostics = '0'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'

$script:RepoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$script:PsmoduleDir = Join-Path $script:RepoRoot 'src/psmodule'
$script:OmmProject = Join-Path $script:RepoRoot 'src/Omm/x.csproj'
$script:RepoPsd1 = Join-Path $script:PsmoduleDir 'Omm.psd1'
$script:RepoPsm1 = Join-Path $script:PsmoduleDir 'Omm.psm1'
$script:TestRoot = Join-Path ([IO.Path]::GetTempPath()) (
  'omm-psmodule-tests-' + [Guid]::NewGuid().ToString('N')
)
$script:ModulesDir = Join-Path $script:TestRoot 'Modules'
$script:ArtifactsDir = Join-Path $script:TestRoot 'artifacts'
$script:PwshName = if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' }
$script:PwshCandidate = Join-Path $PSHOME $script:PwshName
$script:PwshExe = if ([IO.File]::Exists($script:PwshCandidate)) {
  $script:PwshCandidate
}
else {
  $script:PwshName
}
$script:Manifest = $null
$script:ModuleVersion = ''
$script:ModuleDir = ''
$script:IsolatedModulePath = ''
$script:ChildJobs = [ordered]@{}
$script:Passed = 0
$script:Failed = 0

function Assert-True {
  param([bool]$Condition, [Parameter(Mandatory)][string]$Message)
  if (-not $Condition) {
    throw $Message
  }
}

function Assert-Equal {
  param($Expected, $Actual, [Parameter(Mandatory)][string]$Message)
  if ($Expected -cne $Actual) {
    throw ("{0}: expected [{1}], got [{2}]" -f $Message, $Expected, $Actual)
  }
}

function Invoke-Case {
  param(
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][scriptblock]$Body
  )
  $watch = [Diagnostics.Stopwatch]::StartNew()
  $failure = $null
  try {
    & $Body
  }
  catch {
    $failure = $_.Exception.Message
  }
  $watch.Stop()
  if ($null -eq $failure) {
    $script:Passed += 1
    Write-Host ("PASS  {0} ({1} ms)" -f $Name, $watch.ElapsedMilliseconds)
  }
  else {
    $script:Failed += 1
    Write-Host ("FAIL  {0} ({1} ms)" -f $Name, $watch.ElapsedMilliseconds)
    Write-Host ("      {0}" -f $failure)
  }
}

function New-ChildScript {
  param(
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][string]$Body
  )
  # The child resets PSModulePath inside the session: PowerShell prepends
  # user module directories before inherited environment entries, so the
  # inherited value alone could still discover a real user-installed Omm.
  $prelude = @'
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$env:PSModulePath = $env:OMM_TEST_MODULE_PATH
$script:PathComparison = if ($IsWindows) {
  [StringComparison]::OrdinalIgnoreCase
}
else {
  [StringComparison]::Ordinal
}

function Assert-Child {
  param([bool]$Condition, [string]$Message)
  if (-not $Condition) {
    throw "assertion failed: $Message"
  }
}

function Assert-SamePath {
  param([string]$Expected, [string]$Actual, [string]$Message)
  $left = [IO.Path]::GetFullPath($Expected)
  $right = [IO.Path]::GetFullPath($Actual)
  if (-not [string]::Equals($left, $right, $script:PathComparison)) {
    throw "assertion failed: $Message (expected [$left], got [$right])"
  }
}
'@
  $path = Join-Path $script:TestRoot ("child-{0}.ps1" -f $Name)
  [IO.File]::WriteAllText(
    $path,
    $prelude + "`n`n" + $Body + "`n",
    [Text.Encoding]::ASCII
  )
  return $path
}

function Start-PwshChild {
  param(
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][string]$ScriptPath,
    [hashtable]$ExtraEnvironment = @{}
  )
  $info = [Diagnostics.ProcessStartInfo]::new()
  $info.FileName = $script:PwshExe
  foreach ($argument in @(
    '-NoProfile', '-NonInteractive', '-File', $ScriptPath
  )) {
    $info.ArgumentList.Add($argument)
  }
  $info.UseShellExecute = $false
  $info.CreateNoWindow = $true
  $info.RedirectStandardInput = $true
  $info.RedirectStandardOutput = $true
  $info.RedirectStandardError = $true
  $info.WorkingDirectory = $script:TestRoot
  $info.Environment['PSModulePath'] = $script:IsolatedModulePath
  $info.Environment['POWERSHELL_TELEMETRY_OPTOUT'] = '1'
  $info.Environment['POWERSHELL_UPDATECHECK'] = 'Off'
  $info.Environment['DOTNET_EnableDiagnostics'] = '0'
  $info.Environment['OMM_TEST_MODULE_PATH'] = $script:IsolatedModulePath
  $info.Environment['OMM_TEST_MODULE_DIR'] = $script:ModuleDir
  $info.Environment['OMM_TEST_MODULE_VERSION'] = $script:ModuleVersion
  foreach ($key in $ExtraEnvironment.Keys) {
    $info.Environment[[string]$key] = [string]$ExtraEnvironment[$key]
  }
  $process = [Diagnostics.Process]::new()
  $process.StartInfo = $info
  try {
    $null = $process.Start()
    $process.StandardInput.Close()
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
  }
  catch {
    $process.Dispose()
    throw
  }
  return [pscustomobject]@{
    Name = $Name
    Process = $process
    StdOut = $stdoutTask
    StdErr = $stderrTask
    Completed = $false
  }
}

function Complete-PwshChild {
  param(
    [Parameter(Mandatory)][object]$Job,
    [int]$TimeoutMilliseconds = 60000
  )
  if ($Job.Completed) {
    throw "child '$($Job.Name)' was already completed"
  }
  $process = $Job.Process
  if (-not $process.WaitForExit($TimeoutMilliseconds)) {
    Stop-PwshChild -Job $Job
    throw "child '$($Job.Name)' timed out after $TimeoutMilliseconds ms"
  }
  $tasks = [Threading.Tasks.Task[]]@($Job.StdOut, $Job.StdErr)
  if (-not [Threading.Tasks.Task]::WaitAll($tasks, 10000)) {
    Stop-PwshChild -Job $Job
    throw "child '$($Job.Name)' output read timed out"
  }
  $stdout = $Job.StdOut.GetAwaiter().GetResult()
  $stderr = $Job.StdErr.GetAwaiter().GetResult()
  $exitCode = $process.ExitCode
  $Job.Completed = $true
  $process.Dispose()
  return [pscustomobject]@{
    Name = $Job.Name
    ExitCode = $exitCode
    StdOut = $stdout
    StdErr = $stderr
  }
}

function Stop-PwshChild {
  param([Parameter(Mandatory)][object]$Job)
  if ($Job.Completed) {
    return
  }
  $process = $Job.Process
  try {
    if (-not $process.HasExited) {
      $process.Kill($true)
      $null = $process.WaitForExit(5000)
    }
  }
  catch {
  }
  try {
    $process.Dispose()
  }
  catch {
  }
  $Job.Completed = $true
}

function Assert-ChildOk {
  param([Parameter(Mandatory)][object]$Result)
  $stdout = [string]$Result.StdOut
  $stderr = [string]$Result.StdErr
  if ($Result.ExitCode -ne 0) {
    $message = "child '{0}' exited with code {1}; stdout: {2}; stderr: {3}"
    $details = @($Result.Name, $Result.ExitCode, $stdout.Trim(), $stderr.Trim())
    throw ($message -f $details)
  }
  $lines = @($stdout -split "`r?`n" | ForEach-Object { $_.Trim() })
  if ($lines -notcontains 'CHILD-OK') {
    $message = "child '{0}' did not report CHILD-OK; stdout: {1}; stderr: {2}"
    $details = @($Result.Name, $stdout.Trim(), $stderr.Trim())
    throw ($message -f $details)
  }
}

function Remove-TestRoot {
  param([Parameter(Mandatory)][string]$Path)
  if (-not [IO.Directory]::Exists($Path)) {
    return
  }
  for ($attempt = 0; $attempt -lt 5; $attempt += 1) {
    try {
      Remove-Item -LiteralPath $Path -Recurse -Force -ErrorAction Stop
      return
    }
    catch {
      Start-Sleep -Milliseconds 200
    }
  }
}

# Child script bodies. Each runs in a fresh -NoProfile pwsh process and
# writes CHILD-OK only when every assertion inside it holds.

$beforeBody = @'
$modules = @(Get-Module Omm)
Assert-Child ($modules.Count -eq 0) (
  "Get-Module Omm must be empty, got $($modules.Count) module(s)"
)
$available = @(Get-Module -ListAvailable Omm)
Assert-Child ($available.Count -eq 1) (
  "expected one discoverable Omm module, got $($available.Count)"
)
Assert-SamePath $env:OMM_TEST_MODULE_DIR $available[0].ModuleBase (
  'Omm must be discovered from the isolated module directory'
)
foreach ($name in @('OmmRepository', 'OmmSliceId', 'OmmSliceAppend')) {
  Assert-Child ($null -eq ($name -as [type])) (
    "accelerator [$name] must be unresolved before Import-Omm"
  )
}
foreach ($name in @(
  'Omm.Storage.Repository', 'Omm.Slices.SliceId', 'Omm.Slices.SliceAppend'
)) {
  Assert-Child ($null -eq ($name -as [type])) (
    "type [$name] must not resolve before Import-Omm"
  )
}
Write-Output 'CHILD-OK'
'@

$importBody = @'
$first = @(Import-Omm *>&1)
Assert-Child ($first.Count -eq 0) (
  "Import-Omm must produce no output, got $($first.Count) item(s)"
)
$modules = @(Get-Module Omm)
Assert-Child ($modules.Count -eq 1) (
  "expected one loaded Omm module, got $($modules.Count)"
)
$module = $modules[0]
Assert-Child ($module.Version -eq [version]$env:OMM_TEST_MODULE_VERSION) (
  "module version must be $env:OMM_TEST_MODULE_VERSION, got $($module.Version)"
)
Assert-SamePath $env:OMM_TEST_MODULE_DIR $module.ModuleBase (
  'Import-Omm must load the isolated module'
)
$exported = @($module.ExportedFunctions.Keys)
Assert-Child ($exported.Count -eq 1 -and $exported[0] -eq 'Import-Omm') (
  "exported functions must be only Import-Omm, got [$($exported -join ', ')]"
)
$commands = @(Get-Command -Module Omm)
Assert-Child ($commands.Count -eq 1 -and $commands[0].Name -eq 'Import-Omm') (
  "Get-Command -Module Omm must list only Import-Omm, got [$(@($commands | ForEach-Object Name) -join ', ')]"
)
$accelerators = @{
  OmmRepository = 'Omm.Storage.Repository'
  OmmSliceId = 'Omm.Slices.SliceId'
  OmmSliceAppend = 'Omm.Slices.SliceAppend'
}
foreach ($name in $accelerators.Keys) {
  $type = $name -as [type]
  Assert-Child ($null -ne $type) (
    "accelerator [$name] must resolve after Import-Omm"
  )
  Assert-Child ($type.FullName -eq $accelerators[$name]) (
    "accelerator [$name] must resolve to $($accelerators[$name]), got $($type.FullName)"
  )
}
$second = @(Import-Omm *>&1)
Assert-Child ($second.Count -eq 0) (
  "second Import-Omm call must produce no output, got $($second.Count) item(s)"
)
$again = @(Get-Module Omm)
Assert-Child (
  $again.Count -eq 1 -and
  $again[0].Version -eq [version]$env:OMM_TEST_MODULE_VERSION
) (
  "second Import-Omm call must leave exactly one $env:OMM_TEST_MODULE_VERSION module"
)
foreach ($name in $accelerators.Keys) {
  $type = $name -as [type]
  Assert-Child ($null -ne $type -and $type.FullName -eq $accelerators[$name]) (
    "accelerator [$name] must stay mapped after the second Import-Omm call"
  )
}
Write-Output 'CHILD-OK'
'@

$commandBody = @'
$command = Get-Command Import-Omm
Assert-Child ($null -ne $command) 'Get-Command Import-Omm must find the command'
Assert-Child ($command.CommandType -eq 'Function') (
  "Import-Omm must be a function, got $($command.CommandType)"
)
Assert-Child ($command.ModuleName -eq 'Omm') (
  "Import-Omm must come from module Omm, got $($command.ModuleName)"
)
$modules = @(Get-Module Omm)
Assert-Child ($modules.Count -eq 1) (
  "Get-Command must autoload the module, got $($modules.Count) module(s)"
)
Assert-SamePath $env:OMM_TEST_MODULE_DIR $modules[0].ModuleBase (
  'Get-Command must autoload the isolated module'
)
Assert-Child ($modules[0].Version -eq [version]$env:OMM_TEST_MODULE_VERSION) (
  "module version must be $env:OMM_TEST_MODULE_VERSION, got $($modules[0].Version)"
)
foreach ($pair in @(
  @('OmmRepository', 'Omm.Storage.Repository'),
  @('OmmSliceId', 'Omm.Slices.SliceId'),
  @('OmmSliceAppend', 'Omm.Slices.SliceAppend')
)) {
  $type = $pair[0] -as [type]
  Assert-Child ($null -ne $type -and $type.FullName -eq $pair[1]) (
    "accelerator [$($pair[0])] must resolve to $($pair[1])"
  )
}
Write-Output 'CHILD-OK'
'@

$profileBody = @'
$profilePath = $env:OMM_TEST_PROFILE
$profileOutput = @(. $profilePath *>&1)
Assert-Child ($profileOutput.Count -eq 0) (
  "profile script must produce no output, got $($profileOutput.Count) item(s)"
)
$modules = @(Get-Module Omm)
Assert-Child ($modules.Count -eq 1) (
  "profile script must load one Omm module, got $($modules.Count)"
)
Assert-Child ($modules[0].Version -eq [version]$env:OMM_TEST_MODULE_VERSION) (
  "module version must be $env:OMM_TEST_MODULE_VERSION, got $($modules[0].Version)"
)
Assert-SamePath $env:OMM_TEST_MODULE_DIR $modules[0].ModuleBase (
  'profile script must load the isolated module'
)
$repoType = 'OmmRepository' -as [type]
Assert-Child ($null -ne $repoType -and $repoType.FullName -eq 'Omm.Storage.Repository') (
  'profile script must register [OmmRepository]'
)
$sliceIdType = 'OmmSliceId' -as [type]
Assert-Child ($null -ne $sliceIdType -and $sliceIdType.FullName -eq 'Omm.Slices.SliceId') (
  'profile script must register [OmmSliceId]'
)
$sliceAppendType = 'OmmSliceAppend' -as [type]
Assert-Child ($null -ne $sliceAppendType -and $sliceAppendType.FullName -eq 'Omm.Slices.SliceAppend') (
  'profile script must register [OmmSliceAppend]'
)
Write-Output 'CHILD-OK'
'@

$smokeBody = @'
Import-Omm
$modules = @(Get-Module Omm)
Assert-Child ($modules.Count -eq 1) (
  "Import-Omm must load one Omm module, got $($modules.Count)"
)
Assert-SamePath $env:OMM_TEST_MODULE_DIR $modules[0].ModuleBase (
  'smoke test must load the isolated module'
)
$repoRoot = Join-Path $env:OMM_TEST_SCRATCH 'repo'
$null = [IO.Directory]::CreateDirectory((Join-Path $repoRoot 'identities/alice'))
$open = [OmmRepository]::TryOpen($repoRoot)
Assert-Child ($open.Item2 -eq [Omm.Slices.OpenRepositoryError]::None) (
  "TryOpen failed: $($open.Item2)"
)
$repository = $open.Item1
$created = $repository.CreateSliceAppend('alice', [OmmSliceAppend]::Divider)
Assert-Child ($created.Error -eq [Omm.Slices.CreateSliceError]::None) (
  "CreateSliceAppend failed: $($created.Error)"
)
Assert-Child ($null -eq $created.Path) 'append slice Path must be null'
$meta = $created.Meta
Assert-Child ($meta.Id.IsValid) 'created slice id must be valid'
Assert-Child ($meta.Identity -eq 'alice') (
  "created identity must be alice, got $($meta.Identity)"
)
Assert-Child ($meta.Append -eq [OmmSliceAppend]::Divider) (
  "created append must be Divider, got $($meta.Append)"
)
$id = $meta.Id
$content = [Text.UTF8Encoding]::new($false).GetBytes('first note')
$appendError = $repository.Append($id, 'alice', $content)
Assert-Child ($appendError -eq [Omm.Slices.AppendSliceError]::None) (
  "Append failed: $($appendError)"
)
$read = $repository.ReadSliceMeta($id)
Assert-Child ($read.Error -eq [Omm.Slices.ReadSliceError]::None) (
  "ReadSliceMeta failed: $($read.Error)"
)
Assert-Child (-not $read.IsArchived) 'created slice must not be archived'
Assert-Child ($read.Meta.Id.Equals($id)) 'read id must match created id'
Assert-Child ($read.Meta.Identity -eq 'alice') (
  "read identity must be alice, got $($read.Meta.Identity)"
)
Assert-Child ($read.Meta.Append -eq [OmmSliceAppend]::Divider) (
  "read append must be Divider, got $($read.Meta.Append)"
)
$uuid = $id.ToString()
$bucket = $uuid.Substring(0, 2)
$fileName = $uuid.Substring(2) + '.md'
$expectedPath = Join-Path $repoRoot ('src/{0}/{1}' -f $bucket, $fileName)
Assert-Child ([IO.File]::Exists($expectedPath)) (
  "slice file must exist at src/<first2>/<rest34>.md: $expectedPath"
)
$sliceText = [IO.File]::ReadAllText($expectedPath)
Assert-Child ($sliceText.Contains('first note')) (
  'slice file must contain the appended content'
)
$newId = [OmmSliceId]::New.Invoke()
Assert-Child ($newId.IsValid) 'New.Invoke must return a valid slice id'
$parsed = [OmmSliceId]::TryParse(
  [Text.Encoding]::ASCII.GetBytes($newId.ToString())
)
Assert-Child ($parsed.Equals($newId)) 'TryParse must round-trip a slice id'
$fromPath = [OmmSliceId]::TryFromPath($expectedPath)
Assert-Child ($fromPath.Equals($id)) 'TryFromPath must recover the created id'
Write-Output 'CHILD-OK'
'@

$runWatch = [Diagnostics.Stopwatch]::StartNew()
$null = [IO.Directory]::CreateDirectory($script:TestRoot)

try {
  Invoke-Case 'manifest: Omm.psd1 fields' {
    $data = Import-PowerShellDataFile -LiteralPath $script:RepoPsd1
    $script:Manifest = $data
    Assert-Equal 'Omm.psm1' ([string]$data.RootModule) 'RootModule'
    Assert-Equal '0.1.0' ([string]$data.ModuleVersion) 'ModuleVersion'
    $assemblies = @($data.RequiredAssemblies)
    Assert-Equal 1 $assemblies.Count 'RequiredAssemblies count'
    Assert-Equal 'Omm.dll' ([string]$assemblies[0]) 'RequiredAssemblies[0]'
    Assert-Equal '7.6' ([string]$data.PowerShellVersion) 'PowerShellVersion'
    $functions = @($data.FunctionsToExport)
    Assert-Equal 1 $functions.Count 'FunctionsToExport count'
    Assert-Equal 'Import-Omm' ([string]$functions[0]) 'FunctionsToExport[0]'
    $cmdlets = @($data.CmdletsToExport)
    Assert-Equal 0 $cmdlets.Count 'CmdletsToExport count'
    $variables = @($data.VariablesToExport)
    Assert-Equal 0 $variables.Count 'VariablesToExport count'
    $aliases = @($data.AliasesToExport)
    Assert-Equal 0 $aliases.Count 'AliasesToExport count'
    $rootModulePath = Join-Path $script:PsmoduleDir ([string]$data.RootModule)
    Assert-True ([IO.File]::Exists($rootModulePath)) 'RootModule file must exist'
    $tokens = $null
    $parseErrors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile(
      $script:RepoPsd1, [ref]$tokens, [ref]$parseErrors
    )
    Assert-Equal 0 @($parseErrors).Count 'Omm.psd1 parser errors'
  }

  Invoke-Case 'manifest: Omm.psm1 parser and exports' {
    Assert-True ($null -ne $script:Manifest) 'Omm.psd1 must load before this case'
    $tokens = $null
    $parseErrors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile(
      $script:RepoPsm1, [ref]$tokens, [ref]$parseErrors
    )
    Assert-Equal 0 @($parseErrors).Count 'Omm.psm1 parser errors'
    $functions = @($ast.FindAll({
      param($node)
      $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
        $node.Name -eq 'Import-Omm'
    }, $true))
    Assert-Equal 1 $functions.Count 'Import-Omm function definitions'
    $exportCalls = @($ast.FindAll({
      param($node)
      $node -is [System.Management.Automation.Language.CommandAst] -and
        $node.GetCommandName() -eq 'Export-ModuleMember'
    }, $true))
    Assert-Equal 1 $exportCalls.Count 'Export-ModuleMember calls'
    $exportedNames = [Collections.Generic.List[string]]::new()
    $expectName = $false
    foreach ($element in $exportCalls[0].CommandElements) {
      if ($expectName) {
        $exportedNames.Add([string]$element.Value)
        $expectName = $false
        continue
      }
      $isParameter = (
        $element -is [System.Management.Automation.Language.CommandParameterAst]
      ) -and $element.ParameterName -eq 'Function'
      if ($isParameter) {
        $expectName = $true
      }
    }
    $manifestFunctions = @($script:Manifest.FunctionsToExport)
    Assert-Equal $manifestFunctions.Count $exportedNames.Count (
      'Export-ModuleMember count must match FunctionsToExport'
    )
    Assert-Equal ([string]$manifestFunctions[0]) ([string]$exportedNames[0]) (
      'Export-ModuleMember must export Import-Omm'
    )
  }

  if ($null -ne $script:Manifest) {
    $stageError = $null
    try {
      $script:ModuleVersion = [string]$script:Manifest.ModuleVersion
      $script:ModuleDir = Join-Path (Join-Path $script:ModulesDir 'Omm') (
        $script:ModuleVersion
      )
      $script:IsolatedModulePath = $script:ModulesDir + [IO.Path]::PathSeparator + (
        Join-Path $PSHOME 'Modules'
      )
      $null = [IO.Directory]::CreateDirectory($script:ArtifactsDir)

      $publishWatch = [Diagnostics.Stopwatch]::StartNew()
      $publishArguments = @(
        'publish', $script:OmmProject, '-c', 'Release', '-o', $script:ModuleDir,
        '--nologo', '-v:q', "-p:ArtifactsPath=$($script:ArtifactsDir)"
      )
      $publishOutput = @(& dotnet @publishArguments 2>&1)
      $publishCode = $LASTEXITCODE
      $publishWatch.Stop()
      if ($publishCode -ne 0) {
        $outputText = $publishOutput -join [Environment]::NewLine
        throw ("dotnet publish failed with exit code {0}: {1}" -f $publishCode, $outputText)
      }
      Copy-Item -LiteralPath $script:RepoPsd1, $script:RepoPsm1 -Destination $script:ModuleDir
      Write-Host ("publish  dotnet publish took {0} ms" -f $publishWatch.ElapsedMilliseconds)

      # PowerShell 7.6 has no -Profile switch. A fresh -NoProfile child that
      # dot-sources a profile file containing the documented Import-Omm line
      # covers the same path without touching the user's real profile.
      $profilePath = Join-Path $script:TestRoot 'profile.ps1'
      [IO.File]::WriteAllText(
        $profilePath, "Import-Omm`n", [Text.Encoding]::ASCII
      )
      $smokeScratch = Join-Path $script:TestRoot 'smoke'

      $beforeScript = New-ChildScript -Name 'before' -Body $beforeBody
      $importScript = New-ChildScript -Name 'import' -Body $importBody
      $commandScript = New-ChildScript -Name 'command' -Body $commandBody
      $profileScript = New-ChildScript -Name 'profile' -Body $profileBody
      $smokeScript = New-ChildScript -Name 'smoke' -Body $smokeBody

      # Start all children at once so their startup costs overlap.
      $script:ChildJobs['before'] = Start-PwshChild -Name 'before' -ScriptPath $beforeScript
      $script:ChildJobs['import'] = Start-PwshChild -Name 'import' -ScriptPath $importScript
      $script:ChildJobs['command'] = Start-PwshChild -Name 'command' -ScriptPath $commandScript
      $profileEnvironment = @{ OMM_TEST_PROFILE = $profilePath }
      $script:ChildJobs['profile'] = Start-PwshChild -Name 'profile' -ScriptPath $profileScript -ExtraEnvironment $profileEnvironment
      $smokeEnvironment = @{ OMM_TEST_SCRATCH = $smokeScratch }
      $script:ChildJobs['smoke'] = Start-PwshChild -Name 'smoke' -ScriptPath $smokeScript -ExtraEnvironment $smokeEnvironment
    }
    catch {
      $stageError = $_.Exception.Message
    }

    if ($null -ne $stageError) {
      Invoke-Case 'layout: publish and stage isolated module' {
        throw $stageError
      }
    }
    else {
      Invoke-Case 'layout: isolated module directory' {
        Assert-True ([IO.Directory]::Exists($script:ModuleDir)) (
          "module directory missing: $($script:ModuleDir)"
        )
        foreach ($name in @('Omm.psd1', 'Omm.psm1', 'Omm.dll')) {
          $path = Join-Path $script:ModuleDir $name
          Assert-True ([IO.File]::Exists($path)) "staged file missing: $path"
        }
        $dllPath = Join-Path $script:ModuleDir 'Omm.dll'
        Assert-True ([IO.FileInfo]::new($dllPath).Length -gt 0) 'Omm.dll must not be empty'
        Assert-Equal $script:ModuleVersion (
          [IO.Path]::GetFileName($script:ModuleDir)
        ) 'version directory must match ModuleVersion'
        $moduleName = [IO.Path]::GetFileName(
          [IO.Path]::GetDirectoryName($script:ModuleDir)
        )
        Assert-Equal 'Omm' $moduleName 'module directory name'
      }

      Invoke-Case 'autoload: fresh shell has no Omm module or accelerators' {
        Assert-ChildOk (Complete-PwshChild -Job ($script:ChildJobs['before']))
      }

      Invoke-Case 'autoload: Import-Omm loads module and accelerators' {
        Assert-ChildOk (Complete-PwshChild -Job ($script:ChildJobs['import']))
      }

      Invoke-Case 'autoload: Get-Command Import-Omm loads module' {
        Assert-ChildOk (Complete-PwshChild -Job ($script:ChildJobs['command']))
      }

      Invoke-Case 'autoload: profile line Import-Omm loads module' {
        Assert-ChildOk (Complete-PwshChild -Job ($script:ChildJobs['profile']))
      }

      Invoke-Case 'smoke: create append and read a slice' {
        Assert-ChildOk (Complete-PwshChild -Job ($script:ChildJobs['smoke']))
      }
    }
  }
}
finally {
  foreach ($job in $script:ChildJobs.Values) {
    Stop-PwshChild -Job $job
  }
  Remove-TestRoot -Path $script:TestRoot
}

$runWatch.Stop()
$total = $script:Passed + $script:Failed
Write-Host ''
Write-Host ("{0} passed, {1} failed, {2} total ({3} ms)" -f $script:Passed, $script:Failed, $total, $runWatch.ElapsedMilliseconds)
if ($script:Failed -gt 0 -or $total -eq 0) {
  exit 1
}
