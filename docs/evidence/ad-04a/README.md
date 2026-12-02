# AD-04A — Hồ sơ kiểm chứng Sales draft

- Base client `7c715c68a7963cd53af2ec7f764fd9a8cfdd5e58` từ `origin/main`.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Contract lock](../../../backend-contract.lock.json).
- Thiết kế theo [blueprint](../../roadmap/implementation-roadmap.md#ad-04a--sales-draft), [kế hoạch](../../superpowers/plans/2026-12-02-ad-04a-sales-draft.md) và [OWN-AD-02](../../decisions/OWN-AD-02.md).
- Official ProDataGrid `12.2.0`, renderer Nested. NuGet archive SHA-256 `c36c48b062e6b408cfecf041fa28fa2e8817d3ff5c9b2151e4e62332dcd7bb56`, package metadata source commit `8ea600f0659664a1ec572716a261f6c349a02de4`. Package và hai package formula phụ thuộc dùng MIT theo metadata phiên bản và inventory AD-00B. [Package lock](../../../src/MyDmsVn.AvaloniaDesktop/packages.lock.json) · [Kết quả AD-00B](../../decisions/ad-00b-grid-lookup-dock.md).

## Kiểm tra tự động

Dùng [gate AD-04A](../../development/build-and-release.md#ad-04a--sales-draft). Bộ Core bao gồm duplicate/Gift, lỗi gắn đúng ID dòng, precision theo culture, tương quan trước dispatch và đối soát exact sau restart. Bộ API đọc các vector WEB2/WEB4/WEB5 ghim và kiểm tra endpoint, field presence, fingerprint, original rowversion, preflight và response. Bộ Platform chạy SQLite thực và kiểm tra hai store cạnh tranh cập nhật cùng nháp. Headless chạy Nested trong editor, lookup phím/chuột, kết quả tìm đến muộn khi dòng đã xóa, giữ raw decimal/caret và đóng/mở tab offline theo actor. Kết quả và số ca theo từng SHA được ghi trong PR.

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

Chạy [probe AD-04A](../../../tools/ad-04a-live/README.md) trên Development với HTTPS localhost và database SQL tổng hợp riêng. Oracle chỉ đọc đối chiếu Sales header, thứ tự dòng/Gift, rowversion, journal và StockLedger. Hồ sơ ghi riêng kết quả từng pha và hash artifact.

## Phạm vi native

Startup/shutdown dùng gói self-contained cho đúng RID. Các test Headless kiểm hành vi focus và raw/caret. Native IME đang composition và tương tác trên phần cứng theo từng OS cần lượt kiểm tra riêng. B là **NOT REQUESTED**.
