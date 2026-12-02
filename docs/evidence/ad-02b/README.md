# AD-02B — Hồ sơ kiểm chứng durable draft và recovery

Baseline client là `3e5541a42dee486dace64cda8b658b2458a05924`. Backend giữ pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Kế hoạch](../../superpowers/plans/2026-12-02-ad-02b-recovery.md) · [Lệnh chạy gate](../../development/build-and-release.md#ad-02b--durable-draft-và-recovery).

## Hành vi được kiểm

| Mục | Phạm vi evidence |
| --- | --- |
| Nháp cục bộ | Headless chạy sửa và lưu raw text khi mất kết nối, autosave, lưu tường minh, khôi phục/xóa, lỗi lưu, đóng tab và chuyển actor. Nháp còn khi logout và khởi động lại. Sign-in cùng profile/actor để mở nháp từ lần chạy trước. |
| Bảo toàn journal | SQLite thật kiểm tra SQLITE_FULL, file hỏng, schema mới hơn, migration v1 → v2 và dừng process trước/sau reserve hoặc giữa transaction settle. Hai process/actor tranh một slot theo canonical origin. |
| Admission và transport | Core và API kiểm quyền/capability/epoch mới trước gửi, giữ nguyên rowversion gốc, chặn thiếu journal, đếm mutation sau timeout/cancel/401/5xx, và treo kết quả cũ khi đổi phiên. API có TLS loopback mất ACK sau khi listener nhận body. |
| Recovery | Controlled transport kiểm exact COMMITTED/NOT_EXECUTED và certificate/baseline thay đổi, WEB4 status, WEB5 và Master Write. Giữ pending với lỗi, chứng cứ thiếu hoặc protocol readback chưa hỗ trợ giải quyết. HTTPS/SQL kiểm COMMITTED và 404 thực. |
| Native | Tách process thật để tranh slot và kiểm tra crash. Package smoke chỉ xác nhận startup/shutdown ngoài checkout trên các runner được ghi tại PR. |

Carets, IME, mixed DPI và thao tác editor trên native window chưa được qualification trong increment này. Kiểm chứng tích hợp thao tác ghi Catalog và editor chứng từ đầy đủ thuộc các increment sử dụng coordinator. B là **NOT REQUESTED**.

## Dữ liệu và dependency

- `drafts.sqlite3` lưu raw text trong phân vùng profile + origin + actor. UI nháp mẫu giữ đến khi người dùng xóa. Với hai process cùng sửa một nháp, giao dịch commit sau cùng thắng. Keyring chưa được yêu cầu vì credentials vẫn chỉ ở RAM.
- `pending-operations.sqlite3` lưu identity giới hạn theo HTTPS origin trong thư mục riêng của OS owner, độc lập với XDG trên Linux. Journal dùng SQLite transaction với rollback journal và `synchronous=EXTRA`; trên macOS bật `fullfsync`. Nháp và pending dùng SQLite không mã hóa, dựa trên quyền OS.
- `Microsoft.Data.Sqlite` và `Microsoft.Data.Sqlite.Core` ở `10.0.15`, MIT, package repository commit `8e0f8ed2312954727f8919d7d1c2f78b483b4ee7`. Lockfile ghi SHA-512 content hashes của bốn gói SQLitePCLRaw `2.1.13`, Apache-2.0 theo nuspec, gồm native e_sqlite3. Build phát sinh third-party notices cho RID thực tế. [Lock sản phẩm](../../../src/MyDmsVn.AvaloniaDesktop/packages.lock.json) · [Văn bản Apache-2.0 được lưu kèm](https://github.com/ericsink/SQLitePCL.raw/blob/ed046114d5a30534e13294d94d78eb73de896ad4/LICENSE.TXT).

## HTTPS và SQL

Host Release build từ backend pin, SDK `10.0.404`, runtime .NET và ASP.NET Core `10.0.15`. SHA-256 DLL `1091e9a81e2b43d13f1c9bb5737c1c4fc6574d7e98b01f2a9550b45ff36de87f`. Windows 11 Home Single Language x64 build 26300, SQL Server 2019 Express LocalDB x64 engine `15.0.4382.1`.

Provision một LocalDB instance riêng và schema13 bằng bootstrap cùng pin. Bản sao bootstrap có guard chỉ nhận đúng instance LocalDB thử, tên database riêng và Windows integrated auth khi chuẩn bị `master`. Giữ nguyên DbUp engine, 13 migration, fixture seed và grants của runtime/oracle. Bootstrap xác nhận **13/13** migration và oracle chỉ đọc 17 bảng. Host không đổi source, dùng TLS localhost tin cậy, WEB5 và Desktop API trong Development. Kết nối Host–LocalDB thử dùng `Encrypt=True;TrustServerCertificate=True`; runtime/oracle dùng hai SQL login giới hạn. Master Write và WEB6 dùng mặc định của fixture. [Bootstrap tại backend pin](https://github.com/chung6a8m/MyDmsVn-Vps/tree/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/tests/MyDmsVn.Vps04a.SqlBootstrap).

[Probe hai tiến trình](../../../tools/ad-02b-live/README.md) kiểm tra mất ACK sau commit, đối chiếu actor và 404 của intent chưa thấy. Ca bổ sung dừng tiến trình sau khi transport đã nhận ACK và trước khi adapter settle. Mỗi lần gửi tạo một write journal, một draft Sales hai dòng và zero stock posting. Oracle kiểm tra số lượng tổng hợp cho cả hai lần. Probe cũng chạy ca journal hỏng trước dispatch với zero POST. Certified NOT_EXECUTED, 401/5xx, timeout và SQLITE_FULL dùng các suite có fault injection. Chưa chạy các nhánh này trên backend SQL thật.

## Review PR #9

- F9-01 giữ raw text chưa lưu trong RAM theo đúng scope actor/profile/origin và chứng từ khi mất phiên hoặc đổi scope. Actor gốc có thể mở lại để lưu tiếp hoặc chọn bản cần giữ. Khi SQLite chưa commit, dữ liệu RAM chỉ tồn tại trong tiến trình và ứng dụng cảnh báo trước khi thoát.
- F9-02 đặt commit xóa pending trong cùng khóa với đổi hoặc thu hồi thế hệ phiên. Nếu đổi phiên thắng trước commit, SQLite rollback lần xóa đang chờ. Nếu commit thắng trước, kết quả vẫn được fence khỏi phiên mới.
- [Receipt SQL và native smoke Windows của HEAD được review](runs/9fbe45a81b14e6a72adef70942792dd12f0d6966/win-x64/receipts.zip) giữ nguyên byte gốc để đối chiếu SHA đã ghi trên PR.

- Commit sửa review `109c24b14875c6b3b0fa972704d0364158b5459f` đạt 45/45 tooling, 75/75 contract, 189/189 API, 16/16 Core, 25/25 Platform và 43/43 Headless, 0 lỗi và 0 bỏ qua. Locked Release build 0 lỗi, 0 cảnh báo. Package startup/shutdown đạt trên Windows 11 x64 build 26300. Probe HTTPS/SQL đạt 10/10, oracle `(0, 0, 0, 0) → (2, 4, 2, 0)`, lần journal hỏng không đổi số đếm. [Receipt gốc sau sửa review](runs/109c24b14875c6b3b0fa972704d0364158b5459f/win-x64/receipts.zip).
- F9-03 khôi phục scratch chưa gắn tài khoản khi mở tab trong trạng thái chưa đăng nhập. Tab đang hiển thị lấy scratch theo đúng chứng từ và cất lại khi khôi phục nháp có tài khoản. Hai ca Headless dùng cùng workspace để kiểm nội dung/dirty state khi mở lại tab, gồm lượt sửa tiếp scratch và chuyển qua nháp của tài khoản thứ hai.
