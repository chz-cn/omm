@{
  RootModule = 'Omm.psm1'
  ModuleVersion = '0.1.0'
  GUID = 'e544d603-c484-4816-9bab-af6d0ca67d9e'
  Author = 'Omm contributors'
  CompanyName = 'Omm contributors'
  Copyright = '(c) Omm contributors'
  Description = 'Stores agent memory as Markdown slices for PowerShell.'
  PowerShellVersion = '7.6'
  RequiredAssemblies = @('Omm.dll')
  FunctionsToExport = @('Import-Omm')
  CmdletsToExport = @()
  VariablesToExport = @()
  AliasesToExport = @()
  PrivateData = @{
    PSData = @{
      Tags = @('omm', 'memory', 'markdown', 'powershell')
      ProjectUri = 'https://github.com/chz-cn/omm'
      LicenseUri = 'https://github.com/chz-cn/omm/blob/main/LICENSE'
    }
  }
}
