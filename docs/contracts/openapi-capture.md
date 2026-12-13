# Capture OpenAPI từ backend Development

Capture AD-DEV-01 được lấy trực tiếp qua Kestrel loopback HTTPS từ backend tại commit `2f7dcb5519c3eea231dc6d703a6630a061e51b96`. Development trả HTTP 200 và Production trả HTTP 404 cho cùng đường dẫn. Đối chiếu inventory nguồn cho kết quả 57 cặp method/path, 0 thiếu, 0 thừa, 0 trùng.

- [Raw OpenAPI](../../contracts/captures/openapi/v1-native.json) và [capture manifest](../../contracts/captures/openapi/capture-manifest.json) ghi URL, thời điểm UTC và SHA-256 của bytes nhận được.
- [Build provenance](../../contracts/captures/openapi/build-provenance.json) ghi commit và tree của nguồn, SHA-256 của Git archive và lockfiles, SDK, runtime, hệ điều hành, SHA-256 DLL Host và harness đã chạy, cùng hai HTTP status.
- [Contract lock](../../backend-contract.lock.json) khóa digest response, capture manifest và build provenance. Contract CI đối chiếu lại evidence đã commit và chạy lại live capture trên Ubuntu để so nguyên bytes.

## Kiểm chứng

Lần capture AD-DEV-01 chạy trên Windows 11 build 26300 x64, SDK 10.0.405 và runtime 10.0.16. Raw response có SHA-256 `84598ad67a9e112258064bef34312c2f6a73e2f9762433b493dcad88b4eb4192` và trùng từng byte với AD-11 và AD-00A. [Đối chiếu AD-DEV-01](../evidence/ad-dev-01/pin-parity.md). [Hồ sơ AD-11](../evidence/ad-11/README.md) ghi lượt replay và CI. [Lượt CI lịch sử của AD-00A](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46633947637)

## LaptopNative và phạm vi harness

Dùng [task OpenApi](../development/laptop-native.md#5-lệnh-laptopnative) với Git object store chứa pin. Router lưu output ở thư mục con `capture/` và ghi hash của ba file vào sidecar cùng lượt.

Theo [OWN-AD-04](../decisions/OWN-AD-04.md), lượt chạy trên laptop vẫn không gọi Docker/Compose/WSL/Testcontainers. `tools/capture-pinned-openapi.py` restore/build composition harness SQL-free; không phải publication hay real Host + SQL, nên không ép `PublishProfile=LaptopWinX64` hoặc yêu cầu SQL cho lệnh này. Khóa nguồn pin/archive/tree như hiện hữu.

Nếu cần thêm live HTTPS/SQL requalification, đó là task riêng theo [LaptopNative](../development/laptop-native.md): publish Host với profile/lock đúng, gọi native provider bằng exact tools SHA, dùng isolated native SQL fixture. Evidence mới nằm ở sidecar riêng; không thêm field vào strict build-provenance/capture receipt hoặc viết lại lịch sử AD-11.

## Tái lập

Chạy từ repository root với .NET SDK 10.0.405, Git và Python 3.13. Script lấy đúng commit từ source lock, kiểm tree theo import receipt, trích Git archive vào thư mục tạm trong `artifacts/` và kiểm cùng SDK tại thư mục Host. Locked restore dùng NuGet feed khai báo, audit trực tiếp và bắc cầu, warnings-as-errors. Có thể thêm `--backend-git artifacts/source/backend-objects.git` để dùng Git objects đã tải.

```sh
python tools/capture-pinned-openapi.py --output artifacts/openapi-replay
python tools/verify-route-inventory.py --source contracts/backend/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs --expected-count 57 --openapi artifacts/openapi-replay/v1-native.json
python tools/verify-route-inventory.py --source contracts/backend/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs --expected-count 57 --inventory contracts/captures/routes/native-route-inventory.json --lock backend-contract.lock.json
```

Dùng thư mục output mới cho mỗi lần chạy. Khi cập nhật baseline capture, review mọi chênh lệch schema rồi commit nguyên bytes cùng hai manifest. Cập nhật `openApi.capturedAt`, `backendArtifact`, `sha256`, `captureManifestSha256` và `buildProvenanceSha256` theo artifact mới.

## Phạm vi

Harness theo phương pháp composition từ RD-00B. Nó gọi trực tiếp `AddVps10NativeApi`, `NativeEndpointRoutes.Map`, `MapNativeOpenApi` và `MapFallback` đã build từ đúng pin AvaloniaDesktop. Kestrel chỉ lắng nghe loopback với cổng động. HTTPS client kiểm tra hostname và chuỗi certificate bằng CA cấp riêng trong bộ nhớ, tắt proxy, cookie và redirect. Header `Host: localhost` giữ địa chỉ OpenAPI server ổn định khi cổng thay đổi. [Phương pháp RustDesktop RD-00B](https://github.com/chung6a8m/MyDmsVn.RustDesktop/blob/main/docs/roadmap/rd-00b.md)

SQL, auth thật và middleware nghiệp vụ không chạy trong probe. HTTP 404 được đo trên instance loopback cấu hình Production. Kiểm chứng HTTPS/SQL với dữ liệu synthetic, durable recovery và native GUI thuộc các increment sở hữu chúng.
