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
