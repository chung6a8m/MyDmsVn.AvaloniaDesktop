# AD-06 — PDF tổng hợp và kiểm tra kết xuất

PDF được sinh từ [fixture tổng hợp](../../../../tests/MyDmsVn.Client.Platform.Tests/PrintPreviewPdfTests.cs) bằng renderer AD-06 trên Windows 11 Home Single Language 26H2 build 26300.9974 x64, SDK 10.0.404, runtime .NET 10.0.15, PDFsharp/MigraDoc 6.2.4. Chỉ dùng dữ liệu tổng hợp, không kết nối backend cho phép đo này. Chi tiết pin package, nguồn font và license nằm trong [hồ sơ renderer](../../../../src/MyDmsVn.Client.Platform/Printing/README.md).

| Tài liệu | Số trang | Ảnh xem bằng Poppler |
| --- | ---: | --- |
| [Sales A4 dọc](sales-A4-portrait.pdf) | 5 | [Trang 1](sales-A4-portrait-p1.png) |
| [Sales A4 ngang](sales-A4-landscape.pdf) | 8 | [Trang 1](sales-A4-landscape-p1.png) |
| [Sales A5 dọc](sales-A5-portrait.pdf) | 8 | [Trang 1](sales-A5-portrait-p1.png), [trang 2](sales-A5-portrait-p2.png) |
| [Sales A5 ngang](sales-A5-landscape.pdf) | 13 | [Trang 1](sales-A5-landscape-p1.png), [trang cuối](sales-A5-landscape-p13.png) |
| [Receipt A5 dọc](receipt-A5-portrait.pdf) | 4 | [Trang 1](receipt-A5-portrait-p1.png), [trang cuối](receipt-A5-portrait-p4.png) |
| [A5 dọc với trường dài liền mạch](long-header-A5-portrait.pdf) | 1 | [Trang 1](long-header-A5-portrait-p1.png) |

PyMuPDF 1.24.14 kiểm tra sáu tài liệu và 39 trang. Kết quả xác nhận kích thước, font TrueType nhúng Noto Sans, giới hạn văn bản theo lề ngang 12 mm, tiêu đề cột và nhãn bản xem trước trên mỗi trang. Bốn mẫu Sales giữ đủ 85 dòng theo thứ tự, bốn chữ số thập phân đầu vào, số tiền của dòng tặng và tổng tiền theo snapshot. Mẫu Receipt có 45 dòng theo thứ tự, giữ từng đơn giá nhập với bốn chữ số thập phân, gồm 999.999.999.999.999,9999. Đầu bảng lặp cột Đơn giá trên cả bốn trang. Phép trích xuất xác nhận PDF không có thành tiền hoặc tổng tiền. Mẫu trường dài trích xuất đầy đủ tiêu đề, số chứng từ, kho, đối tác và tên sản phẩm qua nhiều dòng. [Kết quả và SHA-256 các PDF](verification.txt).

Ảnh Poppler 26.11.0 ở 108 DPI đã xem trực tiếp để đối chiếu dấu tiếng Việt, độ rộng số, độ rõ tiêu đề, ngắt hàng và lặp đầu bảng. Đây là bằng chứng PDF render. Kiểm chứng viewer OS, hộp thoại, driver và giấy thật có hồ sơ riêng tại [AD-06](../README.md).

## Lặp lại

```powershell
dotnet build tests/MyDmsVn.Client.Platform.Tests/MyDmsVn.Client.Platform.Tests.csproj -c Release --no-restore
dotnet run --project tests/MyDmsVn.Client.Platform.Tests -c Release --no-build -- --write-print-preview-fixtures artifacts/ad-06-pdf
python -X utf8 docs/evidence/ad-06/rendered/verify-specimens.py artifacts/ad-06-pdf
pdftoppm -png -r 108 -f 2 -l 2 -singlefile artifacts/ad-06-pdf/sales-A5-portrait.pdf artifacts/ad-06-pdf/sales-A5-portrait-p2
```

SHA-256 của lần sinh mới có thể đổi theo metadata của PDF, kể cả khi kết quả trích xuất và bố cục giống nhau. Chạy script trên thư mục này để đối chiếu chính các PDF đã lưu.
