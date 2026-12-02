# Hồ sơ kiểm chứng AD-03B

AD-03B bổ sung Khách hàng, Kho và Nhân viên cho các luồng Sales và Goods Receipt sau này. Hồ sơ theo dõi [blueprint](../../roadmap/implementation-roadmap.md#ad-03b--customer-warehouse-và-employee) và [ma trận nghiệm thu](../../testing/acceptance-matrix.md#ad-03b--customer-warehouse-employee).

Bản thử sản phẩm B là **NOT REQUESTED**. Kiểm tra giao diện ở lớp Headless và smoke đóng gói được ghi riêng với probe tích hợp HTTPS/SQL.

## Gate local trên Windows

Commit triển khai `0209526543c64ce0030265d202f492be7d386a57` từ main `2bd01df6c185d5bffaa46ceab03979714ec2e6ad`. Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Windows 11 AMD64 build 26300, SDK 10.0.404, .NET 10.0.15, Python 3.14.1 và xUnit v3 runner 3.2.2. [Lệnh chạy và hướng dẫn sử dụng](../../development/build-and-release.md#ad-03b--khách-hàng-kho-và-nhân-viên).

| Gate | Kết quả |
| --- | --- |
| Repository validator và Git whitespace, gồm `git show --format= --check HEAD` | PASS |
| AD-00A tooling, corpus và route inventory | 45/45, 187 blobs đúng hash và 57 method/path pairs |
| AD-00A locked restore và xUnit contract | 75/75 |
| Runtime boundaries, restore solution locked và Release build | 5 project, 7 cạnh dependency, 0 cảnh báo và 0 lỗi build |
| API | 218/218, gồm 19 ca AD-03B |
| Core | 36/36, gồm 20 ca AD-03B |
| Platform | 25/25 |
| Avalonia Headless | 77/77, gồm 7 ca AD-03B |
| Package `win-x64` self-contained | Startup và shutdown ngoài checkout, exit 0, notices của 37 package |

Tổng 476 test được thực thi, 0 lỗi và 0 bỏ qua. Báo cáo xUnit dùng `tools/verify-test-results.py --require-nonzero --allow-skipped 0`. Các ca Headless kiểm tra binding ba tab, field riêng, permission, xung đột, tra ID inactive/missing, dữ liệu cách ly theo actor và liên kết kết quả đối soát.

Archive Windows SHA-256 `2dc54593b017260016950498ddd23636be6c00cc57b717608daa10ac6f9b9160`. Lockfile ứng dụng SHA-256 `4580ef2ccd1c17638cbbce16083ed9781b7847eaff8727be11aac22015350da2`. Raw startup receipt SHA-256 `e4bd30fba9a22ef389bb7af18c239072c0db04315433747852de80844970a54a`. Ca native local chỉ chạy startup/shutdown.

## HTTPS và SQL
-03B đạt 33/33 ca và hồi quy Product đạt 9/9 ca trên hai fixture Development riêng. SQL oracle đối chiếu từng danh mục, exact recovery và ca thu hồi quyền. [Hồ sơ và receipt](HTTPS-SQL.md).

## Review và CI

Review độc lập phát hiện dialog đổi tài khoản có thể xóa snapshot của editor sạch đang chờ đối soát ở danh mục khác. Shell giờ chỉ bỏ nội dung của editor đã xác nhận có thay đổi. Ca Headless chứng minh editor chờ đối soát trở lại đúng tài khoản và chỉ khép lại khi operation ID khớp.

CI theo branch chạy kiểm tra repository, contract, spike AD-00D, runtime Headless và package smoke trên ba RID. PR ghi trạng thái theo HEAD. [CI nhánh AD-03B](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions?query=branch%3Acodex%2Fad-03b-catalog).

### Findings trên PR #11

- Kết quả đã xác nhận COMMITTED được giữ trong tiến trình ứng dụng theo hồ sơ kết nối, tài khoản và danh mục cho đến khi đọc chi tiết thành công. Lần ghi mới vẫn có thể thực hiện khi ID cũ còn chờ đọc. Một lần đọc lại thất bại chuyển ID đó xuống cuối danh sách để người dùng vẫn có thể thử các ID khác. Nút đọc lại hiển thị ID sẽ được đọc.
- Hai ca hồi quy Headless tái hiện lỗi trước bản sửa. Một ca giữ ID A sau khi B ghi và đọc thành công, rồi đọc lại A khi quay về đúng tài khoản. Ca còn lại xác nhận một ID tiếp tục lỗi không chặn việc đọc ID sau. Các lần đọc lại không phát sinh mutation.
- Hồ sơ HTTPS/SQL lưu stdout gốc và kết quả truy vấn chỉ đọc bổ sung trên hai fixture gốc, gồm ID, kind, target, result và lý do của terminal audit. [Hồ sơ và hash](HTTPS-SQL.md).

Sau review, validator, whitespace, corpus và route inventory đạt. Tooling 45/45, contract 75/75, API 218/218, Core 36/36 và Platform 25/25 ở lượt kiểm tra trước thay đổi cuối chỉ chạm khả năng đọc lại trong UI. Avalonia Headless trên source cuối `9b8725c0b86293660b376cba797a7d887f9bf37e` đạt 79/79. Không lỗi hoặc bỏ qua. Windows 11 x64 build 26300 startup/shutdown ngoài checkout đạt trên chính source này. Archive SHA-256 `f0a541ff680c8b769113a6ce101b6f622cbb8a87bd9a3368dd864bfaefb4dbe8`, raw receipt SHA-256 `5a1e471e36e695be93483d221cc903490928668e5006970e36a353b6cdc043bb`.

[CI trên HEAD PR #11](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/11/checks).

## Closeout 2026-12-02

**DONE — phạm vi A của AD-03B, Customer, Warehouse và Employee Catalog.** [PR #11](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/11) đã merge tại final PR HEAD `a243b2e39c82b92bc0557b312eced5bd9f439125`; main merge commit `6defb9997d261d8f999b2893ddd85db61a01483c`. [Compare PR HEAD với merge HEAD](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/a243b2e39c82b92bc0557b312eced5bd9f439125...6defb9997d261d8f999b2893ddd85db61a01483c) không có file thay đổi. [Review vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/11#pullrequestreview-6150991609) ghi MERGE READY; F11-01 FIX VERIFIED, F11-02 EVIDENCE VERIFIED, cả hai thread resolved, không còn finding mở. [Checkpoint sau merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/11#issuecomment-7346275326) ghi trạng thái 9/10 khi job Contracts macOS còn queued; kết quả cuối ở dưới thay thế checkpoint đó.

### Main Full CI (push, exact merge SHA)

| Workflow | Kết quả cuối |
| --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836153) | 1/1 job |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836194) | 3/3 jobs, attempt 2 |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836183) | 3/3 jobs |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836169) | 3/3 jobs |

Tổng **10/10 jobs success**, không còn job pending, failed hoặc cancelled trong kết quả cuối. Workflow Contracts attempt 2 hoàn tất; [macOS job cuối](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836194/job/143487409911) chạy đúng merge SHA, 45 tooling, 75 contract, 187 corpus files, 57 cặp method/path, missing=0, extra=0, duplicates=0. Đọc log Contracts cả ba OS, Kestrel capture chỉ chạy trong Ubuntu job. Không tính attempt cũ còn queued là PASS.

| Suite | Windows x64 | Linux x64 | macOS arm64 |
| --- | ---: | ---: | ---: |
| Tooling | 45/45 | 45/45 | 45/45 |
| Contract | 75/75 | 75/75 | 75/75 |
| Nested spike Headless | 142/142 | 142/142 | 142/142 |
| API | 218/218 | 218/218 | 218/218 |
| Core | 36/36 | 36/36 | 36/36 |
| Platform | 25/25 | 25/25 | 25/25 |
| Runtime Avalonia Headless | 79/79 | 79/79 | 79/79 |
| Tổng | 620/620 | 620/620 | 620/620 |

Runtime 358/358 mỗi RID, zero errors/failed/skipped/not run; locked Release build 0 warning/0 error, package startup/shutdown ngoài checkout PASS. Foundation validator và whitespace PASS; Nested qualification là spike riêng, không suy rộng sang Catalog native interactive. Các bước theo OS được skip có chủ đích (Kestrel capture và X11-specific checks) không phải test case bị bỏ qua trong các suite đã chạy.

| RID / runner | Runtime job | Artifact ID — SHA-256 ZIP theo metadata và upload log |
| --- | --- | --- |
| win-x64 / windows-2025 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836169/job/143473130043) | 15604764042 — `a4ee526f7d167ac1aaf4604f4c038a1f42cea31495ce4f6b8f6f29a8892f7f36` |
| linux-x64 / Ubuntu 24.04 X11/Xvfb | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836169/job/143473129642) | 15605062486 — `397548f5a28015b859bc058adb2f9af0c155a1c12602e36c6a574e6eb244c465` |
| osx-arm64 / macOS 15 Apple Silicon | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836169/job/143473130072) | 15604338044 — `1de1e062a4ed80f3bd8f4a148bfc572bf3e18ac829b5d622a75636bbc7d46b64` |

Ba runtime artifact mang đúng merge SHA trong tên; ID và digest metadata khớp upload log, chưa hết hạn tại lần đối chiếu. Closeout không tải/giải nén ZIP, không tự tính hash byte ZIP hoặc đọc lại từng XML test case; test counts ở trên lấy từ log runner trực tiếp. Main CI khác với PR CI 10/10 ở `a243b2e39c82b92bc0557b312eced5bd9f439125` và local Windows theo source đã ghi.

### HTTPS/SQL — provenance và oracle

[Hồ sơ HTTPS/SQL](HTTPS-SQL.md) giữ nguyên lần thực thi trên client `0209526543c64ce0030265d202f492be7d386a57`, backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, Windows 11 x64 build 26300, SDK 10.0.404, .NET/ASP.NET Core 10.0.15, SQL Server 2019 Express LocalDB 15.0.4382.1 x64 schema18, HTTPS localhost với chứng thư tin cậy. Hai fixture tổng hợp riêng, WEB5, Desktop API, master-write-v1 required và catalog-rowversion-v1.

| Entity | HTTPS cases | Target ID | Create / Update / SetActive | Terminal conflict |
| --- | ---: | ---: | --- | ---: |
| Customer | 11/11 | 2 | 1 / 2 / 1 | 1 |
| Warehouse | 11/11 | 4 | 1 / 2 / 1 | 1 |
| Employee | 11/11 | 2 | 1 / 2 / 1 | 1 |
| Product (regression) | 9/9 | 2 | 1 / 2 / 1 | 1 |

AD-03B 33/33, Product 9/9, zero failed/skipped theo receipt/stdout. Review vòng 2 tính lại 5/5 SHA-256 Git blob của [oracle attachments](runs/0209526543c64ce0030265d202f492be7d386a57/oracle-attachments.json), xác nhận 42 dòng PASS khớp danh sách ca; 4 entity, 16 COMMITTED, 4 terminal conflict, 20 operation ID khác nhau và 4 decision ID khác nhau, đúng kind/target/result, rowversion 8 byte, inactive và cờ trường riêng khớp. Hai fixture có deployment epoch riêng. StockLedger=0 ở cả hai fixture. Các số đếm sau recovery và thu hồi quyền không đổi theo receipt.

Lượt SQL read-only bổ sung sau review ngày 02/12/2026 lúc 12:16 UTC được ghi riêng với lần chạy HTTPS gốc lúc 11:58 UTC. Không coi lần đọc bổ sung là lần thực thi HTTPS mới. [Compare integration SHA đến merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/0209526543c64ce0030265d202f492be7d386a57...6defb9997d261d8f999b2893ddd85db61a01483c) cho thấy chỉ docs/evidence, Catalog UI và Headless tests thay đổi; API/Core/SQLite và hai probe giữ nguyên. Review HEAD và merge tree giống nhau. Vì vậy evidence I áp dụng cho phần integration source unchanged; không ghi SQL PASS như một lần chạy mới trên merge SHA, không chạy lại Host/LocalDB trong closeout.

### Ranh giới closeout và handoff

- Ba danh mục có list/search/filter/page/detail, tra ID active/inactive/missing, Create/Update/SetActive và capability/kind/quyền/validation/original rowversion riêng. Cùng Product, 12 Catalog kinds có evidence; giữ origin-wide durable fence, exact resolution và explicit new intent, không tự replay hoặc thay backend pin/feature flags.
- F11-01 giữ danh sách COMMITTED readback theo profile, actor, entity trong cùng tiến trình. Một ID lỗi không làm mất ID khác; retry đọc không dispatch mutation. Đây không phải durable readback queue qua restart. Pending unresolved journal vẫn bền vững; không claim khôi phục editor Catalog chưa lưu qua restart.
- F11-02 có stdout gốc và SQL follow-up thực tế trong hồ sơ, hash và identity đối chiếu độc lập; không suy rộng sang fault injection ngoài các ca đã chạy.
- B **NOT_REQUESTED**; native Catalog interactive, active IME, accessibility và mixed DPI chưa được chứng minh bằng package startup/shutdown. Không mở rộng claim production readiness hay qualification phát hành.
- AD-01B vẫn IN_PROGRESS cho mixed DPI/đổi màn hình vật lý. AD-04A **NOT_STARTED** là increment tiếp theo: Sales editor dùng Nested/ProDataGrid chính thức, inline lookup, line identity, lưu nháp và server draft theo contract; không mở Sales posting thuộc AD-04B.
- Closeout chỉ cập nhật tài liệu, ma trận nghiệm thu và roadmap; không sửa runtime, backend pin, package lock hoặc contract corpus. Commit tài liệu có gate CI riêng; kết quả Main Full CI nêu trên thuộc merge SHA, không phải commit tài liệu mới.
