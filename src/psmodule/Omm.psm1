#Requires -Version 7.6

Set-StrictMode -Version Latest

$requiredTypes = @(
  'Omm.Storage.Repository'
  'Omm.Slices.SliceId'
  'Omm.Slices.SliceAppend'
)

foreach ($typeName in $requiredTypes) {
  if ($null -eq ($typeName -as [type])) {
    throw (
      "Omm module failed to load: missing type $typeName. " +
      'Make sure Omm.dll sits next to Omm.psd1 and Omm.psm1 in the ' +
      'module directory.'
    )
  }
}

$accelerators = @{
  OmmRepository = 'Omm.Storage.Repository'
  OmmSliceId = 'Omm.Slices.SliceId'
  OmmSliceAppend = 'Omm.Slices.SliceAppend'
}

try {
  $flags = [Reflection.BindingFlags]'Static,Public,NonPublic'
  $accelType = [psobject].Assembly.GetType(
    'System.Management.Automation.TypeAccelerators'
  )

  if ($null -eq $accelType) {
    throw 'TypeAccelerators type is unavailable.'
  }

  $tableProperty = $accelType.GetProperty('Get', $flags)
  $addMethod = $accelType.GetMethod(
    'Add',
    $flags,
    $null,
    [type[]]@([string], [type]),
    $null
  )

  if ($null -eq $tableProperty -or $null -eq $addMethod) {
    throw 'Cannot access the TypeAccelerators registration API.'
  }

  $table = $tableProperty.GetValue($null)

  foreach ($entry in $accelerators.GetEnumerator()) {
    if (-not $table.ContainsKey($entry.Key)) {
      $targetType = $entry.Value -as [type]
      $null = $addMethod.Invoke($null, [object[]]@($entry.Key, $targetType))
    }
  }
}
catch {
  Write-Warning (
    "Omm type accelerator registration failed: $($_.Exception.Message)"
  )
}

<#
.SYNOPSIS
Loads the Omm module and registers its type accelerators.

.DESCRIPTION
Call Import-Omm once to make the accelerators [OmmRepository],
[OmmSliceId] and [OmmSliceAppend] available. Calling it again does
nothing. Add Import-Omm to your profile to load the module in every
session.
#>
function Import-Omm { }

Export-ModuleMember -Function Import-Omm
