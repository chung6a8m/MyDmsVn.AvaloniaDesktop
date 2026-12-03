# AD-08 — Quản trị Security

## Kế hoạch thực thi

1. Đối chiếu OpenAPI và source backend pin với 12 kind. Viết test wire cho request/revision và test Core chặn quyền bị thu hồi hoặc baseline cũ.
2. Thêm các intent typed, adapter qua SessionClient và flow preview/apply. Dùng journal chung, proof ngẫu nhiên, admission từ server và resolution chính xác.
3. Mở trang Security từ shell. Hiển thị users, roles, catalog và quyết định quyền hiện tại. Xác nhận mutation, duyệt preview và xử lý kết quả chưa xác định trong cùng trang.
4. Review diff, chạy validator, AD-00A, runtime và probe HTTPS/SQL riêng. Ghi kết quả theo SHA, kèm hướng dẫn quyền tối thiểu và liên kết PR.

Baseline client `8b324b76d03c5624c9b9b9882247042c31e77228`. Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Phạm vi theo [blueprint](../../roadmap/implementation-roadmap.md#ad-08--security-administration) và [ma trận kiểm chứng](../../testing/acceptance-matrix.md#ad-08--security-admin).

## Hướng dẫn và quyền tối thiểu

Mở **Quản trị quyền** bằng `Ctrl+9` sau khi đăng nhập đúng hồ sơ HTTPS. Dùng các danh sách do server trả về để chọn đối tượng và revision. Khi chuẩn bị thao tác, kiểm tra đối tượng, hành động và giá trị hiển thị, rồi xác nhận. Khi nhập quyền, chọn đúng đối tượng, dán JSON và xem danh sách bổ sung do server tính trước khi bấm áp dụng. Thay nội dung hoặc đối tượng cần xem trước lại.

| Công việc | Quyền |
| --- | --- |
| Tra quyết định quyền của actor đang đăng nhập | Phiên hợp lệ và khóa quyền trong catalog của backend |
| Xem danh mục khóa quyền | `Security.Permissions.Read` |
| Đọc người dùng, sửa thông tin, trạng thái, mật khẩu, quyền trực tiếp hoặc nhập quyền người dùng | `Security.Users.Manage` |
| Đọc vai trò, sửa tên, trạng thái, quyền hoặc nhập quyền vai trò | `Security.Roles.Manage` |
| Đổi membership từ Desktop | `Security.Users.Manage` để ghi và `Security.Roles.Manage` để lấy baseline vai trò |
| Đối soát một thao tác đã gửi | Quyền quản trị đúng loại của thao tác và cùng actor, origin, deployment epoch |

Quyền xem danh mục độc lập với quyền quản trị. Server quyết định quyền và revision tại thời điểm ghi. Client chỉ cho ghi khi operation context công bố đúng kind qua `master-write-v1`. Danh sách 12 kind và các tham số ở [runbook backend đã pin](../../../contracts/backend/docs/runbooks/master-write-recovery.md#security-coverage).

Nếu trạng thái chưa rõ, chọn **Đối soát thao tác** và kiểm tra kết quả. Một lỗi HTTP hoặc quyền bị thu hồi có thể làm mất khả năng kiểm tra trong lúc journal vẫn giữ khóa ghi của origin. Khi server chứng nhận lần gửi cũ chưa thực thi, xác nhận kết quả để ứng dụng kiểm tra baseline hiện tại và giải phóng đúng khóa. Mọi thao tác tiếp theo cần được soạn và xác nhận riêng.

Mật khẩu và JSON nhập quyền chỉ dùng trong phiên nhập liệu và request. Pending journal chứa kind và danh tính thao tác với proof ngẫu nhiên, không chứa dữ liệu nhập. Chẩn đoán UI dùng trạng thái hoặc mã lỗi rút gọn.

Các bước tái lập fixture HTTPS/SQL và cách chạy oracle ở [probe AD-08](../../../tools/ad-08-live/README.md).

B **NOT REQUESTED**. Kiểm chứng thao tác GUI Security native **NOT RUN**. Smoke gói chỉ kiểm chứng khởi động và thoát.

## Kiểm chứng HTTPS và SQL

Lượt chuẩn **20/20 PASS**, 0 failed/skipped, tại source `b55eca32e06df794c53d715dea1994422d454cd1`. Backend Kestrel Development chạy HTTPS localhost tin cậy trên Windows 11 Home Single Language x64 build 26300, SDK 10.0.404, .NET 10.0.15, SQL Server 2019 Express LocalDB 15.0.4382.1, schema18. Desktop API và WEB5 bật, yêu cầu `master-write-v1`, WEB6 tắt. [Lệnh, source, hash backend và probe, 10 raw log hashes](runs/b55eca32e06df794c53d715dea1994422d454cd1/receipt.json).

| Phần | Kết quả |
| --- | --- |
| Dispatch | 16/16. Cả 12 kind ghi và trả revision, hai preview đọc, xung đột revision trước dispatch, mất ACK cho import và mật khẩu. Hàng và bytes SQLite không có hai mật khẩu thử hoặc JSON import dạng gốc/escape. [Log](runs/b55eca32e06df794c53d715dea1994422d454cd1/dispatch.txt) |
| Recover | 2/2. Actor hoặc proof khác giữ pending. Tiến trình mới chỉ đọc cùng kết quả đã commit và giải phóng đúng record. [Log](runs/b55eca32e06df794c53d715dea1994422d454cd1/recover.txt) |
| Revoke | 1/1. Thu hồi quyền quản trị trong phiên đang mở chặn ý định mới trước khi gửi. [Log](runs/b55eca32e06df794c53d715dea1994422d454cd1/revoke.txt) |
| Race | 1/1. Bump revision sau admission làm server trả HTTP 409. Client giữ pending. Oracle tìm đúng UUID thấy 0 committed và 0 terminal. [Log](runs/b55eca32e06df794c53d715dea1994422d454cd1/race.txt) · [Oracle UUID](runs/b55eca32e06df794c53d715dea1994422d454cd1/oracle-race-exact.txt) |
| Oracle | 12/12 khớp kind, UUID và result ID. 12 dòng audit. Số liệu bất biến qua recover, revoke và race. [Baseline](runs/b55eca32e06df794c53d715dea1994422d454cd1/oracle-before.txt) · [Sau dispatch](runs/b55eca32e06df794c53d715dea1994422d454cd1/oracle-dispatch.txt) |

Một probe tạm chạy riêng trên cùng source runtime, ngoài bộ 20 ca, dừng một thao tác thử trước khi gửi HTTP. SQL oracle riêng kiểm baseline và số hàng. Operator kiểm `INDETERMINATE`, ghi chứng nhận `VerifiedPreDispatchStop` gắn với hash của trace dừng trước khi gửi, rồi kiểm lại đúng `NOT_EXECUTED`. Một tiến trình client khác nhận đúng chứng nhận, lấy baseline có quyền và giải phóng pending với 0 mutation gửi lại. [Receipt và 6 raw log hashes](runs/b55eca32e06df794c53d715dea1994422d454cd1-operator-supplemental/receipt.json).

## Review và kiểm chứng tự động

Review độc lập đối chiếu source backend đã pin và kiểm soát secret. Đã giữ deployment epoch đến bước xác nhận, siết numeric revision trong resolution và kiểm tra POST preview vẫn đọc được khi capability tắt. Gate Headless đầu tiên phát hiện ca Connection dùng kind Security cũ trong khi AD-08 chuyển xử lý sang trang Quản trị quyền. Ca này giờ dùng record legacy WEB4 để kiểm hành vi Connection và bổ sung ca định tuyến Security giữ nguyên pending.

Các lần chạy tự động theo SHA, package smoke và CI nằm trong [PR #16](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/16).

## Sửa theo review PR #16

- **F16-01.** Kết quả kiểm quyền bị xóa khi dữ liệu Security cũ đi, ngay từ lúc gửi mutation hoặc bắt đầu đối soát. Khóa quyền vẫn nằm trong ô để kiểm lại. Ca Headless giữ cùng phiên, kiểm Allow rồi Deny sau khi gửi và sau khi đối soát.
- **F16-02.** Màn hình hiển thị loại thao tác, ID đối tượng hoặc thao tác tạo mới, mã thao tác, mã quyết định, mã hồ sơ và giờ UTC trước khi xác nhận giải phóng. Ca Headless dựng màn hình cho cả create và update, sau đó kiểm chứng nhận thay đổi và đổi actor đều giữ pending, với 0 lần gửi lại.

Lượt HTTPS/SQL **20/20 PASS** trên HEAD lúc review `b11d2e2e2675147d6773a40748536b22c436ae32` hiện có 10 log đã đối chiếu SHA-256 trong repository. [Receipt và log](runs/b11d2e2e2675147d6773a40748536b22c436ae32/receipt.json). Kết quả ở HEAD sau sửa được ghi trong [PR #16](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/16).

Lượt HTTPS/SQL sau sửa cũng **20/20 PASS** tại source `e152279d7c91fc653ea833ececc93beaa73e89dc`, 0 failed/skipped. Oracle khớp cả 12 kind/UUID/result ID và 12 audit rows. Ca HTTP 409 giữ pending với 0 committed và 0 terminal cho đúng UUID. Đã đối chiếu SHA-256 của 10/10 log. [Receipt và log sau sửa](runs/e152279d7c91fc653ea833ececc93beaa73e89dc/receipt.json).

## Closeout 2026-12-03

**AD-08: DONE trong phạm vi A.** [PR #16 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/16) ngày 03/12/2026 (10:42 ICT); final PR HEAD `e7c0d0cfb130d0061b4a61b899f8cd98c4c21bdf`, main merge SHA `a60aef0b95b0398cf378e99d8e1e4f617be4976c`. [Review vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/16#pullrequestreview-6163314743) kết luận MERGE READY, F16-01/F16-02 đã resolve, không có finding mới. [Compare PR HEAD với merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/e7c0d0cfb130d0061b4a61b899f8cd98c4c21bdf...a60aef0b95b0398cf378e99d8e1e4f617be4976c) có 0 file thay đổi.

### Main Full CI — push/main, exact merge SHA

| Workflow | Kết quả | Attempt |
| --- | --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704657) | 1/1 | 1 |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704700) | 3/3 | 1 |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704685) | 3/3 | 1 |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704709) | 3/3 | 1 |

**10/10 jobs success**. Metadata của cả bốn workflow xác nhận event push, branch main, đúng merge SHA và attempt 1. Đọc log cả 10 jobs; Foundation validator PASS (854 files, 515 text files, 520 local links, 18 increments). Số liệu theo runner:

| Suite | Windows x64 | Linux x64 | macOS arm64 |
| --- | ---: | ---: | ---: |
| Tooling | 45/45 | 45/45 | 45/45 |
| Contract | 75/75 | 75/75 | 75/75 |
| Nested spike Headless | 142/142 | 142/142 | 142/142 |
| API | 317/317 | 317/317 | 317/317 |
| Core | 90/90 | 90/90 | 90/90 |
| Platform | 40/40 | 40/40 | 40/40 |
| Desktop Headless | 123/123 | 123/123 | 123/123 |
| **Tổng** | **832/832** | **832/832** | **832/832** |

Runtime 570/570 mỗi RID; xUnit 787/787 mỗi RID, 0 failed/skipped theo log. 2.496 lượt test qua ba runner, không phải 2.496 test ID khác nhau. Runtime Release build 0 warning/0 error; boundary 5 net10.0 projects, 7 directed edges. Contract route parity 57 method/path, missing=0, extra=0, duplicates=0. Package startup/shutdown smoke PASS trên ba RID.

| RID | Runtime job | Artifact ID — SHA-256 ZIP theo metadata và upload log |
| --- | --- | --- |
| win-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704709/job/143991238917) | [15682518100](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704709/artifacts/15682518100) — `501abf66723f62e3ff44439df5a226e41677718ed6c81f8ce5b77dad31fd98f3` |
| linux-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704709/job/143991238641) | [15682518033](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704709/artifacts/15682518033) — `6189bda830299a222ee8f5acd615b94f002da51302ec3e0fc132b59d79311263` |
| osx-arm64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704709/job/143991239055) | [15683966491](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704709/artifacts/15683966491) — `1fb51641c6f88b8172815c215511da63de2fd475e55ffdc1fb0d9ad11ff73a42` |

Metadata artifact và upload log khớp digest, tên artifact và workflow_run.head_sha/head_branch đúng merge SHA/main; artifacts chưa hết hạn tại closeout. Không tải/giải nén ZIP, không tự hash ZIP hoặc kiểm đếm từng raw XML test; số đếm lấy từ runner logs.

### HTTPS/SQL — provenance và raw oracle

[Receipt sau sửa](runs/e152279d7c91fc653ea833ececc93beaa73e89dc/receipt.json): **20/20 PASS** (dispatch 16, recover 2, revoke 1, race 1), 0 failed/skipped. Source thực chạy `e152279d7c91fc653ea833ececc93beaa73e89dc`; backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, Host DLL SHA-256 `e40e161c856f127c44b9dc43314947b23b6fbc9c16d5d7e847c47aff8e9372af`, fixture `AD08-9E154F4894`. Kestrel trusted HTTPS Development, Desktop API + WEB5, master-write-v1 required, WEB6 và permission cache disabled; Windows 11 x64 build 26300, SDK 10.0.404, runtime 10.0.15, SQL Server 2019 Express LocalDB 15.0.4382.1 schema18.

Review vòng 2 tính lại SHA-256 từ raw bytes của 10/10 log, đếm độc lập các PASS markers và đối chiếu 12/12 tuple kind/UUID/result ID với SQL. Baseline 0 journal/0 audit; sau dispatch 12 journal/12 audit, không đổi qua recover/revoke/race. UUID race `46ec04d9-7d0a-444b-a9a5-4ce251be9c35` khớp [oracle exact](runs/e152279d7c91fc653ea833ececc93beaa73e89dc/oracle-race-exact.txt): 0 committed, 0 terminal; client giữ pending sau HTTP 409. [Compare SQL source với merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/e152279d7c91fc653ea833ececc93beaa73e89dc...a60aef0b95b0398cf378e99d8e1e4f617be4976c) chỉ có 12 file docs/evidence, không đổi runtime, probe, test code hoặc backend pin. Không gọi lượt SQL là chạy trực tiếp tại merge SHA; closeout không tự chạy lại Host/LocalDB.

[Supplemental operator evidence](runs/b55eca32e06df794c53d715dea1994422d454cd1-operator-supplemental/receipt.json) thuộc source cũ `b55eca32`, dùng prototype ngoài tracked probe; giữ phạm vi riêng, không tính thêm vào 20/20. Final Headless regression kiểm rõ chứng nhận Create/Update, đổi decision/actor vẫn giữ pending, xác nhận đúng mới giải phóng, zero resend.

### Ranh giới closeout và handoff

- G-AD-08-01/02/03 đạt phạm vi A theo các lớp đã ghi: 12 typed Security kinds, server-authoritative permission/capability, numeric revision (membership có cả related revision), deployment epoch đã review, import preview/apply đúng JSON/revision/digest, confirmation, invalidate quyết định quyền cũ, shared pending fence, exact actor/proof/operation recovery và explicit certified NOT_EXECUTED confirmation. Không tự resend hoặc ghi password/import JSON vào journal.
- Native Security GUI NOT_RUN; package smoke chỉ xác nhận startup/shutdown. Native Sales/Goods Receipt/Inventory interaction và active IME vẫn NOT_RUN. AD-01B vẫn IN_PROGRESS cho mixed DPI/đổi màn hình vật lý. B NOT_REQUESTED; không công bố production readiness, phát hành hoặc qualification native đầy đủ.
- Bước tiếp theo không đổi: AD-06 — In và xuất tài liệu (NOT_STARTED). Cần chốt nguồn snapshot, local preview/canonical PDF và license; canonical PDF cần endpoint/backend deliverable mới, không giả định 57 routes hiện có hỗ trợ in. AD-07A/07B/09 vẫn NOT_STARTED; không triển khai các increment này trong closeout.
- Closeout chỉ sửa docs/evidence, roadmap và acceptance matrix; không sửa runtime, backend pin, package lock hoặc frozen corpus. Main Full CI trên thuộc merge SHA của PR #16, không phải commit closeout tài liệu.
