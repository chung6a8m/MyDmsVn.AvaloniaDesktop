# Kết luận qualification

**Tiếp tục giữ Virtualized làm candidate. Chưa đủ điều kiện adoption cho cả hai mode.** Tám cột Sales thử nghiệm giữ được surface có dữ liệu, số ô attached thấp khi sửa và nhập raw theo culture. Các ca âm chỉ ra các tùy chọn có thể buộc cả grid chuyển về Flat. Ma trận phân biệt yêu cầu, cách thể hiện thử nghiệm và giả định. [Ma trận cột](column-compatibility.csv).

## Nhập liệu và accessibility

- Trên parent .3, sau khi quay từ Gift về Price đã mở, TextBox Virtualized chưa attach tại thời điểm được yêu cầu nhận focus. Đã thấy Grid nhận phím và raw giữ nguyên. Candidate chuẩn bị đúng editor ở đích điều hướng. Cả hai culture và hai renderer đã gõ được chữ số trong cùng chuỗi input. [So sánh headless](runs/80a82747c9a1a5a4dc0b56031f9fb29e4e2753f9/win-x64/focus-diagnosis.md).
- Lần cuộn ra ngoài viewport theo dọc làm ẩn hoặc detach editor và làm sụp selection. Việc lưu selection và theo dõi owner cho phép trả phím về đúng dòng. Review phát hiện thêm lỗi khi thumb đi qua nhiều vị trí. Bản sửa tiếp theo giữ quyền khôi phục qua cả lần kéo và hủy khi người dùng chuyển focus. [Chuỗi trước/sau](runs/b118999250bca17f152789c28bc0e4cc08f259a2/win-x64/gradual-thumb.md).
- Trên Windows, truy vấn trực tiếp editor theo focus và theo điểm đọc được Edit/Name/ID/Value với hai kích cỡ document trong đợt này. Truy vấn kiểm tra toàn bộ chuỗi cha và truy vấn trực tiếp có kết quả khác nhau. E_FAIL của laptop .2 vẫn là quan sát lịch sử chưa xác định được nguyên nhân. Cả plain TextBox, Nested và Virtualized đều thiếu TextPattern để lấy selection. TextBoxAutomationPeer của Avalonia tại pin này triển khai IValueProvider. Chưa có bằng chứng đọc selection hoặc phát âm thông báo validation bằng screen reader. [Source của framework](https://github.com/AvaloniaUI/Avalonia/blob/12.2.0/src/Avalonia.Controls/Automation/Peers/TextBoxAutomationPeer.cs).
- Bản .2 từng paste nhầm giá trị. Lượt mới kiểm tra payload synthetic của đúng process trước Ctrl+V và đối chiếu sau undo. Nguyên nhân của lượt lỗi .2 vẫn mở. [Baseline gốc](historical/README.md).

## Số đo Windows

Cùng source `80a82747c9a1a5a4dc0b56031f9fb29e4e2753f9`, .NET 10.0.15, vi-VN, 1280 × 800, scale 1. Mỗi cặp dùng process mới. Stress mở một chứng từ 10.000 × 40 và một chứng từ hai dòng. Sales mở hai chứng từ 10.000 × 8. Đơn vị bộ nhớ là MiB.

| Fixture | Renderer | Logical rows / plans lúc idle | Owned / attached lúc idle | Owned / attached lúc sửa Price | Working set idle → sau Escape ở Gift |
| --- | --- | ---: | ---: | ---: | ---: |
| stress | virtualized | 19 / 11 | 0 / 0 | 40 / 1 | 205.1 → 214.9 |
| stress | nested | 19 / 0 | 760 / 760 | 800 / 800 | 262.0 → 311.0 |
| sales | virtualized | 19 / 7 | 0 / 0 | 8 / 1 | 203.4 → 221.2 |
| sales | nested | 19 / 0 | 152 / 152 | 160 / 160 | 226.3 → 280.4 |

Mỗi lượt tới extent − viewport rồi trở về được đối chiếu với cột, dòng cuối và LineId. Escape kết thúc edit cell; hàng compatibility vẫn có thể còn tồn tại. Số đo không đủ để suy ra leak, giới hạn tài nguyên hay SLO. Managed allocations của UI thread, working set và private bytes có ý nghĩa riêng. Snapshot interval bao gồm nhịp input, render và chờ đo. Chưa đo census của native heap. [Raw và CSV native](runs/80a82747c9a1a5a4dc0b56031f9fb29e4e2753f9/win-x64/native-measurements/manifest.json) · [So sánh headless với hai grid cùng hiện sau split](runs/80a82747c9a1a5a4dc0b56031f9fb29e4e2753f9/win-x64/columns-headless/README.md).

## Quyết định còn mở

Giữ active composition và mixed-DPI là NOT_RUN. Máy có UniKey, một màn hình 96 DPI. Kiểm chứng selection qua accessibility vẫn FAIL. Owner cần quyết định có đầu tư riêng cho TextPattern/selection và kiểm chứng các cấu hình còn thiếu trước adoption hay không. Chưa có workload/tài nguyên/ngoại lệ hành vi được duyệt để thay bằng Nested. AD-00C vẫn IN_PROGRESS. [Roadmap](../../../roadmap/README.md).

Ở candidate sau review, 43 dòng quan sát native đạt, 4 dòng đọc selection qua TextPattern thất bại, 3 tình huống chưa chạy (active composition, mixed-DPI, lời đọc screen reader). UniKey tạo được chuỗi `trà` và các snapshot ghi preedit rỗng. Khi đóng chứng từ đang chờ lookup, snapshot nhận diện đúng document bị dispose và document còn lại vẫn tra được. F3-01 thử riêng close/float/close-window khi con trỏ ở TextBox có focus. F3-02 giữ snapshot sau redock dạng split. Ở theme Light, ảnh PrintWindow cho thấy nhãn tab Dock khó đọc; chưa có kết quả đo tương phản cho tab đó. [Bằng chứng native và phạm vi provider](native-method.md).
