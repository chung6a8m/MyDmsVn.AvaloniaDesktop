# AD-00C — Qualification của grid trước khi dùng editor

Ngày 2026-12-01, Owner yêu cầu merge PR #2 đã sửa, làm candidate trong PR riêng, kiểm trên laptop Windows và ghi phương án dự phòng. AD-00B giữ kết quả ProDataGrid INCONCLUSIVE và Nested FAIL tiêu chí virtualization ngang. AD-00C chỉ thay đổi spike synthetic. [Thiết kế](../superpowers/specs/2026-12-01-ad-00c-grid-qualification-design.md) · [Số đo và dependency](../evidence/ad-00c/README.md) · [Roadmap](../roadmap/README.md).

**Quyết định về shell.** AD-01A có thể triển khai runtime/DI/shell với Dock đã kiểm và document content trung tính sau AD-00A/AD-00B. AD-01A chưa bắt đầu. Bất kỳ phần nào cần chọn grid nhập liệu, kể cả Sales, vẫn phải chờ kết quả qualification và quyết định adoption của AD-00C. Không chuyển mã giả lập của spike thành feature sản phẩm.

**Candidate trong đợt đầu.** ProDataGrid 12.2.0 dùng source pin, một patch giữ editor và accessor cho 40 cột. Headless đã chứng minh display surface và gõ tiếp qua layout ngang. Đưa dòng đi khỏi viewport theo chiều dọc giữ raw/caret nhưng khi quay về mất focus. Owner cần kết quả native thực về keyboard/IME, Dock, DPI và giới hạn còn lại trước quyết định editor. [Quy trình Windows](../development/prompts/ad-00c-laptop-verification.vi.md).

**Nếu cần giữ Nested**, đo trên cùng fixture và workload thực, ghi chi phí cell, độ trễ, allocation, giới hạn số cột/dòng/chứng từ và điều kiện máy. Ngoại lệ cần Owner chấp nhận workload và chi phí đo được. Giữ nguyên FAIL lịch sử của tiêu chí ngang.

**Nếu vẫn thiếu hành vi bắt buộc**, đánh giá TreeDataGrid hiện hành trên cùng fixture và bộ ca raw edit, LineId, Gift, commit/cancel, IME, Dock và virtualization. Tài liệu Avalonia đã đối chiếu ngày 2026-12-01 mô tả gói Pro trở lên, license key và horizontal cell recycling. Kiểm lại version/quyền sử dụng trước thử nghiệm; purchase, adoption và release cần quyết định riêng. [TreeDataGrid](https://docs.avaloniaui.net/controls/data-display/structured-data/treedatagrid) · [CellsPresenter](https://docs.avaloniaui.net/api/avalonia/controls/primitives/treedatagridcellspresenter).

TableView hiện chỉ đọc và realize toàn bộ cột. Nó không đáp ứng bài toán nhập liệu/viewport ngang đang thử. Phạm vi dừng ở candidate có pin hoặc thử nghiệm so sánh được cấp phép. [TableView](https://docs.avaloniaui.net/controls/data-display/structured-data/tableview).

## Phạm vi Owner duyệt ngày 2026-12-02

Tiếp tục đầu tư Virtualized trong một đợt tập trung. Đo Nested trên cùng workload để đánh giá fallback. Hai câu hỏi ưu tiên là khả năng đọc active editor qua UI Automation và khả năng giữ VirtualSurface với các cột Sales đại diện. Workload nhiều chứng từ là thăm dò. TreeDataGrid nằm ngoài đợt này. Quyết định adoption và ngoại lệ cho Nested vẫn mở. [Kế hoạch](../superpowers/plans/2026-12-02-ad-00c-focused-qualification.md).
