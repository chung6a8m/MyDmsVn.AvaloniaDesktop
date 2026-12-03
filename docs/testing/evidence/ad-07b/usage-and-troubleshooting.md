# Cài đặt và xử lý sự cố MyDmsVn.AvaloniaDesktop

Dùng hướng dẫn này cho candidate nội bộ đã được cấp quyền truy cập. Chọn đúng source SHA, RID và checksum trong hồ sơ trước khi tải. Tra cứu các kịch bản đã được kiểm chứng trên từng môi trường. [Hồ sơ AD-07B](README.md)

## Cài và mở

1. Chọn `win-x64` cho Windows x64, `linux-x64` cho Linux x64 hoặc `osx-arm64` cho macOS Apple Silicon. Mở [hồ sơ candidate](README.md) tại commit của hồ sơ đã được xác nhận trên repository GitHub chính thức. Chọn đúng RID và tải từ workflow run, artifact ID đã ghi trong hồ sơ. Nếu artifact hết hạn, lấy lại bản đã lưu được phép hoặc dùng candidate mới có hồ sơ của chính bản đó.
2. Đối chiếu `version`, `rid` và full source SHA (`clientCommit`) của `candidate.json` với [record đóng gói được ghim trong hồ sơ GitHub](package-evidence.json). Tính SHA-256 của **archive ứng dụng `.tar.gz`** bằng `Get-FileHash -Algorithm SHA256 <archive>` trên Windows, `sha256sum <archive>` trên Linux hoặc `shasum -a 256 <archive>` trên macOS. So với `archiveSha256` trong cùng record của RID đã chọn. File `.sha256` đi kèm chỉ dùng để đối chiếu thêm. Dừng nếu bất kỳ định danh hoặc checksum đã kiểm nào lệch. Candidate này unsigned và chưa notarize. Khi chính sách của máy chặn thực thi, báo quản trị viên để kiểm tra nguồn và chính sách.
3. Tạo thư mục tạm trống cạnh thư mục cài dự định, ngoài các thư mục dữ liệu. Chạy `tar -xf <archive> -C <thu-muc-tam>`. Sau khi giải nén thành công, đổi tên thư mục tạm thành `<version>-<rid>-<full-client-commit>`, ví dụ `1.1.0-ad07a.1-win-x64-2de9661833d596cef5687d84bc4e4f77cb40c12b`. Nếu thư mục đích đã tồn tại, dừng bước cài và kiểm tra bản hiện có. Giữ nguyên thư mục cũ, tránh ghi đè hoặc giải nén thêm vào đó. Giữ cả executable, tài nguyên và thư viện đi kèm.
4. Mở `MyDmsVn.AvaloniaDesktop.exe` trên Windows. Trên Linux/macOS, vào thư mục đã giải nén rồi chạy `./MyDmsVn.AvaloniaDesktop` trong phiên desktop. Gói có sẵn .NET runtime. Thư viện hệ thống, phiên desktop và trình xem PDF do môi trường máy cung cấp. [Hướng dẫn đóng gói](../../../../build/packaging/README.md)

## Kết nối và nhập chứng từ

1. Trong **Kết nối**, điền **Tên hồ sơ** và **Địa chỉ máy chủ HTTPS** do quản trị viên cung cấp, ví dụ `https://dms.example.com`. Chỉ nhập origin, gồm scheme, host và cổng nếu cần. Điền tài khoản và mật khẩu rồi chọn **Đăng nhập**. Kiểm tra tên tài khoản, hồ sơ và origin hiển thị trước khi nhập liệu. Quyền đọc do máy chủ cấp được liệt kê trong cùng màn hình. Ứng dụng giữ thông tin phiên trong RAM. Sau khi khởi động lại, đăng nhập lại để nhận phiên và quyền hiện hành.
2. Vào **Bán hàng** → **Lập phiếu bán**, hoặc **Nhập hàng** → **Lập phiếu nhập**. Điền ngày, dùng **Tìm** để chọn khách hàng đối với phiếu bán, rồi chọn kho và nhân viên theo nghiệp vụ. Chọn **Thêm dòng** để nhập sản phẩm và số lượng. Kiểm tra đơn giá bán hoặc đơn giá nhập theo loại phiếu, cùng cột hàng tặng nếu áp dụng.
3. Trong ô sản phẩm, gõ mã/tên, nhấn `F2` hoặc nhấp đúp để sửa. `F4` hoặc `Alt+↓` mở danh sách khi đang sửa. Dùng ↑/↓ để chọn, rồi nhấn `Enter` hoặc nhấp kết quả. `Tab` và `Shift+Tab` chuyển ô sau khi lựa chọn hợp lệ. Nếu ô báo lỗi, chọn đúng sản phẩm trong kết quả hiện hành. Khi popup mở, `Esc` đóng danh sách và khôi phục giá trị hiển thị trước đó. Nhấn `Esc` thêm lần nữa để hủy sửa ô. Tìm sản phẩm mới cần phiên máy chủ có quyền đọc. [Vòng đời lookup](../../../architecture/inline-product-lookup.md)
4. Chọn **Lưu nháp cục bộ** và kiểm tra trạng thái lưu trên máy. Khi online, kiểm tra nội dung rồi chọn **Lưu nháp máy chủ** nếu muốn gửi bản nháp. Kiểm tra trạng thái máy chủ trước khi chọn **Ghi sổ**. Ghi sổ là thao tác riêng, cần quyền và điều kiện máy chủ hiện hành. Tồn kho, giá vốn và kết quả ghi sổ lấy theo máy chủ.

## Làm việc offline và đối soát

- Khi mất mạng giữa phiên, tiếp tục sửa nháp cục bộ trong phạm vi hồ sơ đang được cấp. Kiểm tra **Lưu nháp cục bộ** thành công trước khi đóng tab hoặc thoát. Giá trị dự tính trên phiếu chỉ dùng để xem trước. Kết nối trở lại không tự gửi nháp hoặc ghi sổ.
- Sau khi mở lại ứng dụng, đăng nhập bằng đúng tài khoản nghiệp vụ, hồ sơ và origin trên cùng tài khoản hệ điều hành để truy cập nháp đã lưu. Trong **Bán hàng** hoặc **Nhập hàng**, chọn **Tải nháp cục bộ**, chọn nháp dưới **Nháp trên máy này** rồi chọn **Mở nháp cục bộ**. Nếu báo lỗi lưu, giữ ứng dụng mở để giữ nội dung còn trong RAM và xử lý lỗi dung lượng hoặc quyền ghi trước khi thử lưu cục bộ lại.
- Khi ứng dụng báo **Chờ đối soát** hoặc mất phản hồi sau khi gửi, giữ nguyên bản nháp và journal. Dùng **Kết nối** → **Kiểm tra thao tác chờ đối soát** để đọc trạng thái và xem hướng dẫn nếu ứng dụng yêu cầu mở tính năng tương ứng. Trong nháp phiếu bán hoặc phiếu nhập, chọn **Đối soát yêu cầu** bằng tài khoản đã gửi khi editor còn báo chờ đối soát. Thao tác đối soát kiểm tra kết quả của lần gửi cũ.
- Khi máy chủ xác nhận đúng thao tác đã hoàn tất (`COMMITTED`), kiểm tra chứng từ và trạng thái trả về. Nếu ứng dụng hiển thị quyết định hợp lệ rằng yêu cầu chưa thực hiện (`NOT_EXECUTED`), xem quyết định rồi chọn **Xác nhận đã xem quyết định** ở phiếu bán hoặc **Xác nhận chưa thực hiện** ở phiếu nhập khi nút được bật. Kiểm tra lại bản máy chủ và nội dung dự định trước khi chủ động tạo yêu cầu mới. Khi xung đột phiên bản, dùng **Mở lại bản máy chủ** khi có thể và rà soát bản nháp trước lần gửi tiếp theo.
- Nếu vẫn chưa rõ kết quả, ngừng các thao tác ghi tới origin đó, giữ nguyên tài khoản hệ điều hành và báo Owner. Timeout, mất mạng, 404/409/5xx, kết quả hết hạn hoặc không thấy dòng trên máy chủ đều có thể để yêu cầu ở trạng thái chưa xác định. Giữ journal để đối soát và tránh gửi lại. Nhiều tab, nhiều tiến trình và tài khoản nghiệp vụ khác trên cùng tài khoản hệ điều hành vẫn dùng chung khóa ghi của origin. [Quy tắc đối soát và khóa ghi](../../../architecture/offline-and-recovery.md)

## Xuất PDF và in

1. Trong **Bán hàng** hoặc **Nhập hàng**, chọn phiếu trong danh sách máy chủ, rồi chọn **Bản xem trước PDF**. Cần phiên online có quyền đọc chi tiết. PDF dùng chi tiết máy chủ ở lần đọc hiện tại và mang nhãn **BẢN XEM TRƯỚC CỤC BỘ**. Hãy lưu nháp máy chủ trước nếu cần đưa phiên bản đang sửa lên máy chủ để xem PDF.
2. Chọn **A4/A5** và **Dọc/Ngang**. Chọn **Lưu PDF** để mở hộp thoại chọn vị trí, hoặc **Mở PDF để in** để chuyển bản xem trước sang trình xem mặc định. Khi không mở được viewer, lưu PDF rồi mở bằng một trình xem đã cài. Nếu lưu thất bại, kiểm tra quyền ghi, dung lượng và tệp đích rồi chọn lại.
3. Trong viewer, chọn máy in, khổ và hướng giấy tương ứng. Kiểm tra xem trước, lề, chữ tiếng Việt và vị trí ngắt trang trước khi in. Khi viewer thấy PDF nhưng không thấy máy in, kiểm tra máy in và driver ở hệ điều hành. [Hướng dẫn và kết quả in AD-06](../../../evidence/ad-06/README.md)

## Cập nhật thủ công và bảo toàn dữ liệu

1. Kiểm tra ứng dụng đã lưu nháp cục bộ. Nếu còn yêu cầu chưa đối soát hoặc đọc journal thất bại, giữ phiên bản hiện tại, hoàn tất đối soát và báo Owner nếu chưa xử lý được. Đóng mọi tiến trình ứng dụng của cùng tài khoản hệ điều hành trước khi chuyển phiên bản.
2. Sao lưu settings, layout, draft và pending tại các vị trí dưới đây sau khi chắc chắn đã dừng mọi tiến trình ghi. Nếu còn WAL, journal hoặc có lỗi lưu trữ, giữ nguyên toàn bộ tập tin và dùng quy trình backup SQLite nhất quán. Draft SQLite mặc định chưa mã hóa. Giữ bản sao lưu riêng tư theo quyền hệ điều hành.
3. Xác minh bản mới theo hồ sơ của chính bản đó rồi cài vào thư mục `<version>-<rid>-<full-client-commit>` riêng. Ghi lại đường dẫn, version, RID, full SHA và checksum archive của cả hai bản để phân biệt khi trùng version. Mở bản mới thủ công, đăng nhập đúng hồ sơ/tài khoản và kiểm tra nháp cùng trạng thái đối soát trước khi ghi. Khi cần rollback, giữ cả snapshot trước cập nhật lẫn dữ liệu hiện tại. Chọn bản cũ bằng định danh và đường dẫn đã ghi, đối chiếu với hồ sơ của bản cũ. Chỉ mở binary đó khi đã xác nhận tương thích schema/protocol và mọi ghi đã được đối soát. Bản sao cũ không thể xác định kết quả của yêu cầu đã gửi sau lúc sao lưu.
4. Khi gỡ ứng dụng, đóng ứng dụng và xóa đúng thư mục chương trình đã giải nén. Giữ các thư mục dữ liệu để lần cài sau có thể truy cập nháp và tiếp tục đối soát. [Quy trình cài cạnh nhau của AD-07A](../../../../build/packaging/README.md#nâng-cấp-rollback-và-gỡ)

| Hệ điều hành | Settings, bố cục và nháp | Pending và log |
| --- | --- | --- |
| Windows | `%LOCALAPPDATA%\MyDmsVn\settings` và `%LOCALAPPDATA%\MyDmsVn\drafts` | `%LOCALAPPDATA%\MyDmsVn\pending` và `%LOCALAPPDATA%\MyDmsVn\logs` |
| Linux | `$XDG_CONFIG_HOME/MyDmsVn/settings` và `$XDG_DATA_HOME/MyDmsVn/drafts`. Mặc định tương ứng `~/.config` và `~/.local/share`. | `~/.local/share/MyDmsVn/pending` theo home của tài khoản hệ điều hành. Log trong `$XDG_STATE_HOME/MyDmsVn/logs`, mặc định dưới `~/.local/state`. |
| macOS | `~/Library/Application Support/MyDmsVn/settings` và `~/Library/Application Support/MyDmsVn/drafts` | `~/Library/Application Support/MyDmsVn/pending` theo home của tài khoản hệ điều hành và log trong `~/Library/Logs/MyDmsVn`. |

## Thu thập thông tin khi cần hỗ trợ

| Triệu chứng | Thông tin và cách kiểm tra |
| --- | --- |
| Ứng dụng không mở | Xác nhận RID theo CPU, đối chiếu SHA-256, kiểm tra đã giải nén đủ archive và chính sách thực thi. Ghi phiên bản hệ điều hành, CPU và phiên desktop. Trên Linux, phân biệt X11, XWayland và Wayland native. |
| Không đăng nhập được hoặc mất quyền | Kiểm tra origin, DNS/mạng, giờ hệ thống và chuỗi tin cậy của chứng chỉ HTTPS. Nếu báo hết phiên, đăng nhập lại. Nếu thiếu quyền, kiểm tra **Quyền đọc do máy chủ cung cấp** và nhờ quản trị viên rà quyền hiện hành. Nếu một lần ghi đã gửi trước khi phát sinh lỗi, tiếp tục theo quy trình đối soát. |
| Lookup, IME, caret hoặc dock có lỗi | Ghi bộ gõ và chế độ nhập, ô đang sửa, trình tự phím, trạng thái popup, theme, mức scale của từng màn hình và thao tác chuyển màn hình/dock. Dùng phiếu tổng hợp khi tái hiện. |
| Không thấy nháp hoặc đang chờ đối soát | Kiểm tra tài khoản hệ điều hành, tên hồ sơ, origin và tài khoản nghiệp vụ ban đầu. Ghi nguyên trạng thái hiển thị đã loại dữ liệu nhạy cảm. Giữ nguyên các tập tin lưu trữ và chuyển cho Owner qua kênh được phép nếu lỗi vẫn còn. |
| PDF không lưu, không mở hoặc không in | Tách ca lưu tệp, mở viewer, mở hộp thoại in và bản giấy. Ghi phiên bản viewer, driver, khổ/hướng giấy, thông báo lỗi và bước tái hiện trên phiếu tổng hợp. |

Kèm version, source SHA, RID, checksum, thời điểm có múi giờ và các bước tái hiện. Có thể lấy các sự kiện khởi động, tắt hoặc lỗi từ `runtime.log` ở thư mục log tương ứng. Khi cần đối chiếu thao tác ghi, chỉ gửi mã tương quan hoặc ID thao tác được phép qua kênh hỗ trợ. Giữ mật khẩu, token, cookie, nội dung chứng từ, toàn bộ draft DB và journal ngoài ticket hoặc PR. [Chính sách bằng chứng](../../test-policy.md)
