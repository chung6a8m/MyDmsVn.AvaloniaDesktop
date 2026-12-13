# Build, đóng gói và release

## Profile cho laptop và CI

Theo [OWN-AD-03](../decisions/OWN-AD-03.md), Release publication cục bộ của runtime/spike dùng **LaptopWinX64**, `RuntimeIdentifier=win-x64`, `SelfContained=false`. Chạy theo [hướng dẫn laptop](laptop-release.md), gồm fresh output, locked restore, notices FDD và native smoke theo môi trường thực tế. Build/test thường ngày giữ các lệnh hiện có. [Router LaptopNative](laptop-native.md#5-lệnh-laptopnative) đi kèm guard và sidecar cho lượt kiểm chứng.

Các lệnh self-contained trong tài liệu này là **tham chiếu Default/CI và qualification phân phối riêng**; không phải lệnh Dev A mặc định trên laptop. Theo [OWN-AD-04](../decisions/OWN-AD-04.md), laptop dùng [LaptopNative](laptop-native.md), kể cả khi repo này điều phối Backend. Tác vụ SCD riêng trên laptop cần yêu cầu Owner rõ ràng, không tự bỏ profile để fallback. CI tiếp tục không chọn `PublishProfile` và giữ matrix/package format hiện hữu. Evidence laptop FDD không thay gate self-contained, upgrade hoặc native OS khác.

## Baseline hiện tại

AD-00A có corpus và harness contract độc lập. AD-00B có [spike](../../spikes/ad-00b/README.md) và các phép đo ban đầu. AD-00D dùng spike đó để kiểm chứng editor chứng từ Nested. AD-01A bổ sung shell sản phẩm và package smoke cho ba RID. Release ứng dụng thuộc increment sau.

Workflow `AD-00A contracts` chạy từ repository root. Cần Python 3.11+, Git và .NET SDK 10.0.405. Tạo thư mục `artifacts/tests` trước khi chạy xUnit.

```sh
python tools/verify_repository.py
python -m unittest discover -s tests/tooling -v
python tools/import-backend-contract.py --verify --lock backend-contract.lock.json --output contracts/backend
python tools/verify-route-inventory.py --source contracts/backend/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs --expected-count 57 --inventory contracts/captures/routes/native-route-inventory.json --lock backend-contract.lock.json
dotnet restore tests/MyDmsVn.Client.Contracts.Tests --locked-mode --configfile NuGet.config
dotnet run --no-restore --project tests/MyDmsVn.Client.Contracts.Tests -c Release -- -xml artifacts/tests/contracts.xml
python tools/verify-test-results.py artifacts/tests/contracts.xml --require-nonzero --allow-skipped 0
git diff --check
```

Lockfile của harness ghi version và content hash cho 16 package. Theo license expression của các gói đã restore, chín gói xUnit dùng Apache-2.0, bảy gói Microsoft dùng MIT. Các gói này phục vụ project test.

Xem [chính sách kiểm thử](../testing/test-policy.md) và [ma trận nghiệm thu](../testing/acceptance-matrix.md). A bao gồm binary artifacts khi scope triển khai đã có runtime; B chạy thử theo yêu cầu. Không có gate laptop định kỳ, người thứ hai bắt buộc hoặc yêu cầu triển khai khách hàng tự động.

## AD-00D — Chạy editor Nested và lookup inline

Chạy từ repository root. Các lệnh PowerShell này dùng SDK ghim và dữ liệu tổng hợp đi kèm spike. [Thiết kế và hành vi](../architecture/inline-product-lookup.md) · [Hồ sơ AD-00D](../evidence/ad-00d/README.md).

```powershell
$app = 'spikes/ad-00b/GridLookupDock.Spike/GridLookupDock.Spike.csproj'
$tests = 'spikes/ad-00b/GridLookupDock.Spike.Tests/GridLookupDock.Spike.Tests.csproj'
$evidence = New-Item -ItemType Directory -Force 'artifacts/ad-00d' |
    Select-Object -ExpandProperty FullName

dotnet --version
python tools/verify_repository.py
git diff --check
dotnet restore $tests --locked-mode --configfile NuGet.config
dotnet build $tests --configuration Release --no-restore
dotnet run --project $tests --configuration Release --no-build --no-restore -- -xml "$evidence/spike.xml"
python tools/verify-test-results.py "$evidence/spike.xml" --require-nonzero --allow-skipped 0
```

Kiểm tra exit code của từng lệnh trước khi dùng output cho bước sau. Chạy trong desktop session tương tác để mở UI. Thiết lập thư mục snapshot riêng nếu cần chụp trạng thái.

```powershell
$env:AD00D_SNAPSHOT_DIR = New-Item -ItemType Directory "$evidence/snapshots-$([guid]::NewGuid())" |
    Select-Object -ExpandProperty FullName
$env:AD00D_SNAPSHOT_DIR
dotnet run --project $app --configuration Release --no-build --no-restore -- --fixture sales --rows 100
Remove-Item Env:AD00D_SNAPSHOT_DIR
```

Khi cửa sổ đã mở, dùng một terminal PowerShell để lên lịch capture **trước khi đưa spike ra trước và bắt đầu ca**. Thay đường dẫn bên dưới bằng giá trị tuyệt đối vừa in. Ví dụ này ghi ba trạng thái cách nhau 15 giây. Dùng tên mới cho từng lần chạy.

```powershell
$snapshotDir = '<thư mục snapshots tuyệt đối vừa in>'
$firstCapture = (Get-Date).AddSeconds(15)
$firstCaptureUnixMs = ([DateTimeOffset]$firstCapture).ToUnixTimeMilliseconds()
$labels = 'g-ad-00d-03-query,g-ad-00d-03-highlight,g-ad-00d-03-commit'
$capture = Start-Job -ArgumentList $snapshotDir, $firstCaptureUnixMs, $labels -ScriptBlock {
    param($directory, $dueUnixMs, $sequence)
    foreach ($label in $sequence.Split(',')) {
        $remainingMs = $dueUnixMs - [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
        if ($remainingMs -gt 0) {
            Start-Sleep -Milliseconds $remainingMs
        }
        New-Item -ItemType File -Path (Join-Path $directory "$label.request") -ErrorAction Stop | Out-Null
        $dueUnixMs += 15000
    }
}
$firstCapture.ToString('HH:mm:ss')
$firstCapture.AddSeconds(15).ToString('HH:mm:ss')
$firstCapture.AddSeconds(30).ToString('HH:mm:ss')
```

Đưa spike ra trước và giữ nguyên foreground trong cả ca. Tạo query trước mốc một, chuyển highlight giữa mốc một và hai, rồi nhấn Enter giữa mốc hai và ba. Background job gửi các file `.request` nên có thể thao tác liên tục trong cùng cửa sổ. Điều chỉnh khoảng thời gian hoặc số mốc cho từng ca. Sau mốc cuối, trở lại terminal, chạy `Receive-Job -Job $capture -Wait -AutoRemoveJob` và kiểm tra file `.json` cùng tên đã xuất hiện. Có thể dùng harness gửi request mà không kích hoạt cửa sổ khác.

Đối chiếu capture với đúng document/LineId, thời điểm và trạng thái dự kiến. Phép kiểm focus cần `isActive=true` ở cửa sổ spike và `editor.focused=true` ở các mốc editor phải giữ focus. Mốc commit hoặc cancel có thể kết thúc editor theo case. Nếu terminal hoặc công cụ capture lấy foreground, chạy lại đoạn thao tác để có snapshot dùng được.

Mặc định là Nested, fixture Sales 100 dòng mỗi chứng từ và culture `vi-VN`. `--renderer nested` ghi rõ renderer bắt buộc. `--rows` nhận 1–10.000 dòng. Dùng `--fixture stress` để quan sát workload 40 cột và ghi số hàng/cột cùng scale thực.

Tham chiếu Default/CI: publish artifact spike self-contained trên Windows x64 như workflow. Lượt publication laptop mới dùng [LaptopWinX64](laptop-release.md).

```powershell
dotnet restore $app --locked-mode -p:SelfContained=true --configfile NuGet.config
dotnet publish $app --configuration Release --runtime win-x64 --self-contained true --no-restore -o "$evidence/package/win-x64"
```

Chạy executable từ thư mục publish hoặc artifact theo đúng SHA của PR. Với output self-contained, tính SHA-256 của `GridLookupDock.Spike.exe` và `Avalonia.Controls.DataGrid.dll` bằng `Get-FileHash -Algorithm SHA256`. Kiểm tra bản ghi của `G-AD-00D-01` theo [ca kiểm chứng](../evidence/ad-00d/cases.json). Cần snapshot thấy row/cell đã dựng, `surfaceCount=0`, `rowless=false`, `fallback=false` và hash DLL đang load khớp gói chính thức, hoặc `*.result.json` có `outcome=PASS` từ packaged native probe với `provenance.clientCommit` đúng SHA. Đối chiếu RID, package và hash của raw receipt đi kèm. Ghi identity package và artifact, môi trường và kết quả từng lớp. [Prompt kiểm chứng laptop Windows](prompts/ad-00d-laptop-verification.vi.md) hướng dẫn chọn source, chạy UI native và gắn evidence vào PR.

## AD-02A — Phiên HTTPS và API đọc

Mở **Kết nối** bằng `Ctrl+5`. Nhập tên hồ sơ cục bộ, HTTPS origin của backend Development và tài khoản thử. Màn hình hiển thị tài khoản server xác nhận, quyền đọc server trả về và trang sản phẩm để thử tìm kiếm, phân trang và hủy đọc.

Chạy cùng repository validator, AD-00A và runtime gate AD-01A. Runtime CI chạy thêm suite sau trên từng RID của matrix.

```powershell
$e = 'artifacts/ad-02a'
New-Item -ItemType Directory -Force $e | Out-Null
dotnet restore MyDmsVn.AvaloniaDesktop.slnx --locked-mode --configfile NuGet.config
dotnet build MyDmsVn.AvaloniaDesktop.slnx -c Release --no-restore
dotnet run --project tests/MyDmsVn.Client.Api.Tests -c Release --no-build --no-restore -- -xml "$e/session-api.xml"
python tools/verify-test-results.py "$e/session-api.xml" --require-nonzero --allow-skipped 0
```

Test transport dùng handler kiểm soát được để ép race và lỗi, đồng thời dùng fixtures nguyên bản để đối chiếu JSON. Với gate HTTPS/SQL, dùng artifact backend đúng pin, TLS tin cậy và database thử riêng đã provision dữ liệu tổng hợp. Ghi chính xác thao tác đã chạy, hash artifact, schema và kết quả trong [hồ sơ AD-02A](../evidence/ad-02a/README.md).

## AD-02B — Durable draft và recovery

Chạy baseline AD-00A, Runtime AD-01A và Session AD-02A. Locked restore/build dùng chung solution. Chạy thêm Core recovery; các ca SQLite fault, migration và process fence nằm trong suite Platform. Runtime CI lưu xUnit counts và package smoke cho win-x64, linux-x64 và osx-arm64.

```powershell
$e = 'artifacts/ad-02b'
New-Item -ItemType Directory -Force $e | Out-Null
dotnet run --project tests/MyDmsVn.Client.Core.Tests -c Release --no-build --no-restore -- -xml "$e/recovery.xml"
python tools/verify-test-results.py "$e/recovery.xml" --require-nonzero --allow-skipped 0
```

Với HTTPS/SQL, dùng hai tiến trình probe khi có Host Development đúng pin và fixture SQL tổng hợp. Đối chiếu số write và stock ledger bằng oracle riêng. [Probe](../../tools/ad-02b-live/README.md) · [Hồ sơ](../evidence/ad-02b/README.md).

## AD-03A — Product Catalog

Chạy các gate AD-00A, AD-01A, AD-02A và AD-02B ở trên. Các suite API, Core và Avalonia Headless chạy chung trong runtime CI. Chạy thêm [probe HTTPS/SQL](../../tools/ad-03a-live/README.md) với backend Development đúng pin, chứng thư tin cậy, journal thử và dữ liệu SQL tổng hợp. Ghi kết quả độc lập theo từng lớp vào [hồ sơ AD-03A](../evidence/ad-03a/README.md).

1. Mở **Kết nối** (`Ctrl+5`), đăng nhập, rồi mở **Sản phẩm** (`Ctrl+6`). Tìm theo mã hoặc tên, chuyển trang rồi mở sản phẩm để xem chi tiết.
2. Tạo mới, sửa hoặc đổi trạng thái hoạt động với tài khoản có quyền. Tính năng ghi yêu cầu Master Write, kind tương ứng và Catalog rowversion. Editor giữ rowversion nhận được khi mở.
3. Khi có xung đột, chọn **Đọc dữ liệu hiện tại để đối chiếu**. So sánh với yêu cầu đã gửi, chọn **Bắt đầu sửa từ dữ liệu máy chủ**, nhập lại thay đổi muốn áp dụng rồi lưu.
4. Nếu mất xác nhận sau khi gửi, chọn **Kiểm tra thao tác chờ đối soát** trong **Sản phẩm**. Kết quả xác nhận ghi được đọc lại theo đúng sản phẩm. Nếu máy chủ xác nhận chưa thực hiện, đọc quyết định và chọn **Xác nhận đã xem quyết định** trước khi chuẩn bị yêu cầu mới. Bản ghi chưa giải quyết tiếp tục khóa thao tác ghi ở cùng HTTPS origin.

Thay đổi trong editor sản phẩm nằm trong bộ nhớ của ứng dụng. Sau khi phiên gián đoạn, mở lại **Sản phẩm** bằng đúng hồ sơ và tài khoản để tiếp tục. Khi chủ động đăng xuất hoặc thoát ứng dụng, xác nhận nếu có nội dung chưa lưu cần bỏ. Khi cần đối soát sau khởi động lại, đăng nhập đúng địa chỉ và tài khoản đã gửi.

## AD-03B — Khách hàng, Kho và Nhân viên

Chạy validator và các gate AD-00A, AD-01A, AD-02A, AD-02B. Chạy [probe AD-03B](../../tools/ad-03b-live/README.md) qua HTTPS với backend Development đúng pin và SQL tổng hợp. Khi thay đổi đường ghi dùng chung với Product, chạy thêm probe AD-03A. Ghi commit, môi trường, số ca và giới hạn theo [hồ sơ AD-03B](../evidence/ad-03b/README.md).

1. Đăng nhập ở **Kết nối** rồi mở **Danh mục** (`Ctrl+7`). Chọn **Khách hàng**, **Kho** hoặc **Nhân viên**. Tìm theo mã hoặc tên và chọn **Gồm mục ngừng sử dụng** khi cần.
2. Mở chi tiết để xem dữ liệu. Dùng **Tạo mới**, **Lưu** hoặc đổi trạng thái khi loại thao tác và quyền hiện tại cho phép. Với Nhân viên, ID tài khoản là số nguyên dương hoặc để trống.
3. Khi có xung đột, xem yêu cầu vừa gửi cùng mục **Dữ liệu máy chủ**. Chọn **Bắt đầu sửa từ dữ liệu máy chủ** và nhập thay đổi muốn lưu. Khi cần tra tham chiếu trong bản nháp, dùng **Tra ID đã lưu** để xác định ID còn hoạt động, inactive, không tồn tại hoặc chưa đọc được.
4. Khi thiếu xác nhận, quay lại đúng tài khoản và danh mục để **Kiểm tra thao tác chờ đối soát**. Với xác nhận chưa thực hiện, xem quyết định và chọn **Xác nhận đã xem quyết định**. Trước lần ghi mới, kiểm tra lại dữ liệu hiện tại. Nhật ký chặn các lần ghi mới trên cùng HTTPS origin khi còn thao tác chưa giải quyết.

## AD-04A — Sales draft

Chạy validator, whitespace và các gate AD-00A, AD-01A, AD-02A, AD-02B. Sales Core/API và Headless nằm trong suite runtime. Chạy [probe AD-04A](../../tools/ad-04a-live/README.md) với Host Development đúng pin, HTTPS tin cậy, journal thử và oracle SQL riêng. Ghi kết quả từng lớp bằng chứng trong [hồ sơ AD-04A](../evidence/ad-04a/README.md).

1. Đăng nhập trong **Kết nối**, mở **Bán hàng**, tìm và chuyển trang theo danh sách máy chủ. Chọn **Lập phiếu bán** hoặc mở phiếu có sẵn. Phiếu đã ghi sổ mở chỉ đọc.
2. Chọn ngày, tìm khách hàng/kho/nhân viên và chọn kết quả. Thêm dòng rồi gõ mã hoặc tên trong ô sản phẩm. Dùng phím mũi tên và Enter/Tab hoặc bấm kết quả để chọn. Dùng Escape để hủy lượt chọn. Có thể nhập nhiều dòng cùng sản phẩm, đánh dấu Gift hoặc đổi thứ tự. Tổng dự tính lấy từ nội dung đang nhập; tổng máy chủ lấy từ kết quả máy chủ.
3. **Lưu nháp cục bộ** giữ nội dung và số đang nhập trên máy này. Khi đóng tab, ứng dụng lưu nháp chưa lưu hoặc đề nghị xác nhận bỏ nội dung nếu lưu thất bại. Chọn **Tải nháp cục bộ** rồi **Mở nháp cục bộ**. Khi mất mạng trong phiên đã được xác nhận, có thể tiếp tục lưu và mở nháp. Sau khi khởi động lại, dùng đúng hồ sơ và tài khoản để truy cập nháp.
4. **Lưu nháp máy chủ** gửi một yêu cầu có chủ đích. Nếu phiên bản gốc đã cũ, chọn **Mở lại bản máy chủ**, đọc cảnh báo về nội dung trong tab và bắt đầu sửa từ phiên bản vừa đọc. Nếu yêu cầu đang chờ, dùng **Đối soát yêu cầu** trong nháp tương ứng. Với quyết định xác nhận chưa thực hiện, đọc quyết định rồi chọn **Xác nhận đã xem quyết định**. Với phiếu có ID máy chủ, mở lại bản máy chủ trước lần lưu mới.
5. Với native package, kiểm tra keyboard và chuột trong grid, nhập decimal theo culture, caret và IME trên môi trường thực sự chạy. Ghi riêng với smoke startup/shutdown và Headless.

## AD-04B — Sales Post và recovery

Chạy validator, whitespace (working tree, index và diff từ base), các gate AD-00A, AD-01A, AD-02A, AD-02B và Headless hồi quy Nested AD-00D. Chạy bộ test Core, API, Platform và Desktop ở cấu hình Release từ solution đã locked restore. Xác nhận báo cáo xUnit có test thực thi và zero skip theo lệnh trong từng gate. Dùng packaged startup/shutdown để kiểm bản publish trên RID thực tế.

Kiểm thử Platform dừng tiến trình quanh commit giao dịch ghép của nháp và journal, rồi mở lại cả hai tệp. Headless kiểm zero POST khi hủy và mở lại bản Posted đã lưu khi WEB5 không còn trả receipt.

Chạy [probe AD-04B](../../tools/ad-04b-live/README.md) trên HTTPS Development từ backend pin, SQL fixture tổng hợp riêng và oracle SQL chỉ đọc. Giữ cùng journal giữa các tiến trình kiểm mất ACK và phục hồi. So sánh journal, trạng thái phiếu và tác động stock/valuation trước và sau đối soát. Ghi độc lập các ca chặn trước dispatch, timeout/cancel, quyền, concurrency và kết quả hết hạn theo lớp bằng chứng thực tế. [Hồ sơ AD-04B](../evidence/ad-04b/README.md).

### Ghi sổ và đối soát phiếu bán

1. Mở **Bán hàng**, lưu phiếu lên máy chủ và hoàn tất mọi ô đang sửa. Mở bản nháp máy chủ mới nhất nếu có xung đột. Chọn **Ghi sổ**, kiểm tra phiếu trong hộp xác nhận rồi chọn **Ghi sổ phiếu bán**. Phiên hiện tại phải có quyền đọc và ghi sổ phiếu.
2. Sau khi máy chủ xác nhận ghi sổ, phiếu chuyển sang chỉ đọc. Nếu chi tiết chưa tải được, chọn **Mở lại bản máy chủ** để xem dữ liệu với quyền hiện tại. Tổng dự tính ở đầu vào chỉ hỗ trợ soạn nháp. Tồn kho và giá vốn do máy chủ quyết định.
3. Nếu mất kết nối, hết phiên, hoặc thấy lỗi sau khi gửi, dùng cùng hồ sơ kết nối và tài khoản, mở phiếu hoặc nháp cục bộ tương ứng, rồi chọn **Đối soát yêu cầu**. Ghi lại mã lỗi và mã yêu cầu để hỗ trợ tra cứu. Kết quả chưa có, hết hạn hoặc không thể đọc vẫn giữ yêu cầu chờ. Có thể đọc dữ liệu và lưu nháp cục bộ ở các phiếu khác.
4. Với chứng nhận máy chủ cho biết yêu cầu chưa thực hiện, đọc quyết định và chọn **Xác nhận đã xem quyết định**. Ứng dụng kiểm tra lại quyền, bản máy chủ và chứng nhận. Sau khi kết thúc yêu cầu cũ, mở lại bản máy chủ, kiểm tra nội dung và chủ động xác nhận ghi sổ mới nếu phiếu còn ở trạng thái nháp.
5. Nếu thấy lỗi nghiệp vụ tồn kho, giữ mã lỗi máy chủ và đối soát yêu cầu đã gửi. Người vận hành kiểm tra dữ liệu kho trên máy chủ theo quyền hiện tại. Xử lý hỗ trợ theo Owner nếu kết quả vẫn chưa xác định.

## AD-05A — Goods Receipt

Chạy validator, whitespace, AD-00A, AD-00D Headless, AD-01A và AD-02A/02B. Chạy Core, API, Platform và Desktop Headless trong solution Release đã locked restore. Kiểm zero skip và số test thực chạy. Package smoke ghi riêng theo RID.

1. Đăng nhập đúng hồ sơ trong **Kết nối**, mở **Nhập hàng** rồi tải danh sách. Chuyển trang offset hoặc tìm theo số phiếu. Mở phiếu đã ghi sổ để xem chi tiết chỉ đọc.
2. Lập nháp, chọn kho và nhân viên, chọn sản phẩm ngay trong ô và nhập số lượng cùng đơn giá vốn. Phiếu nhập chỉ chấp nhận một dòng cho mỗi sản phẩm. Nháp cục bộ giữ nội dung theo hồ sơ và tài khoản, kể cả khi mất mạng trong phiên đang có.
3. Lưu nháp máy chủ và xác nhận riêng khi ghi sổ. Khi rowversion đã cũ, kiểm tra lại bản máy chủ trước khi sửa tiếp. Xem thay đổi tồn kho và giá trị từ máy chủ.
4. Khi mất xác nhận, dùng đúng hồ sơ và tài khoản, mở nháp tương ứng rồi chọn đối soát. Kết quả chưa xác định giữ slot ghi của origin. Chứng nhận chưa thực hiện cần người dùng xác nhận sau khi kiểm tra baseline hiện tại. Với phiếu đã có ID máy chủ, mở lại bản máy chủ trong editor rồi chủ động thực hiện lần ghi mới. Yêu cầu này được giữ trong nháp qua lần mở kế tiếp.

Chạy [probe AD-05A](../../tools/ad-05a-live/README.md) trên backend Development đúng pin và SQL fixture tổng hợp. Đối chiếu ba operation của phiếu, một dòng stock và một dòng valuation từ SQL. Ghi riêng kết quả native và [hồ sơ](../evidence/ad-05a/README.md).

## AD-05B — Inventory

Chạy gate [AD-00A](#baseline-hiện-tại), [runtime](#ad-01a--runtime-shell) và Nested Headless theo AD-00D. Gate runtime chạy cả API và Headless trong CI. Test Inventory xác nhận filter/offset, quyền riêng theo route, ngày nghiệp vụ UTC+07:00, hủy truy vấn, đổi phiên và tải lại sau khi quay về từ tab chứng từ.

Chạy [probe AD-05B](../../tools/ad-05b-live/README.md) qua HTTPS đúng backend pin với fixture SQL Development cô lập. Đối chiếu SQL trước/sau Post tổng hợp, hai trang liền nhau, trang rỗng, kích thước trang tối đa và quyền chỉ đọc thẻ kho. Ghi nguồn, lệnh, đếm case và hash trong [hồ sơ AD-05B](../evidence/ad-05b/README.md), riêng với package smoke và CI.

## AD-08 — Security administration

Chạy validator, AD-00A, AD-01A và các suite API/Core của AD-02A/AD-02B trên cùng candidate. Suite API kiểm tra 12 kind, numeric revision, import preview và resolution. Suite Core kiểm tra admission, khóa theo origin và xác nhận kết quả. Suite Headless kiểm tra hành vi của trang Security.

Probe HTTPS/SQL dùng backend Development đúng pin, schema18, TLS tin cậy và các actor tổng hợp với quyền giới hạn. Xem [hồ sơ AD-08](../evidence/ad-08/README.md) để đối chiếu quyền và kết quả theo SHA. GUI Security native là lớp kiểm chứng riêng.

## AD-01A — Runtime shell

Chạy từ repository root với SDK trong `global.json`. Shell khởi động ở Workspace. `Ctrl+1` và `Ctrl+2` mở Workspace và Cài đặt. Theme chọn Theo hệ thống, Sáng hoặc Tối cho phiên đang chạy. Các thao tác shell dùng giao diện tiếng Việt.

```powershell
$app = 'src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj'
$e = 'artifacts/ad-01a'
New-Item -ItemType Directory -Force $e | Out-Null
python tools/verify-runtime-boundaries.py
dotnet restore MyDmsVn.AvaloniaDesktop.slnx --locked-mode --configfile NuGet.config
dotnet build MyDmsVn.AvaloniaDesktop.slnx -c Release --no-restore
dotnet run --project tests/MyDmsVn.Client.Platform.Tests -c Release --no-build --no-restore -- -xml "$e/platform.xml"
dotnet run --project tests/MyDmsVn.AvaloniaDesktop.Tests -c Release --no-build --no-restore -- -xml "$e/shell.xml"
python tools/verify-test-results.py "$e/platform.xml" --require-nonzero --allow-skipped 0
python tools/verify-test-results.py "$e/shell.xml" --require-nonzero --allow-skipped 0
dotnet run --project $app -c Release --no-build --no-restore
```

Dùng checkout sạch và desktop session tương tác cho packaged smoke. Ví dụ Default/CI Windows x64 dưới đây publish runtime self-contained rồi chạy bản sao ngoài checkout. Lượt publication laptop dùng [LaptopWinX64 và mode FDD](laptop-release.md). Verifier dùng vùng dữ liệu tạm, đợi ứng dụng đóng và đối chiếu revision, RID, runtime và SHA-256 DLL đang load.

```powershell
dotnet restore $app --locked-mode -p:SelfContained=true --configfile NuGet.config
dotnet publish $app -c Release --runtime win-x64 --self-contained true --no-restore -o "$e/package"
python spikes/ad-00b/package-notices.py "$e/package" --project $app
python tools/verify-runtime-smoke.py --package "$e/package" --archive "$e/runtime-win-x64.tar.gz" --report "$e/native-smoke.json" --rid win-x64 --commit (git rev-parse HEAD)
```

CI chạy thêm Linux x64 với X11/Xvfb và macOS arm64. Artifact smoke phân biệt publish và chạy startup/shutdown, có hash và receipt. [Workflow AD-01A](../../.github/workflows/ad-01a-runtime.yml) · [Hồ sơ AD-01A](../evidence/ad-01a/README.md).

## AD-01B — Document workspace

Trong Không gian làm việc, mở **Chứng từ mẫu A** và **Chứng từ mẫu B** để soạn hai ghi chú độc lập. Chọn lại chứng từ đang mở sẽ kích hoạt editor hiện có. **Tách cửa sổ** mở editor trong cửa sổ riêng. **Đưa về thanh tab** hoặc đóng khung cửa sổ riêng sẽ đưa editor về cửa sổ chính cùng nội dung đang nhập.

- `Ctrl+1` và `Ctrl+2` mở Không gian làm việc và Cài đặt. `Ctrl+3` và `Ctrl+4` mở chứng từ mẫu A và B.
- `Ctrl+Tab` chuyển tab trong cửa sổ chính. `Ctrl+Shift+PageUp/PageDown` đổi vị trí tab chứng từ đang chọn. `Ctrl+W` yêu cầu đóng chứng từ đang chọn.
- Khi tab hoặc ứng dụng có nội dung chưa lưu, **Tiếp tục nhập** giữ các editor đang mở. Chọn **Bỏ nội dung** để xác nhận đóng. `Esc` hủy hộp thoại.
- Lần mở kế tiếp khôi phục thứ tự và tab được chọn trong cửa sổ chính, các chứng từ mẫu đã tách, và vị trí/kích thước cửa sổ chính. Vị trí cửa sổ tách được Dock đặt lại. Layout schema v1 nằm ở `workspace-layout.json` trong thư mục settings của người dùng. Tệp thiếu hoặc lỗi dùng bố cục mặc định. Nội dung mẫu chỉ sống trong phiên. Lưu nháp bền vững thuộc AD-02B.

Chạy toàn bộ gate AD-01A ở trên và `python tools/verify-runtime-boundaries.py`. Runner runtime bao gồm các ca workspace, layout store và geometry. Khi kiểm tra native, thử tách/đưa về tab, hủy đóng bằng bàn phím, khởi động lại, và quan sát nhãn tab ở giao diện Sáng. Ghi OS/kiến trúc/DPI thực tế cùng các màn hình thử trong [hồ sơ AD-01B](../evidence/ad-01b/README.md).

## Toolchain được duyệt

| Hạng mục | Baseline | Cách áp dụng |
| --- | --- | --- |
| Target framework | `net10.0` | Giữ đồng nhất các project; không kéo net48 desktop library vào runtime |
| SDK | `10.0.405` | `global.json` ở root là nguồn chọn SDK; CI đọc cùng file |
| IDE | VS 2026 >= 18.0 hoặc VS Code + SDK | VS 2022 dùng cho project cũ, không là baseline IDE của .NET 10 |
| UI | Avalonia `12.2.0`, Fluent Compact chính thức | Fluent 2 chưa là theme baseline; không thêm UI framework khác |
| MVVM / docking | CommunityToolkit.Mvvm `8.4.2`, Dock `12.2.0` | Lifecycle/document state phải được kiểm thử |
| Grid | Official NuGet `ProDataGrid [12.2.0]`, Nested | Phiên bản và renderer dùng cho editor chứng từ theo [OWN-AD-02](../decisions/OWN-AD-02.md) |
| Tests | xUnit v3, Avalonia.Headless.XUnit `12.2.0` | Pin runner và xUnit v3 tương thích, tối thiểu dependency core `3.2.2` |
| Local draft | Microsoft.Data.Sqlite, version pin khi triển khai | Không mặc định encrypted; pending identity riêng với draft body |

Kiểm tra SDK được chọn từ repository root bằng các lệnh chỉ đọc sau; chúng không chứng minh ứng dụng build được:

```sh
dotnet --info
dotnet --version
git status --short
```

Thiếu SDK thì cài đúng version qua phương thức phù hợp môi trường được phép; không tự sửa pin để dùng SDK tình cờ có sẵn. Thay pin là thay đổi được review cùng restore, compatibility và evidence. Microsoft ghi nhận [VS 2026 18.0+ cho .NET 10](https://learn.microsoft.com/en-us/dotnet/core/install/windows).

## Restore và dependency reproducibility

AD-00A/01A tạo project khi đến scope; giữ 5 ranh giới: Desktop, Client.Core, Client.Api, Client.LocalStorage và Client.Platform. Không dựng sibling backend checkout, reference Server assembly hoặc yêu cầu SQL Server client để build desktop.

Pin package version; commit `packages.lock.json` được sinh từ restore thật. CI dùng locked restore sau khi lock tồn tại. Không gitignore lockfiles hoặc dùng wildcard version. `NuGet.config` chỉ chứa source/config công khai; credentials thuộc secret store của môi trường chạy.

Metadata backend gồm commit và hash file trong `backend-contract.lock.json`. Frozen `contracts/backend/**` giữ nguyên bytes; không BOM/CRLF-reformat corpus. Client đọc từ fixture được duyệt, không tải latest contract khi khởi động hoặc build.

Các đường dẫn ứng dụng và solution dưới đây là đề xuất cho runtime.

## Lệnh tương lai: chỉ chạy sau khi có project

Các ví dụ sau không phải hướng dẫn chạy thành công ở baseline tài liệu. AD-01A phải xác nhận đường dẫn, runner, lock và ghi lệnh thực tế trong evidence:

```sh
# FUTURE: project và packages.lock.json phải đã tồn tại.
dotnet restore src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj --locked-mode
dotnet build src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj -c Release --no-restore

# FUTURE: ví dụ VSTest với xUnit v3 adapter; project/runner phải đã tồn tại.
dotnet restore tests/MyDmsVn.Client.Core.Tests/MyDmsVn.Client.Core.Tests.csproj --locked-mode
dotnet test tests/MyDmsVn.Client.Core.Tests/MyDmsVn.Client.Core.Tests.csproj -c Release --no-restore
```

Command thành công chỉ là một phần evidence: kiểm tra discovery không rỗng, test được chọn có chạy, actual skips và report theo runner. Không copy tùy chọn report của VSTest sang Microsoft.Testing.Platform mà chưa xác minh.

Local loop thường xuyên: restore khi dependency thay đổi, build project bị ảnh hưởng, focused tests và chạy ứng dụng trên OS đang phát triển. Không publish mọi RID sau mỗi sửa code. Chạy full matrix khi cần kiểm chứng ranh giới platform/package hoặc tạo candidate artifact.

## Ma trận build và native tối thiểu

| OS candidate | RID đầu tiên | Build/package | Kiểm chứng native riêng |
| --- | --- | --- | --- |
| Windows x64 | `win-x64` | Restore/build/test và self-contained publish | Launch, keyring, IME, DPI/focus/dock, file dialogs, print; install/signing khi có installer |
| Linux x64 glibc | `linux-x64` | Restore/build/test, dependencies và self-contained publish | Distro/session thực, fonts/keyring, X11; XWayland/native Wayland phải ghi riêng và chỉ claim khi chạy |
| macOS Apple Silicon | `osx-arm64` | Restore/build/test và `.app` packaging phù hợp | arm64 native launch, keychain, IME/menu/focus, scaling, file/print dialogs; signing/notarization theo scope |

Đưa cả ba RID vào kế hoạch CI từ đầu; không có runner thì nêu thiếu hụt và giữ gate tương ứng chưa đạt. Cross-publish không chứng minh target OS hoạt động. Native checks bắt đầu AD-00B/01A/01B; AD-07B tổng hợp, không đợi cuối dự án mới tìm lỗi platform.

Ghi OS version/build, SDK, architecture, native libraries, desktop backend và physical/VM trong record. Không suy support Windows ARM64, macOS x64 hoặc Linux musl từ ba RID trên. [Avalonia platform support](https://docs.avaloniaui.net/docs/supported-platforms) là đầu vào chọn môi trường, không chứng nhận app.

## Packaging sớm và pipeline tương lai

AD-01A tạo launchable artifact sớm theo từng RID để kiểm chứng native dependencies, fonts, paths và mở app ngoài checkout. AD-01B thêm restore workspace; AD-02B thêm persistence/recovery. Packaging smoke giai đoạn đầu có thể là thư mục/zip self-contained, chưa cần tự động cập nhật.

Ví dụ publish **tương lai**, chỉ sau khi có project, restore graph và runtime assets đúng RID:

```sh
# FUTURE: ví dụ một RID; chạy trên job/máy phù hợp khi cần artifact.
dotnet restore src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj -r win-x64 --locked-mode -p:SelfContained=true -p:PublishTrimmed=false -p:PublishAot=false
dotnet publish src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj -c Release -r win-x64 --self-contained true --no-restore -p:PublishTrimmed=false -p:PublishAot=false -o artifacts/publish/win-x64
```

Không bật trimming/AOT ở baseline. AD-09 mới đánh giá bằng đo thực tế và regression contract/native/package. Cấu hình self-contained phải được kiểm tra trên máy không dựa vào runtime dev đã cài sẵn; manifest ghi rõ runtime thực trong artifact.

| Gate tương lai | Khi bắt đầu | Nội dung |
| --- | --- | --- |
| Docs/config | Bootstrap hiện tại | Chỉ các kiểm tra validator thật sự thực hiện |
| Restore/build/unit/contract | AD-00A/01A khi project tồn tại | Locked restore, dependency boundary, non-empty discovery và report |
| Headless | AD-00B spike / AD-01A runtime | UI fixture và scenario ảnh hưởng; không đính nhãn native |
| HTTPS + SQL integration | AD-02A/02B trở đi | Backend artifact được pin, synthetic fixture, fault/recovery theo scope |
| Package smoke và native | Từ AD-01A, input spike có thể sớm hơn | Exact RID artifact, launch ngoài checkout, checklist/automation thực |
| Upgrade/distribution | AD-07A | Schema/protocol compatibility, install, signatures và notices |

Workflow headless, integration và native có tên/report tách biệt để review thấy phần đã chạy. Platform job không được skip âm thầm rồi quảng bá support. Có thể chạy gate tốn tài nguyên theo path/scope hoặc yêu cầu release; phải nêu điều kiện kích hoạt và phần chưa kiểm chứng.

## Disk budget và giữ artifact

Trước matrix publish, đo dung lượng trống và các đỉnh restore/build/publish/archive từ lần chạy tương đương. Budget cần chứa output đang build, bản trước phục vụ upgrade và khoảng dự phòng theo số liệu; ghi `chưa đo` khi chưa có baseline. Không bịa một con số disk tối thiểu bảo đảm mọi máy.

- Giữ NuGet cache dùng lại được; chọn một RID trong local loop. Matrix CI có thể tách job theo OS/RID và cache khóa theo SDK/lockfiles.
- Tránh publish lặp vào nhiều thư mục không version. Dùng `artifacts/<commit>/<rid>/` hoặc cấu trúc tương đương có nguồn gốc rõ.
- Chỉ dọn `bin/`, `obj/`, artifacts/test outputs đã xác định không cần; không xóa draft, pending journal, keyring, source, lockfiles hoặc artifact đang được viện dẫn.
- Thiếu đĩa thì dừng publish có giải thích, giữ evidence và nguồn có thể tái tạo; không dọn global cache hoặc dữ liệu người dùng một cách âm thầm.
- CI phải đặt retention rõ ràng. PR artifacts ngắn hạn theo cấu hình repository; release/candidate được dùng để B hoặc đối chiếu upgrade cần được giữ cùng hash/evidence đến khi có quyết định thay thế.
- Trước artifact hết hạn, chuyển evidence đang được trích dẫn sang nơi bền vững được phép. Link tới artifact đã bị xóa không đủ để đóng scenario.

Không upload mọi `bin/obj` hoặc cache vào release. Package chỉ chứa runtime cần thiết, assets/notices và manifest; log test đã redaction là artifact riêng. Không đóng gói dữ liệu synthetic seed như dữ liệu vận hành hoặc bundling database/token/certificate riêng tư.

## Version, manifest và phát hành

Mỗi candidate cần version, full client SHA, RID, SHA256, SDK/runtime, package lock hash và backend contract pin. Ghi backend artifact đã integration-test, scope OS/session đã chạy, known limits và đường dẫn evidence.

Tạo artifact và kiểm tra trước khi thao tác phát hành được yêu cầu. Publication chỉ trong phạm vi ủy quyền của task; bootstrap này không phát hành app, mua license, thay backend hoặc bật feature server. Public repository không tự quyết định license của mã nguồn dự án.

Trước phân phối, lập inventory direct/transitive dependencies, native binaries, fonts/icons và third-party notices từ version thật. Ghi license cùng URL/commit/package hash, nghĩa vụ phân phối và quyết định sử dụng. Thiếu quyết định thì giữ candidate nội bộ đúng phạm vi, không ghi “mọi thư viện đều MIT”.

Hướng dẫn C/D phải nói cách tải đúng RID, kiểm checksum, cài/mở app, cấu hình HTTPS origin, vị trí dữ liệu, backup và xử lý PendingUnknown. Không đưa secrets vào README, command history hoặc release manifest. B chỉ chạy các scenario được yêu cầu trên artifact đã chỉ định, chưa yêu cầu là `NOT_REQUESTED`.

## Upgrade, rollback và updater

Draft, pending metadata, settings và layout nằm ngoài install directory và có schema/version riêng. Installer/uninstaller không tự xóa dữ liệu người dùng. Backup phải giữ tính nhất quán SQLite; không tùy ý copy một file đang có WAL hoạt động rồi coi đó là snapshot hợp lệ.

AD-02B chuẩn bị fixture schema/protocol; AD-07A thử upgrade trên snapshot phiên bản cũ có raw text, draft, layout và unresolved pending. Kiểm tra migration thành công, thất bại, process kill, thiếu đĩa, downgrade được hỗ trợ hoặc bị chặn có giải thích. Giữ bản gốc để phục hồi; không mở write khi không đọc được metadata cũ.

Snapshot phải ghi version tạo, source SHA, schema, pending protocol và hash; dùng synthetic dữ liệu. Không chạy migration destructive trên snapshot gốc. Giữ pending readback protocol cũ xuyên upgrade và xác nhận exact identity vẫn được giải quyết đúng trước khi dọn compatibility code.

Velopack là candidate tùy chọn ở AD-07A, chưa là dependency hoặc cam kết auto-update. Nếu chọn, pin version/tool, kiểm license, OS packaging/signing và thử upgrade artifact thật. [Tài liệu Velopack](https://docs.velopack.io/) mô tả packaging/update; tính an toàn với pending của dự án phải do test dự án chứng minh.

Không activation/restart bằng updater khi có unresolved write cho đến khi compatibility với protocol/storage đã được chứng minh và có đường xử lý an toàn. Tải package không được dẫn tới auto resend. Nếu chưa chứng minh, giữ update ở trạng thái chờ, bảo toàn draft/pending và cho người dùng xử lý recovery.

## AD-06 — In và xuất PDF

Chạy gate AD-00A và runtime AD-01A, gồm API, Core, Platform, Avalonia Headless và package smoke. Platform runner có ca PDF, tệp đích đổi giữa chọn và lưu, hủy và viewer không khả dụng. Bộ render tổng hợp và checklist native nằm trong [hồ sơ AD-06](../evidence/ad-06/README.md).

### Kiểm chứng PDF và in native

Trên từng OS mục tiêu, đăng nhập fixture tổng hợp, chọn lần lượt phiếu bán và phiếu nhập, đổi khổ A4/A5 và chiều giấy, lưu rồi mở lại PDF. Kiểm hủy picker và lỗi vị trí ghi. Mở PDF để in qua viewer mặc định. Kiểm thiếu viewer, thiếu máy in, mở và hủy hộp thoại in. Khi có máy in thử nghiệm, ghi tên driver, khổ, hướng, lề và ngắt trang quan sát trên giấy. Dùng đúng mẫu tổng hợp, không đưa chứng từ thật vào hồ sơ.


## In, PDF và license candidate

AD-06 bắt đầu bằng tạo/mở PDF qua viewer OS phù hợp. Canonical PDF do server sinh là deliverable backend **mới**, chưa có trong baseline; cần contract và quyết định riêng trước khi desktop dựa vào nó. Quyền in lại historical snapshot và nguồn dữ liệu của bản in cần chốt rõ, không render lại dữ liệu hiện tại rồi gọi đó là chứng từ lịch sử.

| Candidate | Việc phải chốt trước khi chọn |
| --- | --- |
| QuestPDF | Pin release, kiểm điều kiện license của đúng release và chủ thể sử dụng; không mặc định Community miễn phí |
| PDFsharp/MigraDoc | Pin package/commit và đọc LICENSE tại pin; tài liệu chính thức ngày 2026-12-01 ghi AGPL/commercial cho dòng 6.5.0+ và 7.0.0 Preview 2+, không suy mọi version là MIT |
| ProPdfViewer / Avalonia PdfViewer | [Pro/Enterprise license](https://docs.avaloniaui.net/controls/data-display/pdfviewer/) và version; [native print Windows/macOS, Linux cần service riêng](https://docs.avaloniaui.net/controls/data-display/pdfviewer/printing-and-sharing) được kiểm chứng |
| OS PDF viewer | Viewer/runtime availability, đường dẫn file, lifetime/temp cleanup và thao tác mở/in trên OS thật |

Nguồn license: [QuestPDF Community terms](https://www.questpdf.com/license/community.html), [PDFsharp license theo dòng phiên bản](https://docs.pdfsharp.net/General/License/License.html) và [LICENSE nguồn để tra cứu](https://github.com/empira/PDFsharp/blob/master/LICENSE). Link hiện hành dùng để tìm candidate, không thay license record bất biến của version sẽ phân phối.

PDF QA phải kiểm font tiếng Việt/embedding license, Unicode, số dài, dữ liệu nhiều trang, A4/A5, portrait/landscape, minimum margins và page breaks. Native print QA ghi printer/driver/OS và giấy thật; PDF byte tồn tại hoặc viewer screenshot không chứng minh driver in đúng.

## Điều kiện báo hoàn thành

Kết luận build chỉ áp dụng source/config được chạy; kết luận package áp dụng artifact/RID đã kiểm; kết luận OS/thiết bị áp dụng môi trường native đã ghi. Test evidence phải có actual discovery/skips, không empty suite. Giới hạn còn lại phải xuất hiện trong release notes và roadmap, không bị giấu bởi một badge CI xanh.

Bootstrap tài liệu chỉ được báo hoàn thành theo validator tài liệu và kiểm tra repository. Việc chưa có runtime ở thời điểm này là scope chủ động; không ghi AD-00A/01A hay các scenario runtime thành PASS vì tài liệu đã sẵn sàng.
