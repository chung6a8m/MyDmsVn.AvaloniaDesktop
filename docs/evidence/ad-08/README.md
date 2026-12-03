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
