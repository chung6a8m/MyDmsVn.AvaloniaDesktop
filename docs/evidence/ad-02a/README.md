# AD-02A — Hồ sơ kiểm chứng

- Base `381fa8a53c9413499467ce274e8d31ec5e8d4207` từ `origin/main`.
- Backend source pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`.
- [Kế hoạch](../../superpowers/plans/2026-12-02-ad-02a-session-reads.md) · [Các ca chấp nhận](../../testing/acceptance-matrix.md#ad-02a--session-và-api-reads) · [Lệnh build](../../development/build-and-release.md#ad-02a--phiên-https-và-api-đọc).

| Ca | Bằng chứng client |
| --- | --- |
| G-AD-02A-01 | Cookie jar và HTTP handler theo phiên. Unit tests kiểm tra cách ly khi đổi tài khoản, origin và cổng. |
| G-AD-02A-02 | Contract và transport tests kiểm tra login JSON, body rỗng và header của refresh/logout. |
| G-AD-02A-03 | Unit tests điều khiển nhiều 401, lượt refresh dùng chung, hủy từng caller, đổi tài khoản, logout và vật liệu phiên đến muộn. |
| G-AD-02A-04 | Fixtures và tests cho feature capability, fixed document kinds, advertised master kinds, actor/epoch và Catalog rowversion mode. |
| G-AD-02A-05 | Tests strict scalar, invalid payload, search và pagination theo feature. Headless kiểm tra luồng Kết nối và giữ nháp mẫu khi phiên thay đổi. |

Màn hình Kết nối giữ hồ sơ trong RAM cho phiên hiện tại. Phép thăm dò operation context qua GET cung cấp dữ liệu chọn policy cho các increment tiếp theo. Các màn hình ghi thuộc những increment sau.


## Gate trên Windows x64

Mã nguồn client được kiểm chứng ở `7037958779e36c8aa74501959aaf5e2d81a33aef`. Windows 11 Home Single Language build 26300 x64, SDK 10.0.404, .NET 10.0.15 và Python 3.14.1.

| Gate và cách kiểm tra | Kết quả |
| --- | --- |
| `python tools/verify_repository.py`, `git diff --check`, `git diff --cached --check` | PASS |
| `python -m unittest discover -s tests/tooling` | 45 phát hiện, 45 đạt, 0 lỗi. |
| `python tools/import-backend-contract.py --verify` và `python tools/verify-route-inventory.py` với lock hiện hành | 187 file, 57 cặp method/path, 0 thiếu, thừa hoặc trùng. |
| `python tools/capture-pinned-openapi.py` với Git objects tại pin | Development 200, Production 404, bytes trùng fixture đã commit. SHA-256 `84598ad67a9e112258064bef34312c2f6a73e2f9762433b493dcad88b4eb4192`. |
| AD-00A xUnit, locked restore Release, XML kiểm với `verify-test-results.py --require-nonzero --allow-skipped 0` | 75 phát hiện, 75 đạt, 0 lỗi, 0 bỏ qua. |
| `python tools/verify-runtime-boundaries.py` và locked restore/build Release solution | 5 project net10.0, 7 dependency edges. Build 0 warning và 0 error. |
| Runtime xUnit, lệnh trong gate AD-01A/AD-02A | Session/API 105/105, Platform 6/6, Avalonia Headless 32/32. Phát hiện và chạy đủ, 0 lỗi, 0 bỏ qua. |
| `dotnet publish` self-contained và `tools/verify-runtime-smoke.py --rid win-x64` | Native startup/shutdown PASS, mã thoát 0. SHA-256 archive `58b77e2d6d97820015c09803f7aff804dfec6508e63353134e81c938e3a3a7a5`. |
| Development HTTPS và SQL | [Probe adapter và bằng chứng SQL độc lập](https-sql.md). |

SHA-256 lockfile ứng dụng `fe233fd02d5a2d93e046936fbb4a17d2988f92c2dd408c152448a1a08b57459c`. SHA-256 lockfile test Session/API `7d1138c6b06e0e4a477073f8dc1802f761565b02728a84c7daeb4ff5c81b557e`. Runtime CI lưu báo cáo đã lọc dữ liệu máy và các gói smoke theo RID. [PR #8 và GitHub Actions](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/8/checks).

CI của source triển khai đạt 10/10 checks. [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46823043317) · [AD-00A contract](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46823043331) · [AD-00D spike](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46823043293) · [Runtime và Session/API theo RID](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46823043461).

## Review

Review độc lập đối chiếu login/refresh đến muộn, thông báo lỗi khi phiên hết hiệu lực, trường nullable Catalog bị server lược bỏ, tuple inventory và trạng thái operation context khi WEB5 tắt. Các lần sửa đi kèm ca hồi quy. Headless kiểm tra thao tác Kết nối. Native smoke kiểm tra việc mở và đóng gói ứng dụng.

## Sửa findings trên PR #8

Mã runtime sau sửa ở `f5be974e0ea500f3500b468249e8e26cef3fbb13`. Bằng chứng trước vòng review giữ nguyên SHA và số ca đã quan sát.

| Finding | Sửa đổi và ca hồi quy |
| --- | --- |
| [F8-01](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/8#discussion_r4765623294) | Sau khi vòng lặp Avalonia kết thúc, ứng dụng chờ các phiên đang kết thúc và phiên vừa đóng trong ngân sách tổng 5 giây. Session tests điều khiển login/refresh đang chờ, logout chậm, đổi tài khoản, lỗi và hết thời gian. Native smoke kiểm chứng đóng ứng dụng khi chưa đăng nhập. |
| [F8-02](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/8#discussion_r4765623305) | Error model giữ mã, thông báo, correlation ID và chi tiết có thứ tự, gồm lỗi không gắn với trường. Codec đối chiếu golden payload và từ chối envelope sai. HTTP 401/403 giữ phân loại xác thực/phân quyền khi body sai. Nhật ký dùng mã sự kiện cố định. |
| [F8-03](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/8#discussion_r4765623316) | Decoder đối chiếu ID, trang và giới hạn với truy vấn thực tế. Có 13 ca fake HTTP hồi quy cho detail, offset pagination, keyset và lookup. Cursor vẫn opaque. |

Các mã shutdown phân biệt HTTP logout được xác nhận, chưa xác nhận và hết thời hạn. Logout ACK là bằng chứng phía HTTP. Crash, kill và mất kết nối có thể để phiên server tồn tại đến khi server hết hạn hoặc thu hồi.

Lượt chạy trên Windows 11 build 26300 x64 đạt repository validator, whitespace, kiểm tra 187 file đóng băng và 57 route, locked Release build với 0 warning và 0 error. Chạy 45/45 tooling, 75/75 contract, 144/144 Session/API, 6/6 Platform và 32/32 Avalonia Headless. Không có test lỗi hoặc bỏ qua. Native smoke `win-x64` mở và đóng ứng dụng đã đóng gói với mã thoát 0. SHA-256 archive `a0356e67bf4e75248ffe5a8f9e55623e931f4f24c05cc3a56a8a7fd9cbf867cb`. [Gate local](../../development/build-and-release.md) · [CI cho HEAD của PR #8](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/8/checks).

Chạy lại probe HTTPS/SQL trên adapter sau sửa, backend pin và fixture LocalDB schema13 mới. Đạt 11/11 ca, 0 lỗi, 0 bỏ qua. Backend trả 503 `Operation.Unavailable` khi thiếu Master Write và client giữ kết quả chưa xác nhận capability. Hai GET sau khi bearer hết hạn làm SQL ghi nhận đúng một refresh token đã dùng. Cả hai phiên thử đã được thu hồi. Probe gọi logout qua CLI. [Receipt sau review](https-sql.review.receipt.json) · [Các ca thực tế](https-sql.review.scenarios.txt).

### F8-04 — Giữ kết quả logout đã thất bại

Shutdown tổng hợp cả kết quả logout thất bại đã hoàn tất trong tiến trình và các tác vụ còn đang chờ. Client giữ một trạng thái tổng hợp trong RAM, ưu tiên timeout khi có. Mã chẩn đoán có sẵn phản ánh kết quả này. Không lưu cookie, token, chi tiết lỗi hoặc lịch sử phiên cho mục đích chẩn đoán.

Ba ca hồi quy kiểm tra logout cũ trả 503 còn được báo khi không còn phiên, khi phiên mới logout thành công và khi logout cũ do đổi tài khoản hoàn tất trong lúc shutdown đang chờ. Hai ca đầu tái hiện kết quả `NoSessions` và `Acknowledged` trước khi sửa. Session/API đạt 147/147, 0 lỗi và 0 bỏ qua. Các lượt HTTPS/SQL ở trên giữ SHA và phạm vi kiểm chứng riêng. [Finding F8-04](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/8#discussion_r4765906679) · [CI theo HEAD](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/8/checks).

B — NOT REQUESTED.
