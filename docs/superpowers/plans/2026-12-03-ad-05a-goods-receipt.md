# AD-05A — Kế hoạch triển khai Goods Receipt

Base client e59406410f22dbf435d0fd7ca23cc0e7046aea2a. Backend pin 4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125. Triển khai trên nhánh codex/ad-05a trong checkout hiện tại.

1. Mở rộng API typed cho Receipt.Create/Update/Post và WEB5; đối chiếu fingerprint, body và response bằng corpus đóng băng. Giữ nguyên offset API đọc.
2. Tạo model/edit state và draft riêng cho Receipt. Kiểm tra precision, sản phẩm trùng, lỗi theo LineId và concurrency theo rowversion gốc. Dùng coordinator và giao dịch SQLite ghép để giữ exact pending, nháp và server settlement qua restart.
3. Nối editor Nested, lookup inline và danh sách offset vào workspace. Chạy Headless cho luồng lưu, ghi sổ và mở lại.
4. Chạy probe HTTPS Development với SQL LocalDB tổng hợp ở backend pin. Đối chiếu create, update, post mất ACK, phục hồi tiến trình mới và tác động tồn/giá vốn một lần với SQL oracle.
5. Review độc lập, chạy validator, whitespace, AD-00A, runtime, durable recovery và các gate Goods Receipt. Mở PR với SHA, số test, CI, hồ sơ và giới hạn từng lớp. Trạng thái DONE cần bằng chứng thực tế và closeout riêng.

[Blueprint](../../roadmap/implementation-roadmap.md#ad-05a--goods-receipt)
