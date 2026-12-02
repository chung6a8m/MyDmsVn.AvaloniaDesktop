# AD-04A — Hồ sơ kiểm chứng Sales draft

- Base client `7c715c68a7963cd53af2ec7f764fd9a8cfdd5e58` từ `origin/main`.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Contract lock](../../../backend-contract.lock.json).
- Thiết kế theo [blueprint](../../roadmap/implementation-roadmap.md#ad-04a--sales-draft), [kế hoạch](../../superpowers/plans/2026-12-02-ad-04a-sales-draft.md) và [OWN-AD-02](../../decisions/OWN-AD-02.md).
- Official ProDataGrid `12.2.0`, renderer Nested. NuGet archive SHA-256 `c36c48b062e6b408cfecf041fa28fa2e8817d3ff5c9b2151e4e62332dcd7bb56`, package metadata source commit `8ea600f0659664a1ec572716a261f6c349a02de4`. Package và hai package formula phụ thuộc dùng MIT theo metadata phiên bản và inventory AD-00B. [Package lock](../../../src/MyDmsVn.AvaloniaDesktop/packages.lock.json) · [Kết quả AD-00B](../../decisions/ad-00b-grid-lookup-dock.md).

## Kiểm tra tự động

Dùng [gate AD-04A](../../development/build-and-release.md#ad-04a--sales-draft). Bộ Core bao gồm duplicate/Gift, lỗi gắn đúng ID dòng, precision theo culture, tương quan trước dispatch và đối soát exact sau restart. Bộ API đọc các vector WEB2/WEB4/WEB5 ghim và kiểm tra endpoint, field presence, fingerprint, original rowversion, preflight và response. Bộ Platform chạy SQLite thực và kiểm tra hai store cạnh tranh cập nhật cùng nháp. Headless chạy Nested trong editor, lookup phím/chuột, kết quả tìm đến muộn khi dòng đã xóa, giữ raw decimal/caret và đóng/mở tab offline theo actor. Lượt gate trên source commit sạch `a112cf459445898ba71922302101b0d78c6f3658`, Windows 11 x64 build 26300, SDK 10.0.404, .NET 10.0.15, Python 3.14.1. Locked restore và Release build qua với 0 cảnh báo và 0 lỗi. Xem [checks của PR #12](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/12/checks) cho HEAD hiện tại.

| Gate | Kết quả |
| --- | --- |
| `python tools/verify_repository.py`, `git diff --check`, `git diff --cached --check`, `git diff origin/main...HEAD --check` | PASS |
| `python -m unittest discover -s tests/tooling` | 45/45 |
| Verify corpus và route inventory | 187 tệp đúng hash, 57/57 cặp method/path |
| `python tools/verify-runtime-boundaries.py` | 5 project, 7 cạnh |
| Contract AD-00A | 75/75 |
| Client API | 241/241 |
| Client Core | 48/48 |
| Platform / SQLite | 26/26 |
| Desktop Headless | 87/87 |
| Spike Nested/lookup hồi quy | 142/142 |

Các runner xUnit báo 0 lỗi, 0 bỏ qua và 0 not run. Lệnh xUnit dùng `-c Release --no-build --no-restore -- -xml <report>` sau build và `python tools/verify-test-results.py <report> --require-nonzero --allow-skipped 0`; với Contract/Spike dùng lệnh build/run trong [hướng dẫn gate](../../development/build-and-release.md).

## Grid Nested và lookup

Headless trên Windows 11 Home Single Language x64, phiên bản hệ điều hành `10.0.26300`, SDK `10.0.404`, .NET `10.0.15`, xUnit v3 `3.2.2`. Chạy từ root:

```powershell
dotnet restore tests/MyDmsVn.AvaloniaDesktop.Tests --locked-mode
dotnet build tests/MyDmsVn.AvaloniaDesktop.Tests -c Release --no-restore
dotnet run --project tests/MyDmsVn.AvaloniaDesktop.Tests -c Release --no-build --no-restore -- -class MyDmsVn.AvaloniaDesktop.Tests.SalesGridTests
dotnet run --project tests/MyDmsVn.AvaloniaDesktop.Tests -c Release --no-build --no-restore -- -method MyDmsVn.AvaloniaDesktop.Tests.CatalogPageTests.ProductLookupCannotReturnOrStartAcrossAnEditorSessionChange
```

| Ca | Discovered | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: | ---: |
| Ký tự đầu và Tab commit đúng dòng, chọn bằng chuột, xóa dòng trước khi kết quả đến, raw decimal/caret khi mở lại ô | 4 | 4 | 0 | 0 |
| Kết quả cũ và lần tìm mới đều bị chặn sau đổi actor, kể cả khi editor còn giữ generation trước | 1 | 1 | 0 | 0 |

Popup dùng danh sách sản phẩm active để lấy đồng thời mã, tên và đơn vị. Hợp đồng lookup chung trả mã và tên. Request gắn với generation của editor và bị hủy khi đổi phiên hoặc rời ô. [Gate runtime](../../development/build-and-release.md#ad-01a--runtime-shell) · [Thiết kế AD-00D](../../architecture/inline-product-lookup.md).

## HTTPS và SQL

Chạy [probe AD-04A](../../../tools/ad-04a-live/README.md) trên Development với HTTPS localhost và database SQL tổng hợp riêng. Oracle chỉ đọc đối chiếu Sales header, thứ tự dòng/Gift, rowversion, journal và StockLedger. Probe đạt **7/7**, 0 lỗi hoặc bỏ qua. [Hồ sơ HTTPS/SQL và hash từng pha](HTTPS-SQL.md).

Nháp lưu nhận dạng và snapshot ngay trước khi coordinator giữ slot bền vững theo origin. Nếu tiến trình bị dừng trong khoảng này, nháp có thể còn tương quan mà chưa từng dispatch. Client giữ trạng thái chờ khi chưa có chứng cứ chính xác từ máy chủ. Thiếu hàng trong journal không xác nhận rollback.

## Phạm vi native

Windows `win-x64` self-contained startup/shutdown ngoài checkout **PASS** theo `tools/verify-runtime-smoke.py` trên source commit ở trên. Package gồm notices cho 40 gói. [Smoke report](runs/a112cf459445898ba71922302101b0d78c6f3658/native-smoke.json) · [Receipt](runs/a112cf459445898ba71922302101b0d78c6f3658/native-smoke.receipt.json). Receipt trong Git thêm một LF cuối tệp theo quy ước repository, SHA-256 `15bebcb58179d65a018ab27f6fb2800e2b794045895a450808ff938214a5a4c3`. Smoke report giữ hash byte gốc của receipt. Các test Headless kiểm hành vi focus và raw/caret. Native IME đang composition và tương tác trên phần cứng theo từng OS cần lượt kiểm tra riêng. B là **NOT REQUESTED**.

## Review PR #12

- Kết quả COMMITTED của Sales dùng snapshot bất biến và fingerprint của yêu cầu trước khi kết thúc journal. Regression kiểm ACK và kết quả đọc lại sai số lượng, tra cứu từ Kết nối, giữ fence qua lần ghi kế tiếp và đối soát khi kết quả chính xác xuất hiện. [Finding P1](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/12#discussion_r4770834241).
- Lookup chỉ tự chọn một mã hoặc tên khớp chính xác khi đã nhận đủ kết quả. Khi kết quả còn trang kế tiếp, thu hẹp từ khóa hoặc chọn rõ sản phẩm bằng phím hay chuột. Regression dùng mã/tên trùng qua hai trang cho Enter và Tab. [Finding P2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/12#discussion_r4770834259).

- Probe HTTPS/SQL sau review chạy trên `35a5fb61ba33ed32e9884dd3fb89947cec09ca35` với SDK 10.0.404, backend pin và SQL LocalDB schema18 riêng. AD-04A đạt 7/7, với cùng số đếm trước và sau recover, 0 thay đổi StockLedger/valuation. Hồi quy AD-02B ghi 10 kết quả PASS, exit 42 đúng kỳ vọng ở pha dừng tiến trình, 0 lỗi hoặc bỏ qua. [Receipt AD-04A](runs/35a5fb61ba33ed32e9884dd3fb89947cec09ca35/ad-04a-live/receipt.json) · [Receipt AD-02B](runs/35a5fb61ba33ed32e9884dd3fb89947cec09ca35/ad-02b-live/receipt.json).
- Bản ghi Sales WEB4 có sẵn dùng đường đối soát theo protocol cũ. Regression Core kiểm tra journal WEB4 vẫn kết thúc theo kết quả exact khi thiếu nháp AD-04A. Lượt HTTPS/SQL ở trên kiểm WEB5.

Các số liệu trên ghi theo commit gốc của từng lượt kiểm chứng. [PR #12](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/12) ghi kết quả chạy lại sau review và [CI của HEAD hiện tại](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/12/checks).
