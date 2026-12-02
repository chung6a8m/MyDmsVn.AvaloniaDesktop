# Kiểm chứng workspace native trên Windows x64

Probe chạy lúc 05:34 UTC ngày 02/12/2026 trên source sạch `50782fbad4b9cacb1487100797cb56a87b4a7c4e`. Máy Windows 11 Home Single Language build 26300 x64 có một màn hình ở 100%. Probe mở cửa sổ Win32 thật, sử dụng thư mục dữ liệu thử riêng và thao tác bằng control cùng routed event Avalonia trong process.

- [Report 8 ca](native-workspace.json) ghi kết quả G-AD-01B-01/02/03, gồm khôi phục focus sau khi hủy đóng, đưa editor về thanh tab và giữ nội dung, và phục hồi cửa sổ ngoài màn hình. Bản đọc dùng LF và có newline cuối. ZIP lưu nguyên byte report.
- [Ảnh giao diện Sáng](workspace-light.png) chụp bằng `RenderTargetBitmap` trong ứng dụng ngay sau khi đối chiếu focus. Ảnh chỉ có UI và dữ liệu tổng hợp của harness, đã rà soát để công bố và giữ nguyên byte. Bốn nhãn tab tiếng Việt đọc được.
- [ZIP bằng chứng gốc](originals.zip) chứa report, ảnh, mã C# cùng project của harness và receipt startup/shutdown của package Windows cục bộ. [Manifest SHA-256](manifest.json) ghi source, hash từng file gốc, DLL ứng dụng được nạp trong probe, DLL của harness, và hash của archive cùng DLL package Windows cục bộ.
- Workflow runtime lưu package và smoke report do CI build từ cùng source SHA. Package smoke chỉ kiểm tra startup/shutdown. [Artifact CI Windows](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46818008757/artifacts/15574655400).

Phạm vi native là một màn hình ở 100%. Bàn phím hệ điều hành, IME, mixed DPI và chuyển màn hình vật lý chưa chạy. Ca geometry mô phỏng bao phủ mixed DPI. B **NOT REQUESTED**.

## Đối chiếu và tái lập

Chạy trong PowerShell 7 từ repository root trên Windows với SDK `10.0.404` và desktop tương tác. Các lệnh kiểm tra hash trước khi giải nén và chạy bản source đã thử từ thư mục tạm. Restore dùng `NuGet.config` của source đó.

```powershell
$evidence = (Resolve-Path 'docs/evidence/ad-01b/runs/50782fbad4b9cacb1487100797cb56a87b4a7c4e/win-x64').Path
$manifest = Get-Content -Raw "$evidence/manifest.json" | ConvertFrom-Json -AsHashtable
$sha = $manifest.clientCommit
$probe = (New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) ('mydmsvn-workspace-' + [Guid]::NewGuid().ToString('N')))).FullName
$zip = "$evidence/originals.zip"

function Confirm-Ad01bHash($file, $expected) {
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ine $expected) {
        throw "SHA-256 mismatch: $file"
    }
}

Confirm-Ad01bHash $zip $manifest.originalsZip.sha256
Expand-Archive -LiteralPath $zip -DestinationPath "$probe/originals"
foreach ($entry in $manifest.originalsZip.entriesSha256.GetEnumerator()) {
    Confirm-Ad01bHash "$probe/originals/$($entry.Key)" $entry.Value
}
foreach ($file in $manifest.publishedFilesSha256.GetEnumerator()) {
    Confirm-Ad01bHash "$evidence/$($file.Key)" $file.Value
}

git archive --format=zip -o "$probe/source.zip" $sha
if ($LASTEXITCODE -ne 0) { throw 'Source export failed' }
Expand-Archive -LiteralPath "$probe/source.zip" -DestinationPath "$probe/source"
Confirm-Ad01bHash "$probe/source/src/MyDmsVn.AvaloniaDesktop/packages.lock.json" $manifest.clientPackageLockSha256
Push-Location "$probe/source"
try {
    dotnet build "$probe/originals/harness/NativeProbe.csproj" -c Release --artifacts-path "$probe/isolated-build" "-p:RepositoryRoot=$probe/source" "-p:SourceRevisionId=$sha" "-p:RestoreConfigFile=$probe/source/NuGet.config"
    if ($LASTEXITCODE -ne 0) { throw 'Probe build failed' }
} finally {
    Pop-Location
}

$env:AVALONIA_TELEMETRY_OPTOUT = '1'
Push-Location $probe
try {
    dotnet "$probe/isolated-build/bin/NativeProbe/release/MyDmsVn.AvaloniaDesktop.Tests.dll" "$probe/verified" --oversized
    if ($LASTEXITCODE -ne 0) { throw 'Probe failed' }
} finally {
    Pop-Location
}
Get-Content "$probe/verified/native-workspace.json"
```

Bản chạy mới có thời điểm, thông tin màn hình và hash binary riêng. Đối chiếu kết quả từng ca và trường `assemblyVersion` với source SHA.
