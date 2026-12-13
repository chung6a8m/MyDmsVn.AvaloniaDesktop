# Laptop Release — LaptopWinX64

Theo [OWN-AD-03](../decisions/OWN-AD-03.md), Release publication trên laptop Windows x64 chọn `LaptopWinX64`, `RuntimeIdentifier=win-x64`, `SelfContained=false`. Profile có ở runtime và spike. CI tiếp tục **Default**, tức không truyền `PublishProfile`, với các giá trị self-contained/RID hiện có.

[OWN-AD-04](../decisions/OWN-AD-04.md) bổ sung [LaptopNative](laptop-native.md) cho cả Dev A và Backend được chuẩn bị từ repo Client: không gọi container/WSL, dùng SQL native đã cấu hình khi cần live SQL. Dùng [wrapper AD-DEV-01](laptop-native.md#5-lệnh-laptopnative) để kiểm tra profile đã import và ghi sidecar. Các bước chi tiết dưới đây giải thích restore, publish và smoke của Client.

## Phạm vi sử dụng

| Thao tác | Cấu hình áp dụng | Evidence |
| --- | --- | --- |
| Build/test thường ngày trên laptop | Lệnh build/test hiện hữu, không cần profile publish | Suite/scenario thực chạy |
| Publish Release runtime hoặc spike trên laptop | `LaptopWinX64`, `win-x64`, framework-dependent | Local artifact và scenario thực chạy |
| CI contract/runtime/spike | Default hiện hữu | CI theo exact HEAD |
| AD-07A candidate, upgrade, bản phân phối | Self-contained theo workflow/gate CI hoặc tác vụ phân phối được giao riêng; không là fallback laptop A | Candidate qualification riêng |

Lượt laptop không cần tạo thêm ba package RID. Profile không thu hẹp `RuntimeIdentifiers` hoặc thay lock graph; NuGet cache và output build/test vẫn cần dung lượng. Bản publish không kèm .NET runtime, nhưng vẫn cần Avalonia/native dependencies của ứng dụng. Không bật trimming/AOT trong increment này.

## Điều kiện

- Checkout đúng SHA trên Windows x64, .NET SDK đúng `global.json` (hiện `10.0.405`), Python 3.11+ và Git. Không thay SDK pin khi máy thiếu SDK.
- Máy chạy có shared runtime x64 `Microsoft.NETCore.App` từ 10.0.16 trở lên trong dòng 10.0. Kiểm tra `dotnet --list-runtimes`; native startup xác nhận runtime thật được chọn. Bản FDD có thể dùng patch mới hơn patch tối thiểu trong runtimeconfig, vì vậy report ghi riêng hai giá trị.
- Native smoke cần desktop session tương tác. Cross-publish từ OS khác chỉ chứng minh build/output, không chứng minh Windows startup.

[Microsoft: dotnet publish](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-publish) mô tả `.pubxml` và khác biệt CLI/Visual Studio. CLI bên dưới truyền tường minh `-c`, `-r`, `--self-contained`, thay vì suy cấu hình chỉ từ tên profile. Không tạo `Default.pubxml` hoặc đặt profile toàn cục trong `Directory.Build.props`.

## 1. Chọn project và output mới

Chạy PowerShell từ repository root. Chọn một `$app` theo tác vụ; không cần publish cả runtime và spike cho mọi thay đổi.

```powershell
$ErrorActionPreference = 'Stop'
$app = 'src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj'
# Khi cần spike, dùng dòng này thay cho dòng $app ở trên:
# $app = 'spikes/ad-00b/GridLookupDock.Spike/GridLookupDock.Spike.csproj'

$sha = (git rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve source SHA' }
$projectName = [IO.Path]::GetFileNameWithoutExtension($app)
$run = [guid]::NewGuid().ToString('N').Substring(0, 8)
$evidence = New-Item -ItemType Directory "artifacts/laptop/$sha/$projectName-$run" |
    Select-Object -ExpandProperty FullName
$package = Join-Path $evidence 'package'

git status --short
dotnet --version
if ($LASTEXITCODE -ne 0) { throw 'Pinned SDK unavailable' }
dotnet --list-runtimes | Tee-Object -FilePath "$evidence/installed-runtimes.txt"
if ($LASTEXITCODE -ne 0) { throw 'Cannot list installed runtimes' }
```

Chỉ dùng checkout sạch để tạo evidence theo SHA. Đường dẫn mới theo SHA/lượt chạy tránh file runtime còn sót từ output self-contained cũ. Profile cũng có default output riêng dưới `bin/LaptopWinX64/publish/`; các lượt evidence dùng `-o` bên dưới để tạo thư mục mới. Không xóa cache, draft, journal, keyring hoặc artifact đang được hồ sơ khác viện dẫn.

## 2. Locked restore và publish

Restore không truyền `-r` hay `PublishProfile` toàn cục. Hai app đã khai báo graph ba RID trong lock; các library tham chiếu có graph `net10.0`. Publish chọn `win-x64` từ graph đó. Không thêm `--no-build` vì build trước có thể dùng cấu hình publish khác.

```powershell
dotnet restore $app --locked-mode -p:SelfContained=false --configfile NuGet.config 2>&1 |
    Tee-Object -FilePath "$evidence/restore.log"
if ($LASTEXITCODE -ne 0) { throw 'Locked restore failed' }

dotnet publish $app -c Release -r win-x64 --self-contained false `
    -p:PublishProfile=LaptopWinX64 -p:PublishTrimmed=false -p:PublishAot=false `
    --no-restore -o $package 2>&1 | Tee-Object -FilePath "$evidence/publish.log"
if ($LASTEXITCODE -ne 0) { throw 'LaptopWinX64 publish failed' }

git diff --exit-code -- '**/packages.lock.json'
if ($LASTEXITCODE -ne 0) { throw 'Publish changed a package lockfile' }

python spikes/ad-00b/package-notices.py $package --project $app `
    --deployment-mode framework-dependent --inventory
if ($LASTEXITCODE -ne 0) { throw 'Published dependency notices failed' }

$files = @(Get-ChildItem $package -File -Recurse)
[ordered]@{
    clientCommit = $sha
    project = $app
    publishProfile = 'LaptopWinX64'
    configuration = 'Release'
    runtimeIdentifier = 'win-x64'
    selfContained = $false
    deploymentMode = 'framework-dependent'
    sdk = (dotnet --version).Trim()
    fileCount = $files.Count
    bytes = ($files | Measure-Object -Property Length -Sum).Sum
    package = $package
} | ConvertTo-Json | Set-Content -Encoding utf8 "$evidence/publication.json"
Get-FileHash "$package/$projectName.dll" -Algorithm SHA256
```

Lưu cả command thực chạy và exit codes vào hồ sơ. `publication.json` là provenance của command đã chọn; shape verifier kiểm artifact thực và không tự chứng minh MSBuild đã import file profile nào. Nếu command bị đổi, sửa record theo command thật.

Notices và runtime smoke mode FDD kiểm shared runtime/RID và đối chiếu đường dẫn từng DLL với asset của target `win-x64` trong `.deps.json`. DLL từ package được chấp nhận ở vị trí publish tương ứng. DLL không khai báo hoặc bản sao ở sai thư mục làm kiểm tra thất bại. Mặc định không truyền mode vẫn yêu cầu self-contained để giữ gate CI. License/notices cho Avalonia, grid, native libraries, font/PDF vẫn được giữ theo package thực tế.

## 3. Runtime native startup/shutdown

Với runtime sản phẩm, chạy apphost publish ngoài checkout bằng verifier. Verifier giữ lựa chọn shared runtime của máy, kiểm SHA nguồn/DLL, RID, mở/đóng/cancel và xác nhận bộ file cài không đổi.

```powershell
python tools/verify-runtime-smoke.py --package $package `
    --archive "$evidence/runtime-win-x64.tar.gz" --report "$evidence/native-smoke.json" `
    --rid win-x64 --commit $sha --deployment-mode framework-dependent
if ($LASTEXITCODE -ne 0) { throw 'Framework-dependent native smoke failed' }
```

`native-smoke.json` dùng scenario framework-dependent, có `verificationProfile=LaptopWinX64`, required runtime và runtime thực chạy, file count/bytes. Tên profile trong report là hợp đồng kiểm chứng đã chọn; đối chiếu thêm `publication.json` và publish command. Verifier từ chối `.NET` runtime bị đóng gói, file sót như `coreclr.dll`, `hostfxr.dll`, `hostpolicy.dll`, RID khác hoặc runtime receipt không khớp.

Với **spike**, không dùng runtime smoke ở trên vì receipt/application name khác. Sau notices, mở `GridLookupDock.Spike.exe --fixture sales --rows 100`, chạy các case editor cần thiết theo [prompt AD-00D](prompts/ad-00d-laptop-verification.vi.md), ghi rõ `framework-dependent`, hash DLL/exe và shared runtime thực chạy. Các probe/gate cũ đòi self-contained tiếp tục dùng artifact CI Default đúng SHA. Không ghi automated startup PASS cho spike từ lượt chạy runtime.

Startup/shutdown không chứng minh login, nghiệp vụ, IME hay DPI. Các test/scenario bị ảnh hưởng vẫn theo [test policy](../testing/test-policy.md). Khi không có GUI, ghi `NATIVE_NOT_RUN` và lý do.

## 4. Đo dung lượng và bàn giao

Số `bytes` là tổng độ dài file publish, không phải allocated disk size hay peak disk. Khi có tác vụ đo được giao, so cùng SHA, SDK, project, RID và notices; ưu tiên artifact Default đã có evidence phù hợp và output LaptopWinX64 mới. Chỉ tạo SCD mới trên laptop khi Owner yêu cầu rõ tác vụ so sánh đó. Ghi file count, tổng bytes, archive bytes và peak/free disk khi thực sự đo; thiếu baseline tương đương thì ghi NOT_MEASURED. Không publish thêm SCD mỗi vòng dev để điền bảng.

Local result ghi tested SHA, OS/CPU, profile/mode, SDK, required/actual runtime, commands, exit codes, suites và artifacts. `LOCAL VERIFIED` áp dụng đúng scenario đã chạy trên laptop; evidence synthetic của Python tools hoặc CI SCD không được đổi nhãn thành Windows FDD native evidence. Chưa chạy ghi `NOT_RUN`; chưa đo ghi `NOT_MEASURED`. B trial vẫn `NOT_REQUESTED` nếu Owner chưa yêu cầu riêng.

Default/self-contained candidate tiếp tục thuộc workflow CI hoặc tác vụ phân phối được giao riêng. Lỗi laptop không cho phép bỏ `PublishProfile`, đổi mode hay tạo SCD thay thế. Không dùng gói laptop làm đầu vào [AD-07A verifier](../../build/packaging/README.md).

## 5. Khi publication là Backend Host

Áp dụng [ma trận LaptopNative](laptop-native.md#2-ma-trận-lệnh-và-prerequisite) và provider VPS-DEV-01. Host cần profile **trong restore và publish**, lock laptop riêng, SDK ở thư mục Host và shared runtimes x64 `Microsoft.NETCore.App` cùng `Microsoft.AspNetCore.App` phù hợp runtimeconfig. Không sao chép lệnh restore profile-free của Client sang Host. SQL-free OpenAPI harness vẫn là build riêng, không phải Host publication/live SQL.
