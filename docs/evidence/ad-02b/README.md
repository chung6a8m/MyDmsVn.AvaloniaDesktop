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

## Closeout 2026-12-02

**DONE — nền tảng A, phạm vi AD-02B.** [PR #9](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/9) đã merge. Final PR HEAD `bf617aa15d931de0ae37d887e8de0ad816778363`; merge HEAD `8f43bac82043eea8c80dd25a40b44e87f096a305`. Compare final PR HEAD với merge HEAD không có file thay đổi. Review vòng 3 ghi MERGE READY, F9-01/F9-02/F9-03 FIX VERIFIED; ba inline thread vẫn chưa được đánh dấu resolved trên GitHub (không phải review finding mới). Xem [toàn bộ conversation PR #9](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/9).

### Main CI (push, exact merge SHA)

| Workflow | Kết quả |
| --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46843477443) | 1/1 job |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46843477408) | 3/3 jobs |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46843477341) | 3/3 jobs |
| [Runtime/recovery](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46843477210) | 3/3 jobs |

Tổng 10/10 jobs success. Đọc log của cả ba runtime jobs: mỗi RID 189/189 API, 16/16 Core, 25/25 Platform, 45/45 Headless = 275/275, zero errors/failed/skipped/not-run. Locked Release build và packaged startup/shutdown ngoài checkout thành công. Foundation, contract và Nested jobs đều success; các bước Kestrel capture và X11 có điều kiện chỉ chạy trên Ubuntu. Không coi conditional skip của bước workflow là test đã chạy trên OS khác.

| RID | Runtime job | Artifact ID (SHA-256 của ZIP CI, theo metadata và upload log) |
| --- | --- | --- |
| win-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46843477210/job/143329725822) | 15585681190 — `72a0c3cf23e064626a72777dee32bbdbe1294aae9f32837bc37da9a5fa6510c4` |
| linux-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46843477210/job/143329725163) | 15586155236 — `eb22e7d46bc4996880b62eaa8708795811bbfa346a263ed4c476f016e4efcfc3` |
| osx-arm64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46843477210/job/143329726073) | 15585729388 — `05c28e08328ef209d278bc9e59a5314b2201a06b15da8fd01680ab0174c1a15c` |

Artifact ZIP của main chưa được tải/giải nén độc lập trong closeout; hash trên là hash GitHub báo, không phải hash tự tính. PR HEAD `bf617aa1` có 10/10 jobs và 395/395 local theo PR, trong đó 45 tooling + 75 contract + 189 API + 16 Core + 25 Platform + 45 Headless; không chuyển kết quả local thành một lượt chạy trên main.

### HTTPS/SQL — evidence theo đúng source

Đã đọc trực tiếp và giải nén hai ZIP lưu trong repo, đối chiếu client/backend commit, danh sách 10 scenario và các số đếm receipt (không chạy lại Host/LocalDB, không tự tính lại SHA-256 archive trong lượt closeout này). Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`.

| Client SHA | Cases | Before / blocked | Sau lost ACK | Sau crash/recovery |
| --- | --- | --- | --- | --- |
| [9fbe45a8](runs/9fbe45a81b14e6a72adef70942792dd12f0d6966/win-x64/receipts.zip) | 10/10, 0 fail/skip | (2,4,2,0) | (3,6,3,0) | (4,8,4,0) |
| [109c24b1](runs/109c24b14875c6b3b0fa972704d0364158b5459f/win-x64/receipts.zip) | 10/10, 0 fail/skip | (0,0,0,0) | (1,2,1,0) | (2,4,2,0) |

Thứ tự scalar: SalesReceipts, SalesReceiptLines, WebOperationJournal, StockLedger. Mỗi lượt tạo đúng hai draft bốn dòng, hai journal, không post tồn kho. Journal không đọc được chặn dispatch; khác actor giữ fence, actor gốc settle COMMITTED qua GET không POST lại; intent chưa thấy vẫn pending. Review vòng 2 ghi hash ZIP/receipt đã đối chiếu độc lập. Diff `109c24b1..bf617aa1` chỉ thay SampleEditorViewModel, ConnectionTests và hồ sơ/receipt, không thay Core recovery, SQLite, API hoặc probe. Vì vậy dùng evidence SQL lịch sử cho phạm vi unchanged, không ghi SQL PASS trên final PR/main SHA.

### Ranh giới closeout và handoff

- Certified NOT_EXECUTED, timeout/cancel/401/5xx, stale rowversion và SQLITE_FULL có fault-injection/storage evidence; SQL thật cho các nhánh này NOT_RUN. Không claim toàn bộ ma trận ở lớp I. Native UI editor/IME, accessibility và mixed DPI không thuộc claim của AD-02B. B NOT_REQUESTED.
- Draft và journal SQLite không mã hóa; OS scope là giới hạn bảo vệ, credentials chỉ trong RAM. Raw text chưa commit khi persistence lỗi chỉ được bảo toàn trong RAM trong tiến trình, có close guard; không claim crash bảo toàn nội dung chưa persist.
- AD-01B vẫn IN_PROGRESS do mixed DPI/đổi màn hình vật lý; lifecycle phục vụ AD-02B đã có evidence. Không đóng AD-01B hoặc đổi dependency. AD-03A dùng coordinator cho Product Catalog thực, bao gồm capability/kind, original rowversion, conflict, lost ACK và exact recovery/readback trên backend pin. AD-04A/04B sở hữu Sales editor/server draft/posting.
- Không thay runtime, backend pin, contract corpus, quyền, feature flags hoặc production readiness trong closeout. [Ma trận](../../testing/acceptance-matrix.md#ad-02b--durable-draft-và-recovery) giữ phân lớp evidence; roadmap là authority trạng thái increment.
