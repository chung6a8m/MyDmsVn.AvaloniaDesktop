# AD-05A — Hồ sơ kiểm chứng Goods Receipt

- Base client `e59406410f22dbf435d0fd7ca23cc0e7046aea2a`, `origin/main` tại lúc fetch. Nhánh `codex/ad-05a` trong checkout hiện tại.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Contract lock](../../../backend-contract.lock.json).
- ProDataGrid chính thức `12.2.0`, Nested. SHA-256 NuGet archive `c36c48b062e6b408cfecf041fa28fa2e8817d3ff5c9b2151e4e62332dcd7bb56`. [Package lock](../../../src/MyDmsVn.AvaloniaDesktop/packages.lock.json).
- [Blueprint](../../roadmap/implementation-roadmap.md#ad-05a--goods-receipt) · [Kế hoạch](../../superpowers/plans/2026-12-03-ad-05a-goods-receipt.md) · [Probe](../../../tools/ad-05a-live/README.md).

## Tình huống

| Ca | Lớp và nội dung |
| --- | --- |
| G-AD-05A-01 | Core/API giữ `quantity`, `unitCost`, scale, preview làm tròn và sản phẩm duy nhất. Headless kiểm editor Nested. |
| G-AD-05A-02 | API và probe kiểm phân trang offset cùng rowversion gốc. Core ánh xạ lỗi lên LineId của snapshot đã gửi. |
| G-AD-05A-03 | Core/Platform kiểm giao dịch nháp và journal, exact recovery, quyền và capability. Probe đọc lại trạng thái và tác động tồn kho/giá trị từ HTTPS/SQL. |

Tương tác Goods Receipt với IME, bàn phím/chuột và DPI trên UI native có phạm vi riêng với startup/shutdown của package. B là **NOT REQUESTED**.

## Gate cục bộ

Lượt Release trên source sạch `ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c`, Windows 11 Home Single Language x64 build 26300, SDK 10.0.404, runtime 10.0.15, Python 3.14.1. Locked restore và build có 0 cảnh báo và 0 lỗi.

| Lớp | Lệnh hoặc báo cáo | Đạt / thực thi |
| --- | --- | ---: |
| Tooling | `python -m unittest discover -s tests/tooling -v` | 45 / 45 |
| AD-00A Contract | `MyDmsVn.Client.Contracts.Tests.xml` | 75 / 75 |
| Runtime API | `MyDmsVn.Client.Api.Tests.xml` | 270 / 270 |
| Runtime Core | `MyDmsVn.Client.Core.Tests.xml` | 79 / 79 |
| Runtime Platform | `MyDmsVn.Client.Platform.Tests.xml` | 40 / 40 |
| Runtime Avalonia Headless | `MyDmsVn.AvaloniaDesktop.Tests.xml` | 107 / 107 |
| AD-00D Nested Headless | `spike.xml` | 142 / 142 |

Tổng **758/758**, 0 failed, 0 skipped. Sáu suite xUnit chạy bằng runner 3.2.2, với `dotnet run --project <project> -c Release --no-build --no-restore -- -xml <report>` và `python tools/verify-test-results.py <report> --require-nonzero --allow-skipped 0`. Spike có một log `IOException` từ chẩn đoán snapshot trên Windows, báo cáo xUnit sau đó ghi 142/142 và 0 errors. Locked restore từng đồ thị dùng `dotnet restore <solution-or-project> --locked-mode --configfile NuGet.config`, build dùng `dotnet build <solution-or-project> -c Release --no-restore`.

Gate AD-00A của [hướng dẫn build](../../development/build-and-release.md#baseline-hiện-tại) xác minh 187 tệp corpus và 57 cặp method/path, 0 thiếu, 0 thừa, 0 trùng. `python tools/verify_repository.py`, `python tools/verify-runtime-boundaries.py` (5 project, 7 cạnh), `git diff --check`, `git diff --cached --check` và `git diff --check origin/main...HEAD` đều đạt.

Windows `win-x64` self-contained publish, thu thập notices và smoke startup/shutdown ngoài checkout đều đạt theo [lệnh package của AD-01A](../../development/build-and-release.md#ad-01a--runtime-shell). SHA-256 archive `966188da6cb2f4f2a948e7591b7d5212c08eac94f792d66d3e923c477a69fe86`. [Receipt khởi động, thêm newline để lưu trong Git](runs/ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c/native-smoke.receipt.json). UI native của Goods Receipt và IME **NOT_RUN**.

## HTTPS và SQL

**10/10 đạt, 0 lỗi, 0 bỏ qua** trên checkout sạch `ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c`, seed `AD05A-4A0F228459`. [Receipt, lệnh và SHA-256](runs/ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c/receipt.json).

- Windows 11 Home Single Language x64 build 26300, SDK 10.0.404, .NET/ASP.NET Core 10.0.15. Kestrel Development qua chứng thư localhost đã tin cậy. WEB5 và Desktop API bật, WEB6 tắt. Host build Release của backend pin. SHA-256 DLL Host `e40e161c856f127c44b9dc43314947b23b6fbc9c16d5d7e847c47aff8e9372af`. PAX comment của source archive khớp SHA pin.
- SQL Server 2019 Express LocalDB x64 15.0.4382.1, schema13. Dùng lại fixture LocalDB tổng hợp đã provision cho AD-04B, với tag và kho SQLite mới cho mỗi lượt. Oracle dùng principal SELECT riêng và so sánh chênh lệch trên số dư đầu lượt.
- [Dispatch](runs/ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c/dispatch.txt) kiểm chặn trùng, tạo/cập nhật, stale rowversion, phân trang offset, durable identity trước dispatch, mất ACK sau POST 2xx và khóa lần ghi tiếp. [Recover](runs/ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c/recover.txt) kiểm quyền read-only, đối soát từ tiến trình mới và GET chứng từ cùng stock card.

| Mốc SQL | Số lượng tồn | Giá trị tồn | Operation Receipt COMMITTED của tag | Stock / valuation của tag |
| --- | ---: | ---: | ---: | ---: |
| [Trước](runs/ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c/oracle-before.txt) | 20.0001 | 50.0003 | 0 | 0 / 0 |
| [Sau dispatch](runs/ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c/oracle-dispatch.txt) | 23.0002 | 57.5006 | 3 | 1 / 1 |
| [Sau recover](runs/ed3e6e6fcf7e5f6dd809c04cae7d516e9515cd1c/oracle-recover.txt) | 23.0002 | 57.5006 | 3 | 1 / 1 |

Ba operation UUID, fingerprint và target/result của Create, Update, Post khớp phía SQL. Hai tệp oracle sau dispatch và recover giống từng byte. Phiếu 6 ở trạng thái Posted với rowversion `0000000000042E51` từ GET có quyền. Dòng 9 chứa `3.0001` đơn vị với đơn giá vốn `2.5000`. Ledger và valuation cùng ID `13` ghi tăng đúng `3.0001` và `7.5003` một lần. Kết quả hết hạn, unsupported capability và certified `NOT_EXECUTED` có ca Core/API, ngoài lượt SQL này.

## Review độc lập

- Probe concurrency dùng nháp riêng với rowversion cũ để đi đến baseline máy chủ. Ca thử yêu cầu mã `GoodsReceipt.ConcurrencyConflict` và xác minh số request ghi giữ nguyên.
- Xác nhận `NOT_EXECUTED` cho phiếu có ID lưu yêu cầu đọc lại bản máy chủ trong cùng giao dịch settle. Core và Headless kiểm tra khi mở lại nháp, khóa lần gửi mới cho đến khi GET có quyền và lưu rowversion mới.
- Workspace lấy actor, hồ sơ, origin và generation từ cùng session snapshot. Editor và danh sách từ chối đọc khi các giá trị lệch. Headless kiểm trả kết quả cũ, đổi actor, giữ số đang nhập qua lưu offline và không đưa tab phiếu vào layout.
