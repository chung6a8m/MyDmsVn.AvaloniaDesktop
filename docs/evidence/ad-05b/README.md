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
