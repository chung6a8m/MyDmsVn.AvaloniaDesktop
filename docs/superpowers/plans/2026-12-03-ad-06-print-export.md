# Kế hoạch triển khai AD-06

Thực hiện [blueprint AD-06](../../roadmap/implementation-roadmap.md#ad-06--in-và-xuất-tài-liệu) và [OWN-AD-01](../../decisions/OWN-AD-01.md) trên nhánh riêng trong checkout hiện có.

1. Core `Documents/Printing` chụp dữ liệu từ detail GET của Sales/Receipt khi người dùng xuất. Kiểm quyền đọc, ID, lỗi quyền và đổi phiên trước/sau GET và trước khi công bố tệp.
2. Platform `Printing` render PDF có nhãn bản xem trước, font tiếng Việt nhúng, A4/A5 hai chiều. Kiểm tiền lớn, chữ số thập phân, nhiều trang và hàng tặng. Ghim engine/font và giữ notice.
3. Nút PDF trên danh sách chứng từ server mở tùy chọn giấy, lưu qua picker hoặc mở bằng viewer của hệ điều hành để in. Kiểm hủy, lỗi ghi và lỗi viewer.
4. Chạy contract/runtime, render PDF và native có thể thực hiện. Review, ghi SHA/môi trường/kết quả và mở PR.

PDF cục bộ mô tả phiên bản vừa đọc. PDF canonical và snapshot lịch sử cần hợp đồng backend riêng.
