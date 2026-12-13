$ErrorActionPreference='Stop'
$repo=(Get-Location).Path
$base=Join-Path $repo 'artifacts/ad-dev01-backend-pin-parity'
$path=[IO.File]::ReadAllText((Join-Path $base 'private-config-path.txt')).Trim()
$pin='2f7dcb5519c3eea231dc6d703a6630a061e51b96'
$source=(Resolve-Path artifacts/backend-source-2f7dcb5).Path
$publicationRoot=(Resolve-Path artifacts/ad-dev01-native-audit-live-r2/live/publication).Path
$runtime=Import-Module ../MyDmsVn-Vps/scripts/dev/LaptopNative.Runtime.psm1 -DisableNameChecking -PassThru
$result=& $runtime {
  param($sourcePath,$sha,$pubRoot,$configPath)
  $ctx=Get-LaptopNativeContext LaptopNative $sourcePath $sha $sha $pubRoot
  $mutex=New-LaptopNativeLock Output $pubRoot
  try {
    $pub=Read-LaptopNativePublication $pubRoot $sha $sha
    $fixture=Read-LaptopNativeFixture $pub
    $receipt=Get-Content -Raw -LiteralPath (Join-Path $pubRoot 'fixture.json') | ConvertFrom-Json -DateKind String
    if((Get-LaptopNativeHash (Join-Path $pubRoot 'fixture.json')) -cne $fixture.Hash){throw 'Fixture receipt changed'}
    $cfg=Read-LaptopNativeConfig $configPath $sha $sha @($ctx.Source,$ctx.Tools,$ctx.Output)
    if($cfg.purpose -cne 'Integration' -or $cfg.schemaTarget -ne 13 -or $cfg.fixtureId -cne $fixture.Receipt.fixtureId -or
       $fixture.Receipt.backendSourceSha -cne $sha -or $fixture.Receipt.sql.sqlTlsMode -cne 'EncryptedLoopback'){
      throw 'Read-only recheck requires the original owned schema13 fixture'
    }
    $settings=[System.Data.SqlClient.SqlConnectionStringBuilder]::new((Read-LaptopNativeSecret $cfg.oracleConnectionStringFile))
    if($settings.DataSource -notmatch '^tcp:(127\.0\.0\.1|\[::1\]),[1-9][0-9]{0,4}$' -or
       -not $settings.Encrypt -or -not $settings.TrustServerCertificate -or $settings.IntegratedSecurity -or
       $settings.InitialCatalog -cne $cfg.expectedSqlDatabaseName){
      throw 'Oracle settings do not match the approved TCP loopback fixture'
    }
    $connection=[System.Data.SqlClient.SqlConnection]::new($settings.ConnectionString)
    try{
      $connection.Open()
      $query=$connection.CreateCommand()
      $query.CommandText=@"
SELECT CONVERT(nvarchar(128),SERVERPROPERTY('ServerName')),DB_NAME(),DB_ID(),
 CONVERT(varchar(33),d.create_date,126),CONNECTIONPROPERTY('net_transport'),
 CONNECTIONPROPERTY('client_net_address'),CONNECTIONPROPERTY('local_net_address'),
 CONNECTIONPROPERTY('local_tcp_port')
FROM sys.databases d WHERE d.database_id=DB_ID();
"@
      $read=$query.ExecuteReader()
      if(-not $read.Read() -or $read[0] -ine $cfg.expectedSqlServerName -or $read[1] -cne $cfg.expectedSqlDatabaseName -or
         $read[2] -ne $fixture.Receipt.sql.id -or [DateTimeOffset]::Parse($read[3]).DateTime -ne [DateTimeOffset]::Parse($receipt.sql.created).DateTime -or $read[4] -cne 'TCP' -or
         -not ([Net.IPAddress]::IsLoopback([Net.IPAddress]::Parse($read[5]))) -or
         -not ([Net.IPAddress]::IsLoopback([Net.IPAddress]::Parse($read[6]))) -or $read[7] -ne [int]($settings.DataSource.Split(',')[-1])){
        throw ("Oracle binding comparison: server={0}, db={1}, id={2}, created={3}, tcp={4}, clientLoopback={5}, localLoopback={6}, port={7}" -f
 ($read[0] -ieq $cfg.expectedSqlServerName),($read[1] -ceq $cfg.expectedSqlDatabaseName),($read[2] -eq $fixture.Receipt.sql.id),
 ([DateTimeOffset]::Parse($read[3]).DateTime -eq [DateTimeOffset]::Parse($receipt.sql.created).DateTime),($read[4] -ceq 'TCP'),([Net.IPAddress]::IsLoopback([Net.IPAddress]::Parse($read[5]))),
 ([Net.IPAddress]::IsLoopback([Net.IPAddress]::Parse($read[6]))),($read[7] -eq [int]($settings.DataSource.Split(',')[-1])))
      }
      $read.Close()
      $query.CommandText=@"
SELECT DISTINCT TOP(2) s.SaleId FROM dbo.SalesReceipts s
JOIN dbo.SalesReceiptLines l ON l.SaleId=s.SaleId
WHERE s.Status='Draft' AND s.PostedAtUtc IS NULL
AND l.[LineNo]=1 AND l.Qty=1.25 AND l.UnitPrice=2 AND l.IsGift=0;
"@
      $read=$query.ExecuteReader()
      if(-not $read.Read()){throw 'Original synthetic draft was not found'}
      $saleId=$read.GetInt64(0)
      if($read.Read()){throw 'More than one synthetic draft matches'}
      $read.Close()
    } finally {$connection.Dispose()}
    $observation=Invoke-LaptopNativeSql $ctx $pub $configPath $cfg ObserveSale $saleId
    if($observation.status -cne 'OBSERVED' -or $observation.matchingRows -ne 1){throw 'Oracle did not verify the retained draft'}
    return [ordered]@{
      schemaVersion=1; executionMode='LaptopNative'; kind='PostRunOracleRecheck'
      verifiedAt=[DateTime]::UtcNow.ToString('o'); backendSourceSha=$sha; toolsSha=$sha
      originalFixtureSha256=$fixture.Hash; publicationSha256=$pub.Hash; schemaTarget=13
      selectedSaleCount=1; role='SELECT-only'; action='ObserveSale'; exitCode=0; observation=$observation
    }
  } finally {$mutex.ReleaseMutex(); $mutex.Dispose()}
} $source $pin $publicationRoot $path
$result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $base 'oracle-post-run-review.json') -Encoding utf8NoBOM
