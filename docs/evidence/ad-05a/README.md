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

## Kiểm chứng sau review P2

[Finding trên PR #14](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/14#discussion_r4778128875) được xử lý tại `3eef0b45d2ace12ac809feb00b6b7992faf96c8f`. Khi tổng giá trị phiếu vượt giới hạn decimal(28,4) sau khi làm tròn từng dòng, client báo `GoodsReceipt.ValuationOutOfRange` trước khi giữ slot hoặc gửi Post. Lưu nháp vẫn dùng quy tắc riêng. Tồn kho sau khi nhập do máy chủ kiểm tra. Lỗi sau dispatch tiếp tục giữ pending cho đến khi có bằng chứng đối soát phù hợp.

- Core tập trung **12/12**, 0 bỏ qua. Trước bản sửa, hai ca tràn một dòng và tràn tổng nhiều sản phẩm đều đi đến dispatch. Sau bản sửa, hai ca xác nhận 0 reservation và 0 dispatch cho Post. Ca đúng mức tối đa vẫn reserve và dispatch Post.
- Cùng bộ gate cục bộ ở trên chạy trên checkout sạch: **761/761** (45 tooling, 75 contract, 142 Nested, 270 API, 82 Core, 40 Platform, 107 Avalonia Headless), 0 lỗi, 0 bỏ qua. Foundation, whitespace, 187 tệp corpus, 57 cặp method/path, runtime boundaries và locked Release build đều đạt. Package `win-x64` startup/shutdown ngoài checkout đạt, SHA-256 archive `028084118ada7df4fae263caf0d7da1b083604654fc098aa454b4c30a8473373`. [Receipt khởi động, thêm newline để lưu trong Git](runs/3eef0b45d2ace12ac809feb00b6b7992faf96c8f/native-smoke.receipt.json).
- HTTPS/SQL **10/10**, 0 lỗi, 0 bỏ qua, tag `AD05A-3FB1E2DAB0`. Cùng môi trường và lệnh như lượt trên. SQL cho thấy tồn `23.0002 → 26.0003` và giá trị `57.5006 → 65.0009`. Một dòng stock và một dòng valuation, hai oracle sau dispatch và recover giống từng byte. [Receipt và hash](runs/3eef0b45d2ace12ac809feb00b6b7992faf96c8f/receipt.json) · [Dispatch](runs/3eef0b45d2ace12ac809feb00b6b7992faf96c8f/oracle-dispatch.txt) · [Recover](runs/3eef0b45d2ace12ac809feb00b6b7992faf96c8f/oracle-recover.txt).

## Closeout 2026-12-03

**AD-05A: DONE trong phạm vi A.** [PR #14 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/14) ngày 03/12/2026 (07:51 ICT); final PR HEAD `123152b9e820818efedc64babe959fd03ef86785`, main merge SHA `ae48da0d87848048210277dc47b5b9ab61790fcb`. [Review vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/14#pullrequestreview-6161751123) kết luận MERGE READY, không có finding mới; thread F01/P2 đã resolved. PR Full CI 10/10; Main Full CI là bằng chứng độc lập dưới đây.

### Main Full CI — push/main, exact merge SHA

| Workflow | Kết quả cuối | Attempt |
| --- | --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47006706806) | 1/1 | 1 |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47006706993) | 3/3 | 1 |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47006706832) | 3/3 | 1 |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47006706850) | 3/3 | 1 |

Tổng **10/10 jobs success**. Cả bốn workflow có event push, branch main, head SHA đúng merge; attempt 1 đều success. Foundation validator và whitespace PASS (773 files, 480 text files, 475 local links, 18 roadmap increments tại merge). Đối chiếu trực tiếp log của cả 10 jobs:

| Suite | Windows x64 | Linux x64 | macOS arm64 |
| --- | ---: | ---: | ---: |
| Tooling | 45/45 | 45/45 | 45/45 |
| Contract | 75/75 | 75/75 | 75/75 |
| Nested spike Headless | 142/142 | 142/142 | 142/142 |
| API | 270/270 | 270/270 | 270/270 |
| Core | 82/82 | 82/82 | 82/82 |
| Platform | 40/40 | 40/40 | 40/40 |
| Desktop Headless | 107/107 | 107/107 | 107/107 |
| Tổng | 761/761 | 761/761 | 761/761 |

Runtime 499/499, xUnit 716/716 mỗi RID; zero errors/failed/skipped/not run trong xUnit. Locked Release runtime build 0 warning/0 error. Corpus 187 files, 57 method/path, missing=0, extra=0, duplicates=0. Kestrel capture và X11-specific steps chạy trên Linux; OS-conditional skips không phải skipped test cases. Runtime package startup/shutdown ngoài checkout PASS trên cả ba RID.

| RID | Runtime job | Artifact ID — SHA-256 ZIP theo metadata và upload log |
| --- | --- | --- |
| win-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47006706850/job/143913661849) | 15673291927 — `616045d3a288ad37047d17573318661c3b11a94bd39b0e325e601ea9ed14f07f` |
| linux-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47006706850/job/143913661622) | 15671502834 — `bd978737991497d16e2140ccf5e7b9b24573f5deeab5cc4d54b81272e5e27f5f` |
| osx-arm64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47006706850/job/143913661785) | 15673051024 — `e6c7687d22339c4da635aed7b36c5c3e136e520d351fd90c4ad23afc192c8290` |

Artifact metadata và upload log khớp ID/digest; tên artifact, workflow_run.head_sha và head_branch đúng merge SHA/main; chưa hết hạn tại closeout. Không tải/giải nén ZIP, không tự hash ZIP hoặc kiểm đếm từng raw XML test; số đếm lấy từ runner logs.

### HTTPS/SQL sau review — provenance và raw oracle

[Receipt](runs/3eef0b45d2ace12ac809feb00b6b7992faf96c8f/receipt.json). Lượt chạy **10/10 PASS**, 0 failed/skipped, source `3eef0b45d2ace12ac809feb00b6b7992faf96c8f`, backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, tag `AD05A-3FB1E2DAB0`, trusted HTTPS Development, WEB5 + Desktop API, WEB6 disabled, Windows 11 x64 build 26300, SDK 10.0.404, runtime 10.0.15, SQL Server 2019 Express LocalDB 15.0.4382.1 schema13. Đọc lại raw logs tại merge SHA, tính lại SHA-256 **5/5 files** khớp receipt; đủ 10 PASS markers. SQL oracle sau dispatch và recover giống từng byte.

| Mốc SQL | Số lượng tồn | Giá trị tồn | Receipt operations COMMITTED của tag | Stock / valuation của tag |
| --- | ---: | ---: | ---: | ---: |
| [Before](runs/3eef0b45d2ace12ac809feb00b6b7992faf96c8f/oracle-before.txt) | 23.0002 | 57.5006 | 0 | 0 / 0 |
| [Dispatch](runs/3eef0b45d2ace12ac809feb00b6b7992faf96c8f/oracle-dispatch.txt) | 26.0003 | 65.0009 | 3 | 1 / 1 |
| [Recover](runs/3eef0b45d2ace12ac809feb00b6b7992faf96c8f/oracle-recover.txt) | 26.0003 | 65.0009 | 3 | 1 / 1 |

Create `7d0c063b-0244-42c0-9b8c-46a8678be6b5`, Update `75a57bad-445b-4b08-ac27-dba3d9bcfd80`, Post `13e57fe4-3a63-465a-9562-0814f0a2720b`: UUID, fingerprint, target/result khớp giữa dispatch và SQL; cả ba COMMITTED. Phiếu 7 Posted, rowversion `0000000000048C11`, dòng 11, stock/valuation entry 14. Tăng đúng 3.0001 đơn vị, 7.5003 giá trị một lần; recovery từ tiến trình mới không gửi lại Post. Probe kiểm duplicate product, stale original rowversion, offset list/detail, read-only actor và origin fence.

[Compare SQL source với merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/3eef0b45d2ace12ac809feb00b6b7992faf96c8f...ae48da0d87848048210277dc47b5b9ab61790fcb) chỉ có docs/evidence. Không gắn nhãn lượt SQL là chạy trực tiếp tại merge SHA; closeout không tự chạy lại Host/LocalDB.

### Ranh giới closeout và handoff

- F01/P2: trước khi reserve/dispatch Post, kiểm bound decimal(28,4) trên tổng giá trị đã làm tròn từng dòng. Core regression chặn overflow một dòng và overflow tổng với 0 reserve/dispatch; ca đúng limit vẫn được dispatch. Nháp local/server vẫn lưu được; server quyết định tồn kho, giá vốn và kết quả Post. Sau dispatch không clear UNKNOWN bằng HTTP validation error.
- G-AD-05A-01..03 đóng trong phạm vi A theo lớp bằng chứng đã nêu: Nested ProDataGrid chính thức 12.2.0, inline product lookup, quantity/unitCost, sản phẩm duy nhất, stable LineId, offset paging, local/server draft, original rowversion, paired SQLite draft/journal, WEB5 exact identity, persist-before-dispatch và không auto resend. Certified NOT_EXECUTED cho existing receipt vẫn yêu cầu đọc lại baseline qua restart. Expired outcome, unsupported capability và certified NOT_EXECUTED có ca Core/API (không phải live SQL của lượt này).
- Native Goods Receipt interaction/active IME NOT_RUN; startup/shutdown smoke không chứng minh đầy đủ IME, UIA, screen reader hoặc mixed DPI. Native Sales interaction/IME vẫn NOT_RUN; AD-01B giữ IN_PROGRESS cho mixed DPI/đổi màn hình vật lý. B NOT_REQUESTED; không xác nhận production readiness hoặc phát hành rộng.
- AD-05B — Inventory đọc theo quyền là bước tiếp theo, NOT_STARTED; balance/stock-card, filter, offset pagination, session/generation fence, loading/empty/error, server-authoritative stock/cost. Không triển khai AD-05B trong closeout này.
- Closeout chỉ thay docs/evidence, roadmap và acceptance matrix; không sửa runtime, backend pin, package lock hoặc frozen corpus. Main Full CI trên đây thuộc merge SHA của PR #14, không phải commit closeout tài liệu.
