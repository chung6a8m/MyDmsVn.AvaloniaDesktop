# AD-05B — Kế hoạch triển khai Inventory

Base `3403d4e23063e09a4563258ef7bb294486fc47aa`, nhánh `codex/ad-05b-inventory` trong checkout hiện tại. [Blueprint](../../roadmap/implementation-roadmap.md#ad-05b--inventory) và [quyết định Owner](../../decisions/README.md) định nghĩa phạm vi.

1. Dùng lại `IReadApi`, model và scalar WEB3 đã ghim. Kiểm request, filter khi decode và page boundary bằng fixture giữ nguyên byte.
2. Thêm màn hình Inventory ở shell. Hai chế độ độc lập dùng warehouse/product ID để tra được với quyền Inventory riêng. Số dư có tìm kiếm, thẻ kho có ngày theo lịch UTC+07:00. Next/Previous dùng offset và count máy chủ. Hiển thị số liệu do server trả, thời điểm nhận và trạng thái tải/rỗng/lỗi.
3. Test request bị vượt, đổi phiên hoặc quyền, trang rỗng với count và ngày biên. Chặn publish bằng request còn hiệu lực và session snapshot hiện tại. Refresh khi vào lại sau khi rời màn hình hoặc theo thao tác người dùng.
4. Đối chiếu HTTPS với SQL fixture, bao gồm quyền, filter, phân trang và dữ liệu sau post tổng hợp. Chạy gate AD-00A, runtime, Nested Headless, Windows package smoke và CI PR. Review diff, xử lý phát hiện và ghi SHA, lệnh, kết quả và phần còn mở trong hồ sơ PR.

Không có Inventory write, cache số tồn hoặc phép tính lại giá vốn. Không thay backend pin.
