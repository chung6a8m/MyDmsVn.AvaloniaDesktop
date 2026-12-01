# AD-00B — Chọn control cho chứng từ bán hàng

| Thành phần | Quyết định | Căn cứ |
| --- | --- | --- |
| Lookup Avalonia trên dữ liệu tổng hợp | ACCEPTED_FOR_AD01 | Chọn theo ProductId giữ đơn vị và tạo LineId mới. Generation và cancellation bảo vệ khi truy vấn cũ hoàn thành muộn hoặc khi đóng phiếu. |
| Dock.Avalonia / Dock.Model.Mvvm 12.2.0 | ACCEPTED_FOR_AD01 với phạm vi tab chính và từng chứng từ nổi riêng | Hai phiếu có session riêng. Layout chỉ chứa ID, thứ tự tab và vị trí nổi. Float/redock giữ session và raw text, đóng phiếu hủy lookup. Bố cục split hoặc nhóm nhiều tab trong cửa sổ nổi cần được đánh giá riêng. |
| ProDataGrid 12.2.0, Fluent v2, Sales editor | INCONCLUSIVE | Ở 10.000 dòng × 40 cột, lưới giới hạn số dòng được dựng nhưng giữ đủ 40 cell container trên mỗi dòng đó. Việc chọn editor chung ở AD-01A cần giải quyết tiêu chí virtualization ngang hoặc có quyết định chấp nhận chi phí đã đo. |
| Official DataGrid, TableView, vendor TreeDataGrid | INCONCLUSIVE | Chưa chạy cùng bài thử với các ứng viên này. Official DataGrid ở chế độ bảo trì, TableView dùng cho đọc, TreeDataGrid thương mại cần quyết định license riêng. |

[Hồ sơ kiểm chứng](../evidence/ad-00b/README.md) ghi kết quả UI và các scenario native còn mở. [Inventory](../evidence/ad-00b/dependencies.md) ghi license theo bản package đã restore. Spike dùng official Fluent Compact và chạy độc lập với ứng dụng sản phẩm.

Trước khi AD-01A chọn ProDataGrid, thử chiến lược dựng cell khác trên cùng fixture, đo lại cả hai chiều và chạy lại các tình huống mất raw text, caret và double commit. Nếu chấp nhận chi phí giữ cell ở baseline này, ghi quyết định kiến trúc cùng giới hạn kích thước chứng từ và hoàn tất các scenario IME cần cho nền tảng dự định hỗ trợ.

Cập nhật sau AD-00B: [AD-00C](ad-00c-grid-qualification.md) giữ kết luận thử nghiệm trên và tách dependency của shell trung tính ở AD-01A khỏi quyết định editor.
