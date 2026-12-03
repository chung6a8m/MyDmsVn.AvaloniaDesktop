# AD-06 — In và xuất tài liệu

Baseline client `fe47be30dd43431fdfd9df7b56940ab940a89835`. Backend contract `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Blueprint](../../roadmap/implementation-roadmap.md#ad-06--in-và-xuất-tài-liệu) · [Kế hoạch](../../superpowers/plans/2026-12-03-ad-06-print-export.md).

## Sử dụng và nguồn dữ liệu

Trong **Bán hàng** hoặc **Nhập hàng**, chọn một phiếu trong danh sách máy chủ, bấm **Bản xem trước PDF**, chọn **A4/A5** và **Dọc/Ngang**. **Lưu PDF** mở hộp thoại chọn vị trí. **Mở PDF để in** gửi tệp đến trình xem PDF mặc định của hệ điều hành, nơi người dùng chọn máy in, giấy và cách căn trang. Khi viewer không khả dụng, có thể lưu tệp và mở bằng một ứng dụng PDF cục bộ. Kết quả lưu và cửa sổ viewer do người dùng kiểm soát tiếp sau khi bàn giao.

Mỗi thao tác lấy chi tiết mới bằng `GET /api/v1/sales-receipts/{saleId}` hoặc `GET /api/v1/goods-receipts/{receiptId}` theo hợp đồng ghim. Cần phiên online cùng actor/origin và quyền đọc tương ứng. Phiếu lấy từ máy chủ có thể ở trạng thái nháp hoặc đã ghi sổ. Phiếu nháp chỉ nằm trên máy, thay đổi chưa gửi và dữ liệu từ danh sách được loại khỏi nguồn render. Ứng dụng kiểm lại phiên và quyền đã biết ngay trước khi xuất bản tệp hoặc mở viewer. HTTP từ chối đọc chặn xuất.

PDF có nhãn **BẢN XEM TRƯỚC CỤC BỘ**, ngày chứng từ, trạng thái, phiên bản máy chủ, thời điểm máy khách đọc chi tiết (UTC+07), dòng theo thứ tự máy chủ và ID sản phẩm. Sales dùng đơn giá, thành tiền và tổng tiền đã trả về, gồm đánh dấu hàng tặng. Goods Receipt dùng đơn giá nhập từ chi tiết. Số lượng và tiền hiển thị theo `vi-VN` và giữ độ chính xác của số thập phân. Các trường tên phản ánh nội dung của lần đọc detail, gồm tên tham chiếu mà server trả về tại thời điểm đó. PDF canonical và quyền/cách tái in bản lịch sử nguyên gốc cần endpoint, snapshot bất biến và version mẫu in riêng ở backend.

Khi mở viewer, bản sao mang tên ngẫu nhiên trong thư mục `pdf-previews` của người dùng hệ điều hành, cùng cấp với thư mục pending. Lần mở tiếp theo dọn bản sao đã quá 24 giờ. Nếu ứng dụng không mở PDF nữa, người dùng có thể xóa các bản sao sau khi đóng viewer. Khi lưu, ứng dụng kiểm phiên và quyền đọc trước khi cho phép ghi tệp staging cạnh đích. Bước ghi chạy ngoài khóa phiên. Việc đổi tên nguyên tử sang tên đã chọn cần qua một lần kiểm phiên và quyền nữa. Một trình đồng bộ hoặc ổ mạng có thể thấy staging sau khi lần kiểm đầu đã cấp quyền ghi. Nếu quyền thay đổi sau đó, ứng dụng chặn lần đổi tên và dọn staging; bản sao đã được một tiến trình khác đọc nằm ngoài khả năng thu hồi của ứng dụng. Tệp đích mới phát sinh bị chặn, đích đã tồn tại được kiểm lại kích thước, thời gian và thuộc tính trước khi thay. Hệ thống tệp đa nền tảng vẫn có khoảng đua ngắn giữa kiểm metadata và thay tệp đã tồn tại. Luồng mặc định render cục bộ và dùng trình xem của hệ điều hành.

## Giấy phép và render

- PDFsharp và MigraDoc Core **6.2.4** dùng MIT ở [source pin](https://github.com/empira/PDFsharp/tree/9c3863a71b12067ff36e68a92c1a1f260114e2d1). `System.Security.Cryptography.Pkcs` ghim **10.0.15** để thay dependency bắc cầu 8.0.1 có advisory. [Lockfile](../../../src/MyDmsVn.Client.Platform/packages.lock.json).
- Noto Sans **2.015** (Regular/Bold TTF static) được nhúng theo SIL OFL 1.1. Phạm vi font dùng cho văn bản Latin gồm tiếng Việt, Greek và Cyrillic. [Source pin](https://github.com/notofonts/latin-greek-cyrillic/tree/c4a321e123e4d4ff315f57f4e0adf294fe3a95be).
- Hồ sơ nguồn font và dependency, lệnh tạo sáu PDF tổng hợp, ảnh trang đã xem và hash nằm trong [hồ sơ render](rendered/README.md). Các notice phân phối nằm dưới `ThirdPartyLicenses` trong gói. [Package, hash và notice](../../../src/MyDmsVn.Client.Platform/Printing/README.md).

## Review và bằng chứng

Review độc lập đã dẫn tới ba chỉnh sửa. Nút PDF cập nhật khi quyền thay đổi trong cùng generation. Chuỗi dài trong tiêu đề/chi tiết A5 được ngắt theo grapheme và kiểm hình học từng dòng. File exporter chặn ghi đè khi đường dẫn mới chọn còn trống đã xuất hiện tệp trong lúc render, và kiểm lại đích tồn tại trước khi thay.

| Ca | Phạm vi bằng chứng |
| --- | --- |
| G-AD-06-01 | Record nguồn snapshot, phiên bản, engine, font và license. Core kiểm quyền, đổi generation, bản nháp server, số và thứ tự dòng. |
| G-AD-06-02 | Sáu PDF tổng hợp, 39 trang. Kiểm Unicode, 12 mm lề ngang, ngắt trang, khổ/chiều, số lớn, chuỗi dài, dòng cuối và từng đơn giá nhập theo ID. Headless kiểm nút Sales/Receipt và đường trả lỗi quyền. |
| G-AD-06-03 | Kiểm riêng viewer, hộp thoại in, driver và bản giấy theo môi trường thực chạy. |

Chi tiết lệnh và CI theo SHA nằm trong PR. [PR #17](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/17) · [Checks](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/17/checks).

### Xử lý finding PR #17

- **F17-01.** Regression kiểm trong callback bị từ chối, ngay lúc chưa cleanup. Test cũ tái hiện việc plaintext staging đã có trong thư mục đích. Luồng mới yêu cầu cấp quyền ghi staging rồi kiểm lại trước khi đổi tên. Bộ test cũng kiểm hủy ở cả hai mốc, từ chối ở mốc thứ hai, giữ nguyên tệp gốc và dọn staging.
- **F17-02.** Mẫu A5 dọc dùng 45 dòng Receipt có UnitCost. Trình kiểm tra đối chiếu ID, thứ tự và giá từng dòng, đầu bảng lặp, lề, số trang và sự vắng mặt của thành tiền/tổng tiền. Mẫu cũ thất bại ở kiểm tra nhiều trang. Mẫu mới qua kiểm tra và lưu hash cùng ảnh trang đầu/cuối. [Kết quả render](rendered/README.md).

### Windows native trên dữ liệu tổng hợp

- Windows 11 Home Single Language x64 build 26300, desktop session tương tác. Edge 158.0.4370.45 là viewer mặc định. Qua adapter sản phẩm, Edge mở PDF Sales A5 dọc, hiển thị 1/8 trang. Bấm Ctrl+P, thấy print preview 8 trang, điều khiển printer/hướng và nút hủy. Escape quay về viewer. SHA-256 mẫu quan sát `f4b7877c3875a9ccc7f114d3ae79014b9eec49549ccac709f8f4567ec21cd485`, trước chỉnh sửa ngắt chuỗi dài ở header. Ca này chỉ mở và hủy màn hình in của Edge.
- Host Avalonia tạm dùng `DocumentPreviewDialog` và renderer thật với chi tiết fixture trong RAM. Nút **Lưu PDF** mở SaveFilePicker của Windows. Hủy bằng Escape quay về hộp thoại PDF, không lấy chi tiết. Lượt lưu thành công lấy đúng một chi tiết tổng hợp, hiện **Đã lưu PDF** và tạo PDF A4 dọc 1 trang. PyMuPDF trích xuất được ID và tên tiếng Việt của fixture. SHA-256 `872481b83a12dc2845b7d32c642c34277d2611829d1e3faeddf5a80bacf8245d`. Các probe native dùng checkout đang triển khai; build và CI gói theo SHA nằm trong PR.

B **NOT REQUESTED**. Kiểm trình điều khiển/giấy thật, môi trường thiếu printer và viewer native trên macOS/Linux còn mở. HTTPS/SQL AD-06 **NOT RUN**. Lệnh khởi động lại HTTPS localhost với fixture SQL tổng hợp bị host từ chối theo chính sách thực thi. AD-06 giữ **IN_PROGRESS**.

## Source closeout 2026-12-03

**AD-06: SOURCE_MERGED / MAIN_CI_VERIFIED; trạng thái increment vẫn IN_PROGRESS.** [PR #17 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/17); final PR HEAD `0567c47b909f077eeeef9c6880508a34098eee6e`, main merge SHA `97defcb12e502d841ba4721d436b652226e29f77`. [Review vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/17#pullrequestreview-6164087767): MERGE READY, F17-01/F17-02 FIXED, không có finding mới. [Compare reviewed HEAD với merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/0567c47b909f077eeeef9c6880508a34098eee6e...97defcb12e502d841ba4721d436b652226e29f77) trả về 0 file thay đổi. Phạm vi source local preview/save/open viewer đã hoàn tất; không đồng nhất với qualification native đầy đủ hoặc canonical PDF.

### Main Full CI — push/main tại merge SHA

| Workflow | Kết quả |
| --- | ---: |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767863) | 1/1 |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767876) | 3/3 |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767875) | 3/3 |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767917) | 3/3 |

**10/10 jobs success.** Đã đọc log cả 10 jobs tại merge SHA. Foundation validator PASS: 895 files, 532 text files, 562 local links, 18 roadmap increments. Corpus 187 files; 57 method/path, missing=0, extra=0, duplicates=0. Runtime boundary PASS: 5 net10.0 projects, 7 directed edges.

| Suite | Windows x64 | Linux x64 | macOS arm64 |
| --- | ---: | ---: | ---: |
| Tooling | 45/45 | 45/45 | 45/45 |
| Contract | 75/75 | 75/75 | 75/75 |
| Nested spike Headless | 142/142 | 142/142 | 142/142 |
| API | 317/317 | 317/317 | 317/317 |
| Core | 95/95 | 95/95 | 95/95 |
| Platform | 55/55 | 55/55 | 55/55 |
| Desktop Headless | 125/125 | 125/125 | 125/125 |
| **Tổng** | **854/854** | **854/854** | **854/854** |

Runtime 592/592 mỗi RID, Release build 0 warning/0 error. Tổng 2.562 lượt test trên ba RID, không phải 2.562 test ID khác nhau. Không có failed/skipped trong các test suite đã chạy; các bước workflow điều kiện theo OS không phải test skip. Package startup/shutdown smoke PASS cả ba RID.

| RID | Runtime job | Artifact ID — SHA-256 ZIP theo metadata và upload log |
| --- | --- | --- |
| win-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767917/job/144031605963) | [15689540081](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767917/artifacts/15689540081) — `bed8533d84f81fcf64a177e47aba85b2f8f4494688e94b8f0bf3401a835f5853` |
| linux-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767917/job/144031605529) | [15687579315](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767917/artifacts/15687579315) — `128e77c59ea687257d730fe9f04ef22c693d296af8ffe4888525f76f05b049b9` |
| osx-arm64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767917/job/144031605961) | [15687749233](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767917/artifacts/15687749233) — `277185204fa6d8defa290fc0d0110f1d78209392ac9be5bb298b94a1bd1ffa11` |

Artifact metadata đúng workflow, main, merge SHA; digest khớp upload log, artifacts chưa hết hạn khi kiểm tra. Notice collector ghi 44/43/43 packages tương ứng Windows/Linux/macOS. Không tải/giải nén hay tự hash ZIP; không đếm lại từng raw XML test. Số test và smoke lấy từ runner logs.

### Phạm vi source đã bàn giao và phần còn mở

- G-AD-06-01: PASS D/U, PDF local preview lấy detail GET mới dưới quyền đọc, snapshot/version, font và license. F17-01: kiểm quyền trước admission staging và kiểm lại trước công bố nguyên tử; không giữ session lock khi ghi staging. Ranh giới đã ghi ở trên: không thể thu hồi dữ liệu bên ngoài đã sao chép sau admission.
- G-AD-06-02: PASS U trong phạm vi đã ghi; 6 PDF tổng hợp, 39 trang. Review vòng 2 tính lại SHA-256 từ bytes và đếm page objects, 6/6 khớp [verification.txt](rendered/verification.txt); merge không đổi file. Receipt 45 dòng, 4 trang A5, có UnitCost và không tự tạo amount/total. F17-02 FIXED. Không gọi kiểm hash là chạy lại PyMuPDF hoặc render.
- G-AD-06-03: Windows native picker/viewer/print preview/cancel là evidence lịch sử trên fixture tổng hợp, không phải lượt native tại merge SHA. Viewer/picker native Linux/macOS, thiếu printer, driver và giấy thật NOT_RUN. HTTPS/SQL AD-06 NOT_RUN do giới hạn môi trường đã ghi; không chuyển contract CI thành HTTPS/SQL nghiệp vụ PASS. B NOT_REQUESTED.
- Canonical PDF và tái in historical snapshot cần contract/backend deliverable riêng; chưa triển khai, không giả định pin hiện tại hỗ trợ.
- Giữ AD-06 IN_PROGRESS theo roadmap và không công bố production readiness; source đã merged, main CI đã verified. AD-07A có phụ thuộc AD-04B/AD-05A đã DONE nên là bước triển khai tiếp theo có thể đề xuất, không mở triển khai trong closeout. AD-07B còn chờ AD-06 và AD-07A.
- Closeout chỉ cập nhật tài liệu. Main Full CI ở trên thuộc merge SHA của PR #17, không phải commit closeout tài liệu.
