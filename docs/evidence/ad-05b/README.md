# AD-05B — Hồ sơ kiểm chứng Inventory

- Base client `3403d4e23063e09a4563258ef7bb294486fc47aa`, `origin/main` tại lúc fetch. Nhánh `codex/ad-05b-inventory` trong checkout hiện tại.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Contract lock](../../../backend-contract.lock.json).
- [Blueprint](../../roadmap/implementation-roadmap.md#ad-05b--inventory) · [Kế hoạch](../../superpowers/plans/2026-12-03-ad-05b-inventory.md) · [Gate](../../development/build-and-release.md#ad-05b--inventory) · [Probe HTTPS và SQL](../../../tools/ad-05b-live/README.md).

| Ca | Kiểm chứng |
| --- | --- |
| G-AD-05B-01 | API giữ decimal/count/UTC đúng contract và kiểm phạm vi của phản hồi. Headless kiểm filter, offset, giá trị máy chủ và khoảng ngày. Probe so với SQL, gồm trang 200, trang rỗng, biên ngày một tick và quyền tách theo endpoint. |
| G-AD-05B-02 | Headless kiểm hủy và loại kết quả muộn khi đổi filter/actor/quyền hoặc rời trang, lỗi mạng và truy cập tab soạn thảo trong lúc chờ đọc. Probe đối chiếu số dư và thẻ kho trước/sau Post tổng hợp. |

Mở **Tồn kho** hoặc nhấn **Ctrl+8**. Có thể tra **Số dư tồn kho** theo ID kho, ID sản phẩm hoặc mã/tên. **Thẻ kho** cần cả hai ID để người có quyền đọc thẻ kho có thể tra cứu mà không phụ thuộc quyền danh mục. Biên ngày dùng UTC+07:00 và bao gồm đến tick cuối của ngày kết thúc. Cột ghi sổ giữ thời điểm UTC của máy chủ, còn thời điểm nhận kết quả hiển thị UTC+07:00. Khi quay lại màn hình, client tải trang đầu của bộ lọc hiện tại. Nút **Tra cứu** làm mới ngay tại trang hiện hành nếu bộ lọc giữ nguyên.

Các nền tảng chạy package startup/shutdown được ghi riêng với tương tác Inventory và IME native. A xác minh qua gate trong PR. B **NOT REQUESTED**.

## HTTPS và SQL

**11/11 ca Inventory đạt**, 0 lỗi, 0 bỏ qua, tại source `4bf3f49af2638707f4b1ce011057a1261536845c`. Pha chuẩn bị chứng từ tổng hợp đạt thêm 10/10 marker AD-05A. Host Kestrel Development chạy HTTPS localhost trên Windows 11 Home Single Language x64 build 26300, .NET 10.0.15, SQL Server 2019 Express LocalDB x64 15.0.4382.1 schema13. [Receipt, SHA-256, lệnh và số đếm](runs/4bf3f49af2638707f4b1ce011057a1261536845c/receipt.json).

- Bộ lọc, số dư, giá trị, bình quân và các trang offset khớp SQL. Thẻ kho giữ thứ tự và biên UTC đến bảy chữ số thập phân. [Baseline](runs/4bf3f49af2638707f4b1ce011057a1261536845c/baseline.txt).
- Kho 1 và sản phẩm 1 tăng `29.0004 → 32.0005` đơn vị và `72.5012 → 80.0015` sau một Post tổng hợp. Thẻ kho có đúng một biến động mới, khớp sổ và valuation SQL. [SQL trước](runs/4bf3f49af2638707f4b1ce011057a1261536845c/oracle-before.txt) · [SQL sau](runs/4bf3f49af2638707f4b1ce011057a1261536845c/oracle-after.txt) · [Lượt đọc lại](runs/4bf3f49af2638707f4b1ce011057a1261536845c/after-post.txt).
- Actor thử có riêng quyền đọc thẻ kho nhận dữ liệu thẻ kho và HTTP 403 ở số dư, phiếu nhập, sản phẩm. Sau thu hồi quyền trong fixture, cả hai API Inventory trả HTTP 403. [Grant](runs/4bf3f49af2638707f4b1ce011057a1261536845c/card-only.txt) · [Revoke](runs/4bf3f49af2638707f4b1ce011057a1261536845c/revoked.txt).

## Review

Review độc lập đối chiếu API và vòng đời view model. Hai phát hiện đã xử lý gồm thông báo lỗi cho bộ lọc UTF-16 sai và mở lại phân trang khi request đã bị thay mà transport còn chờ. Ca Headless qua shell kiểm có thể soạn ở tab Dock trong lúc request cũ còn pending. Runtime và CI trên HEAD của PR được ghi trong PR description; lượt HTTPS/SQL gắn đúng SHA của probe đã chạy.

## Closeout 2026-12-03

**AD-05B: DONE trong phạm vi A.** [PR #15 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/15) ngày 03/12/2026 (08:57 ICT); final PR HEAD `b4843ee765bd31ce8b9c4d82278688ae67bb5c20`, main merge SHA `65222b8c0cb92ddfdeb95d56151ee6e0d7d599a4`. Review độc lập trên final PR HEAD kết luận MERGE READY, không có finding mới cần comment. PR Full CI 10/10; [compare PR HEAD với merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/b4843ee765bd31ce8b9c4d82278688ae67bb5c20...65222b8c0cb92ddfdeb95d56151ee6e0d7d599a4) có 0 file thay đổi. Main Full CI được kiểm chứng riêng dưới đây.

### Main Full CI — push/main, exact merge SHA

| Workflow | Kết quả cuối | Attempt |
| --- | --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827669) | 1/1 | 1 |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827507) | 3/3 | 1 |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827475) | 3/3 | 1 |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827623) | 3/3 | 1 |

Tổng **10/10 jobs success**; metadata của cả bốn run xác nhận event push, branch main, head SHA đúng merge, attempt 1. Foundation validator và whitespace PASS (794 files, 492 text files, 496 local links, 18 roadmap increments tại merge). Đối chiếu log cả 10 jobs:

| Suite | Windows x64 | Linux x64 | macOS arm64 |
| --- | ---: | ---: | ---: |
| Tooling | 45/45 | 45/45 | 45/45 |
| Contract | 75/75 | 75/75 | 75/75 |
| Nested spike Headless | 142/142 | 142/142 | 142/142 |
| API | 282/282 | 282/282 | 282/282 |
| Core | 82/82 | 82/82 | 82/82 |
| Platform | 40/40 | 40/40 | 40/40 |
| Desktop Headless | 114/114 | 114/114 | 114/114 |
| Tổng | 780/780 | 780/780 | 780/780 |

Runtime 518/518, xUnit 735/735 mỗi RID; zero errors/failed/skipped/not run trong xUnit. Locked Release runtime build 0 warning/0 error; boundary validator 5 net10.0 projects, 7 directed edges. Corpus 187 files, 57 method/path, missing=0, extra=0, duplicates=0. Kestrel OpenAPI capture và X11-specific steps chạy trên Linux; OS-conditional skipped steps không phải skipped test cases. Runtime package startup/shutdown ngoài checkout PASS trên cả ba RID.

| RID | Runtime job | Artifact ID — SHA-256 ZIP theo metadata và upload log |
| --- | --- | --- |
| win-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827623/job/143944941195) | [15676656156](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827623/artifacts/15676656156) — `0ddce095cda148332acd00589beeb028095522899360828eb47bb6defc81a0ec` |
| linux-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827623/job/143944941187) | [15676746111](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827623/artifacts/15676746111) — `0ddf77f6be6940e72da41b91a8d27d6b4c108fa077e82514b6012af58fee8a1f` |
| osx-arm64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827623/job/143944940779) | [15677650429](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827623/artifacts/15677650429) — `d22ac467c74b8db5d6d040cb153d06a76d5e72851215737fc0607ebc70c2c810` |

Artifact metadata và upload log khớp ID, size và digest; tên artifact, workflow_run.head_sha và head_branch đúng merge SHA/main; chưa hết hạn tại closeout. Không tải/giải nén ZIP, không tự hash ZIP hoặc kiểm đếm từng raw XML test; số đếm lấy từ runner logs.

### HTTPS/SQL — provenance và raw oracle

[Receipt](runs/4bf3f49af2638707f4b1ce011057a1261536845c/receipt.json): **11/11 PASS** Inventory (baseline 6, after-post 3, card-only 1, revoked 1), 0 failed/skipped; thêm 10/10 PASS markers của AD-05A dùng tạo fixture. Review PR đã tính lại SHA-256 từ bytes gốc của 8/8 raw files, khớp receipt; đối chiếu PR HEAD với merge SHA xác nhận các bytes được giữ nguyên. Source thực chạy `4bf3f49af2638707f4b1ce011057a1261536845c`, backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, tag `AD05A-C4E3C4FDA0`. Kestrel trusted HTTPS Development, WEB5 + Desktop API, WEB6 disabled; Windows 11 x64 build 26300, SDK 10.0.404, runtime 10.0.15, SQL Server 2019 Express LocalDB 15.0.4382.1 schema13.

| Mốc SQL (kho 1, sản phẩm 1) | Số lượng tồn | Giá trị tồn | Giá vốn bình quân | Dòng ledger |
| --- | ---: | ---: | ---: | ---: |
| [Before](runs/4bf3f49af2638707f4b1ce011057a1261536845c/oracle-before.txt) | 29.0004 | 72.5012 | 2.50000690 | 15 |
| [After Post](runs/4bf3f49af2638707f4b1ce011057a1261536845c/oracle-after.txt) | 32.0005 | 80.0015 | 2.50000781 | 16 |

Kho 2 giữ nguyên. 15 dòng trước Post không đổi; thêm đúng một GoodsReceipt movement (LedgerId 17, DocumentId 10, GR0000000010), 3.0001 đơn vị và 7.5003 giá trị. Probe so với SQL trên dữ liệu hai kho, offset pages, trang ngoài biên, biên UTC đến một tick, grant stock-card riêng và revoke. [Compare SQL source với merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/4bf3f49af2638707f4b1ce011057a1261536845c...65222b8c0cb92ddfdeb95d56151ee6e0d7d599a4) chỉ có docs/evidence/roadmap và cleanup một ca Headless; runtime, API, probe và backend pin không đổi. Không gọi lượt SQL là chạy trực tiếp tại merge SHA; closeout không tự chạy lại Host/LocalDB.

### Ranh giới closeout và handoff

- G-AD-05B-01/02 đạt phạm vi A theo lớp C/H/I và U/API/H/I tương ứng: balances/stock-card đọc độc lập theo quyền; warehouse/product ID, search, UTC+07 calendar bounds, strict decimal/Int64/UTC, offset pagination, loading/empty/error/data time; cancel và loại response cũ khi đổi filter/actor/session/read capability hoặc rời trang; không khóa input tại tab chứng từ; đọc lại sau Post đối chiếu SQL. Không có Inventory write, cache authoritative hay tính lại giá vốn phía client.
- Probe thực tế kiểm request page size 200 nhưng fixture dưới 200 dòng mỗi query; không chứng minh một trang chứa đủ 200 dòng hoặc capacity production. Live revoke đăng nhập lại sau thu hồi; API/Headless kiểm denial và loại response đến muộn khi quyền trong session đổi. Không suy rộng thành live mid-session revoke test.
- Native Inventory, Sales và Goods Receipt interaction/active IME NOT_RUN; package smoke không chứng minh đầy đủ native input, accessibility hoặc mixed DPI. AD-01B vẫn IN_PROGRESS cho mixed DPI/đổi màn hình vật lý. B NOT_REQUESTED; không xác nhận production readiness hay phát hành rộng.
- Bước tiếp theo theo roadmap: AD-06 — In và xuất tài liệu (NOT_STARTED). Cần chốt nguồn snapshot/PDF và license; canonical PDF phía server cần endpoint/backend deliverable mới, không có trong 57 routes đã ghim. Có thể kiểm chứng PDF fixture và OS viewer trong phạm vi được giao, không coi đó là canonical business print hoặc bản in vật lý đã đạt.
- Closeout chỉ sửa docs/evidence, roadmap và acceptance matrix; không sửa runtime, backend pin, package lock hay frozen corpus. Main Full CI 10/10 ở trên thuộc merge SHA của PR #15, không phải commit closeout tài liệu.
