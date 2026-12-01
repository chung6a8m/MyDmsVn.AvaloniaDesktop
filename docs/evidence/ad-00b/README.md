# Hồ sơ kiểm chứng AD-00B

Base `436ff030cc98309a1e55e725ee490c4a4e53cd3e`, backend `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, SDK `10.0.404`. [PR và checks theo HEAD](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/2/checks), [cách chạy](../../../spikes/ad-00b/README.md), [package/license](dependencies.md) và [quyết định control](../../decisions/ad-00b-grid-lookup-dock.md).

## Headless và model

Chạy Release trên Windows 11 Home Single Language 26H2 x64 build 26300.9974, .NET 10.0.15, commit `79c034b8f335af08ac96b8f685bf6b2f6af6ce8c`. xUnit phát hiện và chạy 48 test, 48 đạt, 0 lỗi, 0 skip. SHA-256 XML `fc55d146a3b83b8aed8ab6d2655d6ac06b012e11033aa8f34544e7eb73d39347`.

| Tình huống | Quan sát |
| --- | --- |
| Lookup chậm, kết quả về ngược thứ tự, hủy, lỗi, đóng phiếu | Generation bảo vệ danh sách và trạng thái lỗi. Bàn phím và chuột chọn theo ID trong control AXAML. |
| Hai dòng trùng ProductId | LineId, đơn vị, Gift, thứ tự và số lượng đi theo từng dòng. Đổi thứ tự sau snapshot giữ nguyên ánh xạ của lần capture. |
| Nhập số theo vi-VN/en-US | Giữ raw text, caret và giá trị cũ khi chưa hợp lệ. Quantity và UnitPrice có giới hạn riêng theo WEB2. Lỗi có LineId và trường, hiển thị ngay cả khi sửa dòng cuối. |
| Preedit và bàn phím | Enter trong preedit giữ nguyên edit. Khi view bị tháo, phần đang thay selection được giữ trong bản nháp của dòng. Escape phục hồi đầu phiên sửa. |
| Dock | Giữ cùng session, dòng và bản nháp sau float/redock, kể cả chuỗi số hợp lệ chưa commit. Sau nhiều lần restore, Enter commit đúng một lần. Đóng hai lần chỉ hủy lookup một lần. Restore từ chối tập ID hoặc bố cục ngoài phạm vi trước khi di chuyển tab. |
| Ảo hóa dọc | 23/10.000 dòng thực sự có container ở đầu, cuối và sau khi trở lại. Dòng ban đầu còn nguyên LineId, Gift, chuỗi `-` và caret. |
| Ảo hóa ngang | **FAIL**. Cả ba vị trí đều giữ 920 cell = 23 dòng × 40 cột. Chỉ 11 cột giao viewport. |

Một lần đo trong test `ScrollInBothDirections_ReturnsToSameRawLineAndMeasuresRetainedCells` dùng cửa sổ 1280 × 800. Thời gian bao gồm xử lý layout và dispatcher. Số byte đo trên UI thread trong từng thao tác.

| Thao tác | ms | Byte cấp phát |
| --- | ---: | ---: |
| Tạo 10.000 dòng, view và layout đầu | 726,10 | 88.276.008 |
| Mở editor và gõ `-` | 12,36 | 1.109.808 |
| Cuộn tới dòng cuối, cột 40 | 491,93 | 45.735.280 |
| Trở về đầu bảng | 115,55 | 9.782.192 |

## Native Windows 11 x64

Chạy spike self-contained của cùng commit trên laptop, desktop 1920 × 1080, hệ số 1, cửa sổ 1280 × 800. UniKeyNT 4.6.2.0, Telex, Windows layout US. Probe khởi động thấy 19 dòng, 760 cell, 11 cột trong viewport sau 1.939 ms kể từ lúc mở tiến trình. SHA-256 archive local `b62da102374b4d841f5bf9e81e9d8b7e87022f5c1b821e8f1cdd1e551adfc336`, assembly `0f480713d93181d1dbd316ca9dbe371c6d6ce9d10e1e6b84072ce4d124e8a282`.

| Thao tác trên ứng dụng | Kết quả quan sát qua Windows UI Automation và Win32 |
| --- | --- |
| Mở Tra sản phẩm, gõ các phím `traf`, Backspace | PASS. Filter có `trà`, Backspace còn `tr`. |
| Ctrl+A, gõ `TR-02`, ↓ rồi Enter | PASS. Đóng popup và thêm dòng thứ 10.001. F2 mở ô số lượng của ProductId 208. |
| Nhập `7,25`, Tab, Shift+Tab | PASS. Sang đơn giá rồi trở lại đúng LineId, số lượng còn `7,25`. |
| Ở dòng 10.001, nhập `-`, Enter, Escape rồi F2 | PASS. Enter giữ focus và raw tại cùng TextBox. Escape phục hồi `7,25`. |
| Cuộn bánh xe ngang khi đang sửa `-`, cuộn về | PASS. Header sản phẩm dịch 240 pixel rồi quay lại, editor giữ `-`. |
| Ghi nhớ bố cục, tách phiếu, di chuyển cửa sổ nổi, khôi phục | PASS. Win32 thấy hai cửa sổ có HWND riêng. Sau khôi phục chỉ còn cửa sổ chính. |
| Enter/Tab/Escape trong composition do IME hệ điều hành đang giữ; chuyển màn hình khác DPI | NOT_RUN. Lần chạy UniKey xác nhận chữ tiếng Việt đã nhập. Chuỗi preedit trong headless có kết quả riêng. |

Các lỗi đã sửa gồm Tab thoát ra toolbar, callback của editor cũ ghi đè bản nháp khi Dock tháo view, float tự commit số hợp lệ, và thông báo lỗi làm co viewport khiến dòng cuối mất focus. Test hồi quy dùng phím trên control, nhiều phiếu hoặc viewport cuộn tới dòng cuối tương ứng với từng lỗi.

## Matrix và tái lập

Từ root, chạy [các gate AD-00A](../../development/build-and-release.md) và [lệnh spike](../../../spikes/ad-00b/README.md). Kiểm lại baseline local cho 187 file corpus, 57 cặp route, 21/21 tooling và 75/75 contract. Mỗi job spike chạy xUnit với locked restore rồi publish và mở executable của chính RID trong thư mục làm việc tạm. PR ghi SHA và checksum gói của HEAD cuối. Mỗi artifact CI giữ biên nhận launch, XML, SDK/OS và digest lockfile. [Workflow AD-00B](../../../.github/workflows/ad-00b-spike.yml)

| Môi trường native CI | Phạm vi |
| --- | --- |
| Windows Server 2025 build 26100 x64 | Khởi chạy và đo grid trong cửa sổ thật. |
| Ubuntu 24.04 x64, X11/Xvfb | PASS trên Xvfb. Filter đang focus có `TR`, Ctrl+V thành `TR-03`, Ctrl+Z quay lại `TR`. Dán lần nữa và chọn bằng ↓/Enter tăng từ 10.000 lên 10.001 dòng. [Job kiểm tra gói Linux](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46640273947/job/142617308545). |
| macOS 15.8.2 arm64 | Khởi chạy và đo grid. IME, focus/dock tương tác và nhiều màn hình trên macOS là NOT_RUN. |

Native Wayland, XWayland, bộ gõ tiếng Việt trên Linux/macOS và nhiều DPI là các phạm vi còn mở. Trial B là NOT_REQUESTED.
