# MyDmsVn.AvaloniaDesktop

Desktop client đa nền tảng cho MyDmsVn, dùng Avalonia UI và backend [MyDmsVn-Vps](https://github.com/chung6a8m/MyDmsVn-Vps).

**Trạng thái:** kiến trúc và lộ trình được Owner phê duyệt ngày **01/12/2026**. Repository hiện chứa tài liệu và công cụ kiểm tra nền tảng; **chưa có ứng dụng, solution hoặc chức năng AD được triển khai**. Trạng thái thực thi chỉ được cập nhật tại [roadmap](docs/roadmap/README.md).

## Bắt đầu với Codex

1. Đọc [AGENTS.md](AGENTS.md), [quyết định Owner](docs/decisions/OWN-AD-01.md) và [roadmap](docs/roadmap/README.md).
2. Đọc [kiến trúc](docs/architecture/overview.md), [contract backend](docs/contracts/backend-integration.md) và [test policy](docs/testing/test-policy.md).
3. Khi được giao **AD-00A**, dùng [kế hoạch AD-00A/AD-00B](docs/superpowers/plans/2026-12-01-ad-00-foundation.md). AD-00B thực hiện sau baseline AD-00A; các bước trong kế hoạch chưa được chạy.
4. Các increment sau có [blueprint, phụ thuộc và tiêu chí hoàn tất](docs/roadmap/implementation-roadmap.md). Phạm vi của từng lượt làm việc theo yêu cầu Owner đang có.

Hướng dẫn thao tác: [Codex workflow](docs/development/codex-workflow.md). Không cần cài một plugin agent cụ thể để đọc hoặc thực hiện các kế hoạch này.

## Kiến trúc đã chọn

- C#/.NET 10, Avalonia 12.2, CommunityToolkit.Mvvm; giao diện Fluent Compact và workspace Dock.
- ProDataGrid là ứng viên ưu tiên, cần qua bài thử Sales/lookup/bàn phím/IME tại AD-00B; commercial TreeDataGrid là phương án thay thế có điều kiện license.
- Server quyết định phân quyền, dữ liệu nghiệp vụ, tồn kho, giá vốn và posting. Client chỉ kết nối HTTPS; SQLite dùng cho bản nháp và metadata phục hồi cục bộ.
- Mất mạng vẫn tiếp tục nhập và lưu nháp. Gửi/ghi nhận khi online, có quyền hiện tại và xử lý đúng concurrency/recovery.
- Unit/contract và Headless từ đầu; chứng cứ chạy gói trên từng hệ điều hành được ghi riêng.

Chi tiết: [technology stack](docs/architecture/technology-stack.md), [offline và recovery](docs/architecture/offline-and-recovery.md), [acceptance matrix](docs/testing/acceptance-matrix.md), [build và phát hành](docs/development/build-and-release.md).

## Backend được ghim

Baseline nguồn: [`4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`](https://github.com/chung6a8m/MyDmsVn-Vps/commit/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125), quan sát trên main ngày 01/12/2026. [backend-contract.lock.json](backend-contract.lock.json) lưu commit, Git blob SHA và SHA-256 của các nguồn tham chiếu đã đọc.

Đây là **source pin**, không phải chứng nhận chạy live API. Corpus chưa được import; OpenAPI live chưa capture. AD-00A chịu trách nhiệm các bước đó và ghi bằng chứng thực tế. Sau import, build/test client dùng dữ liệu trong repository, không phụ thuộc sibling checkout của VPS.

## Kiểm tra repository hiện tại

Python 3.11 trở lên và Git:

```sh
python tools/verify_repository.py
git diff --check
```

Workflow **Repository foundation** chạy kiểm tra tài liệu, metadata và Git policy. Nó không chạy hoặc chứng nhận build/test ứng dụng .NET. `global.json` ghim SDK 10.0.404 cho công việc tiếp theo; chưa có `.slnx`/`.csproj` để chạy `dotnet build`.

## Quy ước Git và phát hành

[.gitattributes](.gitattributes) và [.editorconfig](.editorconfig) giữ nguồn .NET/Markdown theo UTF-8 BOM + CRLF trong working tree; JSON/YAML/Python/shell và `.github` dùng UTF-8 không BOM + LF. Git chuẩn hóa text thông thường; corpus đóng băng được giữ nguyên byte.

Build outputs, cơ sở dữ liệu nháp, secrets và private signing keys nằm ngoài Git theo [.gitignore](.gitignore). `packages.lock.json` sẽ được commit khi tạo project. Repository công khai không tự cấp license sử dụng/phân phối mã nguồn của project; license sản phẩm và notices của dependency được xác định trước phân phối, không mặc định MIT cho toàn bộ dependency.

Mô hình làm việc: **A thường xuyên; B theo nhu cầu; C/D dùng sản phẩm và tài liệu**. Một lần build hoặc CI thành công không tự xác nhận triển khai production hay hành vi GUI chưa chạy.
