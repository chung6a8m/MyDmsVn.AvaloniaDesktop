# AD-00D — Thiết kế editor chứng từ Nested và lookup inline

AD-00D chứng minh hành vi soạn dòng với dữ liệu tổng hợp trong spike `spikes/ad-00b/`. Các increment sản phẩm sở hữu tích hợp backend, lưu nháp bền vững, quyền và posting. [OWN-AD-02](../decisions/OWN-AD-02.md).

## Ranh giới giữa lưới, lookup và dữ liệu dòng

| Thành phần | Trách nhiệm |
| --- | --- |
| Document editor | Sở hữu tập dòng theo `LineId`, lifecycle document và quyền chuyển sang ô/dòng tiếp theo. Ngoài ô edit, cột Product hiển thị mã của sản phẩm đã commit và dùng ID làm fallback. Popup hiển thị mã, tên và đơn vị. |
| Adapter cho ProDataGrid | Dùng Nested từ package chính thức, liên kết vòng đời ô edit với dòng đích, xử lý phím do grid sở hữu và chuyển focus khi commit thành công. Không nhận dạng dòng bằng chỉ số hiển thị hoặc ProductId. |
| Text editor lookup tái sử dụng | Nhận text/caret/focus, hiển thị danh sách neo vào ô edit, quản lý highlight, chọn ứng viên và validation. Popup tránh lấy focus khỏi textbox chỉ vì nhận kết quả hoặc di chuyển highlight. |
| Provider tổng hợp | Trả kết quả lookup theo mã/tên cho fixture, có cancellation. Có thể kiểm thử thứ tự response đảo ngược. Không cần dịch vụ VPS để chạy AD-00D. |
| Dòng chứng từ | Sở hữu một lựa chọn sản phẩm đã commit gồm ID, mã, tên, đơn vị, và các trường số lượng, đơn giá, Gift độc lập. Dòng khác có thể dùng cùng ProductId. |

### Phiên sửa sản phẩm

1. Mở phiên cho cặp document/LineId hiện hành và một edit generation mới. Khi vào edit bằng ký tự in được, chính ký tự đó là đầu của query. Khi vào bằng F2 hoặc nhấp đúp, bắt đầu từ giá trị hiển thị của dòng.
2. Text là query đang nhập. Thay query làm mất lựa chọn chờ commit của query cũ. Di chuyển trong danh sách chỉ đổi highlight. Editor chỉ dùng response khi document, dòng, phiên sửa và phiên query vẫn trùng.
3. Enter, Tab hoặc Shift+Tab giải quyết edit bằng lựa chọn đang highlight trong kết quả hiện hành hoặc mã/tên khớp chính xác với một sản phẩm duy nhất. Nhấp một kết quả xác lập ứng viên qua cùng đường commit. Khi text đã sửa thiếu lựa chọn hợp lệ, kể cả khi có nhiều kết quả khớp chính xác khác ProductId và chưa chọn một kết quả cụ thể, giữ text, focus và lỗi tại ô. Giá trị commit giữ nguyên trong lúc chỉ nhập, tìm, highlight hoặc hủy. Tab/Shift+Tab chuyển focus sau khi ô hiện tại được giải quyết hợp lệ.
4. Commit được chấp nhận ghi cả bốn thuộc tính sản phẩm từ cùng ứng viên trên đúng dòng. Số lượng, đơn giá và Gift được bảo toàn. Xử lý commit lặp chỉ được có một hiệu ứng. Dòng bị xóa hoặc phiên hết hiệu lực từ chối hoàn tất.
5. Escape khi popup mở đóng danh sách, khôi phục text hiển thị đã commit trước khi bắt đầu edit và giữ ô trong chế độ sửa. Escape lần hai hủy phiên edit. Khi chuyển dòng, xóa dòng, đổi document hoặc đóng document, hủy công việc đang chờ của phiên kết thúc. Việc tái dùng editor bắt đầu với state của dòng mới. Generation check loại callback cũ dù provider trả về sau cancellation.

F4 hoặc Alt+Down trong ô đang sửa mở kết quả cho query hiện tại và giữ focus ở textbox. Các phím mũi tên lên/xuống khi popup mở chỉ thay đổi kết quả highlight. Home/End/PageUp/PageDown giữ hành vi của textbox. Enter có hoặc không kèm Shift/Ctrl/Alt đều đi qua cùng bước giải quyết/validation và không dùng modifier để chuyển dòng. Enter giải quyết ứng viên hiện hành và commit theo đường của grid. Bàn phím giữ logic di chuyển ô thông thường khi popup đã đóng và không có lỗi pending. Tab và Shift+Tab chỉ chuyển sang ô sửa hợp lệ tiếp theo hoặc trước đó sau khi ô hiện tại được commit hợp lệ.

## Tham chiếu hành vi từ WinForms

- Adapter Sales trong **VPS SourceGrid** dùng lookup cho sản phẩm và decimal editor riêng cho số lượng và đơn giá. Nó khởi tạo editor bằng F2, AnyKey hoặc nhấp đúp. Nó kiểm phiên, dòng và cell trước khi nhận ứng viên, chặn text pending hoặc candidate không còn admissible, và chỉ áp giá trị đã validate. VPS có cơ chế riêng cho đơn vị của sản phẩm mới. AD-00D lấy bộ bốn thuộc tính từ một kết quả tổng hợp. [Khởi tạo editor, VPS `4dc014e`](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/src/MyDmsVn.Desktop.WinForms/SalesReceiptLinesGridAdapter.cs#L49-L82) · [Phiên edit, validate và commit](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/src/MyDmsVn.Desktop.WinForms/SalesReceiptLinesGridAdapter.cs#L460-L548).
- `BootstrapLookupBox` của **WinFormsKit** tách committed selection, pending text và highlight. Focus ở editor khi duyệt kết quả. Control giải quyết giá trị trước traversal và reset context khi tái sử dụng editor. Quy tắc exact match/clear/add-new và mở popup của control WinForms có policy riêng. AD-00D giải quyết ứng viên khi có thao tác xác nhận và dùng Escape hai bước nêu trên. [Lookup contract, Kit `50567045`](https://github.com/chung6a8m/MyDmsVn.WinFormsKit/blob/5056704527c3ac19d7dc0518e8f75e482177ad0f/docs/components/controls/BOOTSTRAP_LOOKUP_BOX.md).

Đây là tham chiếu hợp đồng hành vi. Editor build từ source repository này và gói Avalonia trong lockfile. Chọn theo kết quả tổng hợp minh họa luồng ID/mã/tên/đơn vị. Tập option và điều kiện chấp nhận sản phẩm trong AD-04A phải theo contract Sales đã ghim. [Backend pin và ranh giới tích hợp](../contracts/backend-integration.md).

## Chứng cứ

Headless xác nhận trạng thái editor, hiệu lực Nested, focus mô phỏng, hành vi bàn phím, tính nguyên tử và race với provider giả. Probe chỉ đọc thông tin layout và assembly ở đúng pin ProDataGrid để xác định backend và footprint của lần chạy. Chạy native Windows kiểm riêng các thao tác trong desktop session và ghi snapshot/screenshot theo ca. UIA TextPattern selection, phát âm qua screen reader, native IME đang composition, mixed DPI và độ rõ của nhãn tab LightDock trong theme Light tiếp tục theo backlog. Focus keyboard và focus editor khi popup mở thuộc phạm vi AD-00D. [Hồ sơ AD-00D](../evidence/ad-00d/README.md) · [Ca kiểm chứng](../evidence/ad-00d/cases.json).
