# MyDmsVn.AvaloniaDesktop

Desktop client đa nền tảng cho MyDmsVn, dùng Avalonia UI và backend [MyDmsVn-Vps](https://github.com/chung6a8m/MyDmsVn-Vps).

Kiến trúc và lộ trình được Owner phê duyệt ngày **01/12/2026**. Repository có corpus backend, harness contract, [spike grid/lookup/Dock](spikes/ad-00b/README.md), [runtime shell AD-01A](docs/development/build-and-release.md#ad-01a--runtime-shell), [phiên HTTPS cùng API đọc AD-02A](docs/evidence/ad-02a/README.md), [lưu nháp cùng phục hồi AD-02B](docs/evidence/ad-02b/README.md) và [danh mục sản phẩm AD-03A](docs/development/build-and-release.md#ad-03a--product-catalog). Xem [trạng thái increment và phụ thuộc](docs/roadmap/README.md).

## Bắt đầu với Codex

1. Đọc [AGENTS.md](AGENTS.md), [các quyết định Owner](docs/decisions/README.md) và [roadmap](docs/roadmap/README.md).
2. Đọc [kiến trúc](docs/architecture/overview.md), [contract backend](docs/contracts/backend-integration.md) và [test policy](docs/testing/test-policy.md).
3. Dùng [kế hoạch AD-00A/AD-00B](docs/superpowers/plans/2026-12-01-ad-00-foundation.md) để đối chiếu tiêu chí từng increment.
4. Các increment sau có [blueprint, phụ thuộc và tiêu chí hoàn tất](docs/roadmap/implementation-roadmap.md). Phạm vi của từng lượt làm việc theo yêu cầu Owner đang có.

Hướng dẫn thao tác: [Codex workflow](docs/development/codex-workflow.md). Không cần cài một plugin agent cụ thể để đọc hoặc thực hiện các kế hoạch này.

Release publication trên laptop dùng [LaptopWinX64 — Windows x64 framework-dependent](docs/development/laptop-release.md). CI tiếp tục Default theo cấu hình hiện hữu. [Quyết định OWN-AD-03](docs/decisions/OWN-AD-03.md) · [Increment AD-10](docs/evidence/ad-10/README.md).

Dev A trên laptop và bước kiểm chứng Backend từ repo này áp dụng [LaptopNative](docs/development/laptop-native.md): native SQL Server đã cấu hình, không Docker/Compose/WSL/Testcontainers; build/test và SQL-free harness giữ graph riêng. [OWN-AD-04](docs/decisions/OWN-AD-04.md) · [Plan AD-DEV-01](docs/superpowers/plans/2026-12-13-ad-dev-01-laptop-native.md) · [Prompt giao Codex laptop](docs/development/prompts/ad-dev-01-laptop-implementation.vi.md). Dùng router cho Build, Publish hoặc OpenApi. Live SalesDraft cần pin tương thích, config private và fixture tổng hợp mới. Xem trạng thái ở [roadmap](docs/roadmap/README.md).

## Kiến trúc đã chọn

- C#/.NET 10, Avalonia 12.2, CommunityToolkit.Mvvm; giao diện Fluent Compact và workspace Dock.
- Editor chứng từ dùng renderer Nested của gói NuGet chính thức `ProDataGrid [12.2.0]`. AD-00D triển khai lookup sản phẩm trong ô trên dữ liệu tổng hợp. [Quyết định Owner](docs/decisions/OWN-AD-02.md) · [Thiết kế](docs/architecture/inline-product-lookup.md) · [Hồ sơ và prompt laptop](docs/evidence/ad-00d/README.md).
- Server quyết định phân quyền, dữ liệu nghiệp vụ, tồn kho, giá vốn và posting. Client chỉ kết nối HTTPS; SQLite dùng cho bản nháp và metadata phục hồi cục bộ.
- Mất mạng vẫn tiếp tục nhập và lưu nháp. Gửi/ghi nhận khi online, có quyền hiện tại và xử lý đúng concurrency/recovery.
- Unit/contract và Headless từ đầu; chứng cứ chạy gói trên từng hệ điều hành được ghi riêng.

Chi tiết: [technology stack](docs/architecture/technology-stack.md), [offline và recovery](docs/architecture/offline-and-recovery.md), [acceptance matrix](docs/testing/acceptance-matrix.md), [build và phát hành](docs/development/build-and-release.md).

## Backend được ghim

AD-DEV-01 dùng baseline nguồn [`2f7dcb5519c3eea231dc6d703a6630a061e51b96`](https://github.com/chung6a8m/MyDmsVn-Vps/commit/2f7dcb5519c3eea231dc6d703a6630a061e51b96) có Windows Native audit. [Đối chiếu pin](docs/evidence/ad-dev-01/pin-parity.md). [backend-contract.lock.json](backend-contract.lock.json) lưu commit, Git blob SHA và SHA-256 của các nguồn tham chiếu đã đọc.

Corpus offline đã nhập 187 file. Xem [biên nhận và cách tái lập](docs/contracts/import-provenance.md), [capability profiles](docs/contracts/supported-capability-profiles.md) và [điều kiện capture live OpenAPI](docs/contracts/openapi-capture.md).

## Kiểm tra repository hiện tại

Python 3.11 trở lên và Git:

```sh
python tools/verify_repository.py
git diff --check
```

Workflow **Repository foundation** kiểm tài liệu và Git policy. [AD-00A contracts](.github/workflows/contracts.yml) chạy tooling tests, kiểm corpus, route inventory và chạy harness xUnit với SDK đã ghim. [Hướng dẫn chạy local](docs/development/build-and-release.md).

## Quy ước Git và phát hành

[.gitattributes](.gitattributes) và [.editorconfig](.editorconfig) giữ nguồn .NET/Markdown theo UTF-8 BOM + CRLF trong working tree; JSON/YAML/Python/shell và `.github` dùng UTF-8 không BOM + LF. Git chuẩn hóa text thông thường; corpus đóng băng được giữ nguyên byte.

Build outputs, dữ liệu nháp, secrets và private signing keys nằm ngoài Git theo [.gitignore](.gitignore). Project test có lockfile NuGet. Quyền phân phối sản phẩm và notices của dependency cần được xác định trước phân phối.

Mô hình làm việc: **A thường xuyên; B theo nhu cầu; C/D dùng sản phẩm và tài liệu**. Một lần build hoặc CI thành công không tự xác nhận triển khai production hay hành vi GUI chưa chạy.
