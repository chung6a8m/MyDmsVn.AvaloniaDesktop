# AD-06 — In và xuất tài liệu

Baseline client `fe47be30dd43431fdfd9df7b56940ab940a89835`. Backend contract `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Blueprint](../../roadmap/implementation-roadmap.md#ad-06--in-và-xuất-tài-liệu) · [Kế hoạch](../../superpowers/plans/2026-12-03-ad-06-print-export.md).

## Sử dụng và nguồn dữ liệu

Trong **Bán hàng** hoặc **Nhập hàng**, chọn một phiếu trong danh sách máy chủ, bấm **Bản xem trước PDF**, chọn **A4/A5** và **Dọc/Ngang**. **Lưu PDF** mở hộp thoại chọn vị trí. **Mở PDF để in** gửi tệp đến trình xem PDF mặc định của hệ điều hành, nơi người dùng chọn máy in, giấy và cách căn trang. Khi viewer không khả dụng, có thể lưu tệp và mở bằng một ứng dụng PDF cục bộ. Kết quả lưu và cửa sổ viewer do người dùng kiểm soát tiếp sau khi bàn giao.

Mỗi thao tác lấy chi tiết mới bằng `GET /api/v1/sales-receipts/{saleId}` hoặc `GET /api/v1/goods-receipts/{receiptId}` theo hợp đồng ghim. Cần phiên online cùng actor/origin và quyền đọc tương ứng. Phiếu lấy từ máy chủ có thể ở trạng thái nháp hoặc đã ghi sổ. Phiếu nháp chỉ nằm trên máy, thay đổi chưa gửi và dữ liệu từ danh sách được loại khỏi nguồn render. Ứng dụng kiểm lại phiên và quyền đã biết ngay trước khi xuất bản tệp hoặc mở viewer. HTTP từ chối đọc chặn xuất.

PDF có nhãn **BẢN XEM TRƯỚC CỤC BỘ**, ngày chứng từ, trạng thái, phiên bản máy chủ, thời điểm máy khách đọc chi tiết (UTC+07), dòng theo thứ tự máy chủ và ID sản phẩm. Sales dùng đơn giá, thành tiền và tổng tiền đã trả về, gồm đánh dấu hàng tặng. Goods Receipt dùng đơn giá nhập từ chi tiết. Số lượng và tiền hiển thị theo `vi-VN` và giữ độ chính xác của số thập phân. Các trường tên phản ánh nội dung của lần đọc detail, gồm tên tham chiếu mà server trả về tại thời điểm đó. PDF canonical và quyền/cách tái in bản lịch sử nguyên gốc cần endpoint, snapshot bất biến và version mẫu in riêng ở backend.

Khi mở viewer, bản sao mang tên ngẫu nhiên trong thư mục `pdf-previews` của người dùng hệ điều hành, cùng cấp với thư mục pending. Lần mở tiếp theo dọn bản sao đã quá 24 giờ. Nếu ứng dụng không mở PDF nữa, người dùng có thể xóa các bản sao sau khi đóng viewer. Khi lưu, tệp staging được ghi cạnh vị trí đã chọn rồi di chuyển nguyên tử. Tệp đích mới phát sinh bị chặn, đích đã tồn tại được kiểm lại kích thước, thời gian và thuộc tính trước khi thay. Hệ thống tệp đa nền tảng vẫn có khoảng đua ngắn giữa kiểm metadata và thay tệp đã tồn tại. Luồng mặc định render cục bộ và dùng trình xem của hệ điều hành.

## Giấy phép và render

- PDFsharp và MigraDoc Core **6.2.4** dùng MIT ở [source pin](https://github.com/empira/PDFsharp/tree/9c3863a71b12067ff36e68a92c1a1f260114e2d1). `System.Security.Cryptography.Pkcs` ghim **10.0.15** để thay dependency bắc cầu 8.0.1 có advisory. [Lockfile](../../../src/MyDmsVn.Client.Platform/packages.lock.json).
- Noto Sans **2.015** (Regular/Bold TTF static) được nhúng theo SIL OFL 1.1. Phạm vi font dùng cho văn bản Latin gồm tiếng Việt, Greek và Cyrillic. [Source pin](https://github.com/notofonts/latin-greek-cyrillic/tree/c4a321e123e4d4ff315f57f4e0adf294fe3a95be).
- Hồ sơ nguồn font và dependency, lệnh tạo sáu PDF tổng hợp, ảnh trang đã xem và hash nằm trong [hồ sơ render](rendered/README.md). Các notice phân phối nằm dưới `ThirdPartyLicenses` trong gói. [Package, hash và notice](../../../src/MyDmsVn.Client.Platform/Printing/README.md).

## Review và bằng chứng

Review độc lập đã dẫn tới ba chỉnh sửa. Nút PDF cập nhật khi quyền thay đổi trong cùng generation. Chuỗi dài trong tiêu đề/chi tiết A5 được ngắt theo grapheme và kiểm hình học từng dòng. File exporter chặn ghi đè khi đường dẫn mới chọn còn trống đã xuất hiện tệp trong lúc render, và kiểm lại đích tồn tại trước khi thay.

| Ca | Phạm vi bằng chứng |
| --- | --- |
| G-AD-06-01 | Record nguồn snapshot, phiên bản, engine, font và license. Core kiểm quyền, đổi generation, bản nháp server, số và thứ tự dòng. |
| G-AD-06-02 | Sáu PDF tổng hợp, kiểm Unicode, 12 mm lề ngang, ngắt trang, khổ/chiều, số lớn, chuỗi dài, dòng cuối. Headless kiểm nút Sales/Receipt và đường trả lỗi quyền. |
| G-AD-06-03 | Kiểm riêng viewer, hộp thoại in, driver và bản giấy theo môi trường thực chạy. |

Chi tiết lệnh và CI theo SHA nằm trong PR. [Nhánh triển khai](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/tree/codex/ad-06-print-export).

B **NOT REQUESTED**. Qualification đầy đủ cho native save/print, driver/giấy thật, thiếu printer, macOS và Linux còn mở. Real HTTPS/SQL riêng cho AD-06 chưa chạy. AD-06 giữ **IN_PROGRESS**.
