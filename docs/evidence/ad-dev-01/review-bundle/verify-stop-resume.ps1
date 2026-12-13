$ErrorActionPreference='Stop'
$repo=(Get-Location).Path
$work=Join-Path $repo 'artifacts/ad-dev01-native-audit-stop-resume'
$null=New-Item -ItemType Directory -Path $work
$tool=Join-Path (Resolve-Path ../MyDmsVn-Vps).Path 'scripts/dev'
$source=(Resolve-Path artifacts/backend-source-2f7dcb5).Path
$pin='2f7dcb5519c3eea231dc6d703a6630a061e51b96'
$configPath=[IO.File]::ReadAllText((Join-Path $repo 'artifacts/ad-dev01-backend-pin-parity/private-config-path.txt')).Trim()
$publication=(Resolve-Path artifacts/ad-dev01-native-audit-live-r2/live/publication).Path
$package=(Resolve-Path artifacts/ad-dev01-native-audit-client-r2/package).Path
$checks=Join-Path $repo 'artifacts/ad-dev01-backend-pin-parity/client-state-lifecycle.py'
$native=@{ExecutionMode='LaptopNative'; SourcePath=$source; SourceSha=$pin; ToolsSha=$pin; ConfigPath=$configPath}
$stop=@{ExecutionMode='LaptopNative'; SourceSha=$pin; ToolsSha=$pin; ConfigPath=$configPath; OutputPath=$publication}
$verified=& (Join-Path $tool 'Test-LaptopEnvironment.ps1') @native -Scope Integration -PublicationPath $publication -OutputPath (Join-Path $work 'integration-preflight')
if($verified.status -cne 'PASS' -or $verified.sql.sqlTlsMode -cne 'EncryptedLoopback' -or $verified.sql.originalProfile -cne 'schema13-live'){
  throw 'Integration preflight did not attest the selected owned fixture'
}
$serviceBefore=Get-CimInstance Win32_Service -Filter "Name='MSSQLSERVER'"
if($serviceBefore.State -ne 'Running'){throw 'Expected configured SQL service running before Host lifecycle'}
function Read-HostCoreRuntime($processId) {
  $modules=@(Get-Process -Id $processId -Module | Where-Object ModuleName -EQ 'coreclr.dll')
  if($modules.Count -ne 1 -or $modules[0].FileName -notmatch '[\\/]Microsoft\.NETCore\.App[\\/](10\.0\.\d+)[\\/]coreclr\.dll$'){
    throw 'Could not identify actual shared .NET 10 runtime in the owned Host process'
  }
  return $Matches[1]
}
$running=$false
$readyReceipts=@(Get-ChildItem -LiteralPath $publication -Filter 'ready-*.json' -File | Select-Object -ExpandProperty Name)
try {
  $first=& (Join-Path $tool 'Start-LaptopBackend.ps1') @native -OutputPath $publication
  $running=$true
  if($first.status -cne 'READY' -or $first.hostProcess -cne 'created' -or $first.audit -cne 'WindowsProtected' -or
     $first.sql.epoch -cne $verified.sql.epoch -or $first.sql.id -ne $verified.sql.id){throw 'Unexpected first Host readiness'}
  $firstCore=Read-HostCoreRuntime $first.pid
  $firstTicks=(Get-Process -Id $first.pid).StartTime.ToUniversalTime().Ticks
  & python $checks $work $publication $package before
  if($LASTEXITCODE){throw 'FDD Client draft/pending seed failed'}
  $stopped=& (Join-Path $tool 'Stop-LaptopBackend.ps1') @stop
  $running=$false
  $observed=Get-Process -Id $first.pid -ErrorAction SilentlyContinue
  if($stopped.status -cne 'STOPPED' -or ($null -ne $observed -and $observed.StartTime.ToUniversalTime().Ticks -eq $firstTicks)){
    throw 'Owned Host Stop did not settle the first launch'
  }
  $second=& (Join-Path $tool 'Start-LaptopBackend.ps1') @native -OutputPath $publication
  $running=$true
  if($second.status -cne 'READY' -or $second.hostProcess -cne 'created' -or $second.audit -cne 'WindowsProtected' -or
     $second.httpsOrigin -cne $first.httpsOrigin -or $second.fixtureId -cne $first.fixtureId -or
     $second.fixtureSha256 -cne $first.fixtureSha256 -or $second.publicationSha256 -cne $first.publicationSha256 -or
     $second.sql.id -ne $first.sql.id -or $second.sql.epoch -cne $first.sql.epoch -or
     $second.sql.created -cne $first.sql.created){
    throw 'Resumed Host did not preserve the fixture binding'
  }
  $secondCore=Read-HostCoreRuntime $second.pid
  & python $checks $work $publication $package after
  if($LASTEXITCODE){throw 'FDD Client draft/pending preservation check failed'}
} finally {
  if($running){
    $finalStop=& (Join-Path $tool 'Stop-LaptopBackend.ps1') @stop
    if($finalStop.status -cne 'STOPPED'){throw 'Final owned Host Stop did not report STOPPED'}
  }
}
$serviceAfter=Get-CimInstance Win32_Service -Filter "Name='MSSQLSERVER'"
if($serviceAfter.State -ne 'Running' -or $serviceAfter.ProcessId -ne $serviceBefore.ProcessId){
  throw 'SQL service did not preserve its process through Host Stop/Resume'
}
$newReady=@(Get-ChildItem -LiteralPath $publication -Filter 'ready-*.json' -File | Where-Object Name -NotIn $readyReceipts)
if($newReady.Count -ne 2){throw 'Expected two new owned Host readiness receipts'}
[ordered]@{
  schemaVersion=1; executionMode='LaptopNative'; scenario='StopResumeWithClientState'; status='PASS'
  backendSourceSha=$pin; toolsSha=$pin; schemaTarget=13; engine=$verified.sql.productVersion
  edition=$verified.sql.edition; tls=$verified.sql.sqlTlsMode; audit=$second.audit
  integrationPreflightSha256=(Get-FileHash -LiteralPath (Join-Path $work 'integration-preflight/environment.json')).Hash.ToLowerInvariant()
  launchReceiptsSha256=@($newReady | ForEach-Object {(Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant()})
  hostCoreRuntimeVersions=@($firstCore,$secondCore)
  sameDb=$true; sameEpoch=$true; sameOrigin=$true; finalHostStopped=$true; sameSqlServiceProcess=$true
  beforeClient=(Get-Content -LiteralPath (Join-Path $work 'before-evidence.json') -Raw | ConvertFrom-Json)
  afterClient=(Get-Content -LiteralPath (Join-Path $work 'after-evidence.json') -Raw | ConvertFrom-Json)
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $work 'laptop-verification.json') -Encoding utf8NoBOM
