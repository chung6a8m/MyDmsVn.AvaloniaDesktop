[CmdletBinding()]
param(
    [string] $ExecutionMode,
    [string] $Project,
    [string] $OutputPath,
    [switch] $NativeSmoke
)

if ($Project -cnotin @('Runtime', 'Spike')) { throw 'Select -Project Runtime or Spike.' }
& (Join-Path $PSScriptRoot 'Invoke-LaptopVerification.ps1') -ExecutionMode $ExecutionMode `
    -Task Publish -Project $Project -OutputPath $OutputPath -NativeSmoke:$NativeSmoke
exit $LASTEXITCODE
