# AD-07B — Ma trận hỗ trợ theo môi trường

Phạm vi dưới đây áp dụng cho ba RID của candidate nội bộ. Mỗi kết luận về package gắn với SHA-256 của archive đã chạy. Mỗi kết luận về desktop gắn thêm với OS build, kiến trúc thực, phiên đồ họa và thiết bị đã dùng. Xem danh sách artifact, kết quả tự động và trạng thái gate trong [hồ sơ candidate](README.md).

## Nền tảng và giới hạn công bố

| Môi trường mục tiêu | RID | Evidence nền dùng để chọn môi trường | Qualification desktop của candidate |
| --- | --- | --- | --- |
| Windows x64 | `win-x64` | Smoke/upgrade trên Windows Server 2025 AMD64 trong CI AD-07A. Probe Windows 11 x64 build 26300 ở 100% có kiểm riêng lookup và workspace. | Windows 11 x64 build 26300 đã chạy launch, tab mẫu và hiển thị chữ tiếng Việt bằng input literal. Luồng chứng từ đầy đủ còn mở. [Lượt tương tác](README.md#windows-11-tương-tác). |
| Linux x64 glibc, X11 | `linux-x64` | Smoke/upgrade trên Ubuntu 24.04 x86_64 với X11 qua Xvfb trong CI AD-07A. X11 là đường chạy đầu tiên cần kiểm trên desktop tương tác. | **NOT_RUN** trên desktop X11 tương tác. |
| Linux x64 glibc, XWayland | `linux-x64` | Trong phiên compositor Wayland, cần xác nhận app dùng XWayland và ghi tên/version compositor. | **NOT_RUN**. |
| Linux x64 glibc, native Wayland | `linux-x64` | Đường chạy riêng. Cần lựa chọn package/config, dependency và license phù hợp trước khi kiểm tra. | **NOT_RUN**, ngoài phạm vi hỗ trợ công bố hiện tại. |
| macOS Apple Silicon | `osx-arm64` | Smoke/upgrade trên macOS 15.8.2 arm64 trong CI AD-07A. | **NOT_RUN** cho bộ kịch bản desktop ở dưới. |

Các môi trường CI của AD-07A ở trên là [evidence lịch sử](../../../evidence/ad-07a/README.md). Phiên bản máy chạy AD-07B lấy từ receipt của lượt chạy AD-07B. Windows ARM64, Linux musl, macOS x64 và tổ hợp OS/thiết bị ngoài những lượt được ghi nhận đều nằm ngoài ma trận này. Candidate unsigned dùng kiểm chứng nội bộ. Ký, notarize và cài trên máy sạch có bằng chứng riêng.

## Checklist chạy đúng artifact

Trước mỗi lượt, xác nhận tên archive, SHA-256, RID và full client SHA theo manifest. Kiểm hash các file đã giải nén, mở apphost từ thư mục cài ngoài checkout và ghi cách khởi chạy. Dùng OS account hoặc máy thử nghiệm riêng và deployment HTTPS với dữ liệu tổng hợp. Các ca ghi và mất ACK cần backend Development được phép, xác thực TLS, SQL oracle và thiết lập fault injection đã kiểm soát. Chạy các ca có áp dụng trên từng tổ hợp desktop định công bố. Giữ kết quả theo từng ca và tách từng phép đo ở các dòng có nhiều bước.

| ID / phạm vi | Thao tác và dấu hiệu đạt | Trạng thái ca tương tác |
| --- | --- | --- |
| G-AD-07B-01 · cài và mở | Xác nhận manifest, dependencies và launcher. Giải nén, khởi động và thoát bình thường. Ghi OS build, CPU/RID, desktop backend, loại máy và loại phiên. Ca máy sạch ghi rõ điều kiện .NET và native libs. | Xem hồ sơ candidate để đối chiếu từng lượt launch và upgrade tự động hoặc tương tác. |
| G-AD-07B-02 · IME/caret/font | Dùng bộ gõ tiếng Việt của môi trường để nhập `Tiếng Việt có dấu` vào ô văn bản và query sản phẩm. Thử sửa giữa từ, selection, Backspace, paste, composition chưa commit, Enter/Escape khi đang composition. Quan sát vị trí caret/cửa sổ IME, glyph UI và PDF, dấu tiếng Việt và ký tự đầu qua chuyển ô. Kiểm text, selection và focus sau mỗi commit/hủy. | **NOT_RUN**. |
| G-AD-07B-02 · bàn phím/lookup | Mở editor Sales và Goods Receipt, thử bắt đầu bằng ký tự và F2, mở kết quả theo [hợp đồng lookup](../../../architecture/inline-product-lookup.md), di chuyển highlight, chọn bằng phím/chuột, Tab/Shift+Tab và Escape hai bước. Phân biệt query, highlight và kết quả commit. Kiểm lỗi giữ focus với text không hợp lệ, không commit response cũ sau khi đổi dòng/tab. Thử trùng sản phẩm ở hai dòng và kiểm số lượng, đơn giá, Gift theo feature trên đúng dòng. | **NOT_RUN**. |
| G-AD-07B-02 · workspace/DPI | Tách/ghép tab, hủy đóng tab bằng bàn phím, Alt+Tab hoặc chuyển app tương đương, rồi đóng/mở lại để kiểm layout và label ở Light. Trên hai màn hình thực, kéo editor và popup giữa hai scale khác nhau, đo scale từng màn hình và kiểm geometry/focus sau khi bỏ một màn hình. | Windows đã tách/ghép tab mẫu và hủy thoát qua **Tiếp tục nhập**. Mixed DPI và các ca workspace còn lại **NOT_RUN**. |
| G-AD-07B-02 · accessibility | Dùng OS accessibility inspector và screen reader để quan sát tên/role/trạng thái các control, thứ tự focus, selection text ở công cụ OS phù hợp, nội dung đang sửa và mục lookup đang chọn. Báo riêng hành vi chỉ dùng bàn phím, exposure qua accessibility API và phát âm thực tế. | UIA quan sát focus và value của ô mẫu Windows. TextPattern, screen reader và lookup nghiệp vụ **NOT_RUN**. |
| G-AD-07B-02 · lưu phiên/keyring | Kiểm login/logout theo origin HTTPS được phép và khởi động lại. Xác nhận profile còn, phiên yêu cầu đăng nhập lại và settings/layout/draft/pending không chứa credential. Nếu một candidate sau có lưu phiên qua credential store, kiểm riêng kho OS khi hoạt động, bị khóa hoặc vắng mặt. | **NOT_RUN** cho ca lifecycle desktop. Lưu phiên qua keyring/Keychain nằm ngoài candidate hiện tại, vì credential phiên ở RAM. |
| G-AD-07B-02 · hộp thoại/PDF/in | Mở picker và viewer trên OS cho cả phiếu bán và phiếu nhập từ server, chọn A4/A5 và dọc/ngang, lưu/mở PDF, hủy picker, thử vị trí không ghi được và viewer không khả dụng. Kiểm lề, font tiếng Việt, trang ngắt và dòng cuối. Ghi riêng kết quả viewer, hộp thoại và hủy in, thiếu printer, và bản in vật lý theo driver/khổ/hướng. | **NOT_RUN**. |
| G-AD-07B-03 · offline → online | Mở Sales và Goods Receipt với fixture đã đọc, ngắt mạng, chỉnh dòng và lưu nháp cục bộ. Đóng/mở, khôi phục raw text, line identity và baseline. Kết nối lại, đăng nhập actor gốc, kiểm quyền/capability và lấy dữ liệu server được phép. Quan sát client không tự gửi. Sau khi review và chủ động gửi, đối chiếu trạng thái server và số lần ghi bằng API/SQL. | **NOT_RUN** xuyên suốt trên candidate. |
| G-AD-07B-03 · mất ACK → restart/upgrade | Trong fixture riêng, làm mất ACK sau khi ghi thành công để giữ PendingUnknown. Kiểm nguyên vẹn draft và journal qua đóng/mở, rồi qua cài side-by-side từ package trước đã ghim sang đúng candidate. Đọc kết quả dưới actor/origin/protocol gốc. Kiểm actor sai và lỗi đọc vẫn giữ fence. Đối chiếu exact identity, settlement và số lần ghi trước/sau qua SQL oracle. Ca giữ pending xuyên upgrade dùng dữ liệu tổng hợp riêng, khác quy trình nâng cấp vận hành. | **NOT_RUN** xuyên suốt trên candidate. Storage fixture tự động xem hồ sơ candidate. |
| G-AD-07B-03 · đọc lại tồn kho | Sau lần ghi được phép trong fixture, mở lại tồn kho/thẻ kho, đổi filter và đối chiếu kết quả server với SQL. Quan sát thao tác trên tab chứng từ không bị khóa bởi truy vấn đọc. | **NOT_RUN** trên candidate. |

Với regression hiệu năng, ghi mẫu chứng từ, số dòng/cột, số tab, cấu hình phần cứng và viewport/scale. Đo thời gian mở, tìm sản phẩm, đổi tab, cuộn và lưu nháp trên candidate cùng baseline xác định, dùng cùng workload. Ghi riêng số lần lặp, thời gian phản hồi và mức dùng bộ nhớ quan sát được nếu đã đo. Đo hiệu năng desktop của candidate hiện **NOT_RUN**.

## Evidence lịch sử dùng để chọn ca regression

| Nguồn | Phần đã quan sát và phần còn thiếu ở candidate |
| --- | --- |
| [AD-00D](../../../evidence/ad-00d/README.md) | Laptop Windows x64 26H2, build 26300.9974, scale 100%, spike Nested framework-dependent tại `bb0405e856bd388bfde87fc60f671adaaabcb659`. Qua workflow lookup bằng phím/chuột. Native composition đang hoạt động, UIA TextPattern selection, screen reader và mixed DPI còn mở. |
| [AD-01B](../../../evidence/ad-01b/runs/50782fbad4b9cacb1487100797cb56a87b4a7c4e/win-x64/README.md) | Probe cửa sổ Win32 thật và routed events trong process trên Windows 11 x64 build 26300, một màn hình 100%. Qua vòng đời workspace và nhãn tab Light. Bàn phím OS, IME và chuyển màn hình mixed DPI còn mở. |
| [AD-05B](../../../evidence/ad-05b/README.md#httpssql--provenance-và-raw-oracle) | HTTPS/SQL tổng hợp xác minh quyền đọc độc lập và dữ liệu tồn kho/thẻ kho sau Post cùng oracle. Native interaction của Inventory, Sales và Goods Receipt còn mở. |
| [AD-06](../../../evidence/ad-06/README.md) | Render mẫu tiếng Việt và probe Windows với SaveFilePicker, viewer Edge và hủy print preview. Lượt probe ở source lịch sử, dùng fixture. HTTPS/SQL AD-06, viewer/picker Linux/macOS và driver/bản in vật lý còn mở. |
| [AD-07A](../../../evidence/ad-07a/README.md) | Upgrade storage fixture chạy từ package đã giải nén trên ba RID. Hai probe HTTPS/SQL kiểm riêng WEB4/WEB5 qua restart/upgrade theo các SHA trong hồ sơ. Luồng desktop và HTTPS/SQL kết hợp trên cùng archive AD-07B còn mở. |

## Ghi kết quả

Lưu record theo [test policy](../../test-policy.md#evidence-đủ-để-review), gồm scenario, thời điểm UTC, client SHA, hash archive và manifest, nguồn và checksum backend artifact, backend capability/deployment identity đã lược bỏ dữ liệu nhạy cảm và seed tổng hợp. Bổ sung versions của OS, session/backend đồ họa, compositor, bộ gõ/layout bàn phím, font, màn hình/scale, screen reader, viewer, printer/driver theo ca. Đính kèm command hoặc trình tự thao tác, kết quả quan sát, số ca thực tế và hash của báo cáo đã redaction. Ghi `NOT_RUN` cho ca chưa thực hiện và `SKIPPED` chỉ khi runner thật sự bỏ qua ca. B giữ **NOT REQUESTED**.

Ma trận hiện ghi phạm vi dùng candidate nội bộ và các môi trường đã có evidence tự động hoặc lịch sử. Công bố hỗ trợ desktop theo từng OS/session cần các ca native và luồng xuyên suốt khớp artifact. Điều kiện còn mở được theo dõi ở [roadmap](../../../roadmap/README.md).
