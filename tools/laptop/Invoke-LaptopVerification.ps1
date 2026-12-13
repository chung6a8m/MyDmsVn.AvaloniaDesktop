[CmdletBinding()]
param(
    [string] $ExecutionMode,
    [string] $Task,
    [string] $Project,
    [string] $OutputPath,
    [string] $BackendSourcePath,
    [string] $BackendToolsPath,
    [string] $BackendToolsSha,
    [string] $ConfigPath,
    [string] $Scenario,
    [switch] $PrepareFixture,
    [switch] $AllowEncryptedLoopback,
    [switch] $NativeSmoke
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($ExecutionMode -cne 'LaptopNative') { throw 'Explicit -ExecutionMode LaptopNative is required.' }
if ($Task -cnotin @('Build', 'Publish', 'OpenApi', 'Live')) { throw 'Unknown LaptopNative task.' }
if (-not $OutputPath) { throw 'A fresh -OutputPath is required.' }
$arguments = @('--execution-mode', $ExecutionMode, '--task', $Task, '--output-path', $OutputPath)
$options = [ordered] @{
    '--project' = $Project
    '--backend-source-path' = $BackendSourcePath
    '--backend-tools-path' = $BackendToolsPath
    '--backend-tools-sha' = $BackendToolsSha
    '--config-path' = $ConfigPath
    '--scenario' = $Scenario
}
foreach ($option in $options.GetEnumerator()) {
    if ($option.Value) { $arguments += @($option.Key, $option.Value) }
}
if ($PrepareFixture) { $arguments += '--prepare-fixture' }
if ($AllowEncryptedLoopback) { $arguments += '--allow-encrypted-loopback' }
if ($NativeSmoke) { $arguments += '--native-smoke' }
& python (Join-Path $PSScriptRoot 'workflow.py') @arguments
exit $LASTEXITCODE
