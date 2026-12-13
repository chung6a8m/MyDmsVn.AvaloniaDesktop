# Run with PowerShell from any directory. No publish output is created.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$runner = Join-Path $root 'tools/laptop/Invoke-LaptopVerification.ps1'
$engine = (Get-Process -Id $PID).Path
$owned = Join-Path ([IO.Path]::GetTempPath()) ("laptop-guard-" + [Guid]::NewGuid().ToString('N'))
$count = 0

foreach ($case in @(
    @{ Args = @('-Task', 'Build'); Message = 'Explicit -ExecutionMode LaptopNative is required' },
    @{ Args = @('-ExecutionMode', 'LaptopNative', '-Task', 'Unknown'); Message = 'Unknown LaptopNative task' }
)) {
    $arguments = $case.Args
    $log = & $engine -NoProfile -File $runner @arguments -OutputPath $owned 2>&1
    if ($LASTEXITCODE -eq 0 -or ($log -join "`n") -notmatch [Regex]::Escape($case.Message) -or
        (Test-Path -LiteralPath $owned)) {
        throw "Invalid router request had an unexpected result. $log"
    }
    $count++
}

Push-Location $root
try {
    foreach ($project in @(
        'src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj',
        'spikes/ad-00b/GridLookupDock.Spike/GridLookupDock.Spike.csproj'
    )) {
        $common = @('-p:ExecutionMode=LaptopNative', '-p:NoBuild=true', '-p:Configuration=Release',
            '-p:RuntimeIdentifier=win-x64', '-p:SelfContained=false', "-p:PublishDir=$owned")
        foreach ($case in @(
            @{ Flags = @(); Message = "imported LaptopWinX64 profile" },
            @{ Flags = @('-p:PublishProfile=Wrong'); Message = "imported LaptopWinX64 profile" },
            @{ Flags = @('-p:PublishProfile=LaptopWinX64', '-p:RuntimeIdentifier=linux-x64'); Message = "requires Release, win-x64" },
            @{ Flags = @('-p:PublishProfile=LaptopWinX64', '-p:SelfContained=true'); Message = "requires Release, win-x64" }
        )) {
            $extra = $case.Flags
            $log = & dotnet msbuild $project -nologo -t:Publish @common @extra 2>&1
            if ($LASTEXITCODE -eq 0 -or ($log -join "`n") -notmatch [Regex]::Escape($case.Message) -or
                (Test-Path -LiteralPath $owned)) {
                throw "Publish guard had an unexpected result for $project. $log"
            }
            $count++
        }
        & dotnet msbuild $project -nologo -t:ValidateLaptopNativeClientPublication @common -p:PublishProfile=LaptopWinX64
        if ($LASTEXITCODE -ne 0) { throw "Valid profile was refused for $project." }
        $count++
    }
} finally {
    Pop-Location
}
Write-Output "$count LaptopNative router/guard cases passed."
