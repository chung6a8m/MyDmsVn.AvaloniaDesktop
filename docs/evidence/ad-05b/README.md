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
