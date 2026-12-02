# AD-03A — Hồ sơ kiểm chứng Product Catalog

Baseline client `7096a9c9ca6d13949e35b5c55879c14048563ae3`. Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Kế hoạch](../../superpowers/plans/2026-12-02-ad-03a-product-catalog.md) · [Lệnh chạy và hướng dẫn sử dụng](../../development/build-and-release.md#ad-03a--product-catalog).

## Phạm vi theo lớp

| Lớp | Tình huống |
| --- | --- |
| Contract và API | DTO đọc/ghi Product, fingerprint, kind, quyền, concurrency và transport. |
| Core và lưu trữ | Chốt intent, fence theo HTTPS origin, exact resolution, giữ pending nếu thiếu bằng chứng. |
| Avalonia Headless | Điều hướng shell, lookup có debounce, lỗi theo snapshot, đổi actor, re-auth và response đến muộn. |
| HTTPS và SQL | Probe trên Host pin với TLS localhost, fixture tổng hợp và oracle đọc từ SQL. |
| Native package | Startup/shutdown ngoài checkout, kiểm hash của artifact theo RID thực tế. |

## Review

- Liên kết kết quả COMMITTED với operation ID của editor. Một thao tác khác giữ fence không thay nội dung editor hiện tại. Nếu chưa có kết quả exact cho yêu cầu đã giữ journal, editor tiếp tục giữ trạng thái cần đối soát.
- Giữ phần nhập chưa lưu khi phiên bị gián đoạn trong cùng tiến trình. Nội dung tách theo hồ sơ kết nối, origin và actor.
- Route đối soát Product vào màn hình **Sản phẩm**. Kiểm tra chung trong **Kết nối** giữ journal Product nguyên để editor đọc lại đúng kết quả.

B là **NOT REQUESTED**.
