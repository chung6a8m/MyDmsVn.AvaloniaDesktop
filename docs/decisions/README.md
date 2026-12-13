# Quyết định Owner

Đây là nơi ghi quyết định sản phẩm/kiến trúc của **MyDmsVn.AvaloniaDesktop**. Trạng thái thực thi nằm riêng tại [roadmap](../roadmap/README.md).

| Quyết định | Ngày | Trạng thái | Phạm vi |
| --- | --- | --- | --- |
| [OWN-AD-01](OWN-AD-01.md) | 2026-12-01, Asia/Bangkok | APPROVED | Kiến trúc Avalonia, stack, offline nháp, docking, recovery, kiểm thử và roadmap AD |
| [OWN-AD-02](OWN-AD-02.md) | 2026-12-02, Asia/Bangkok | APPROVED | Nested từ ProDataGrid chính thức, lookup trong ô và kiểm chứng AD-00D |
| [OWN-AD-03](OWN-AD-03.md) | 2026-12-12, Asia/Bangkok | APPROVED | Laptop Release: LaptopWinX64, win-x64, framework-dependent; CI Default giữ nguyên |
| [OWN-AD-04](OWN-AD-04.md) | 2026-12-13, Asia/Bangkok | APPROVED | LaptopNative cho Dev A và Backend verification từ Client; SQL native, không container, CI giữ nguyên |

Kết quả đánh giá kỹ thuật [AD-00B — grid, lookup và Dock](ad-00b-grid-lookup-dock.md) giữ số đo và giới hạn trong lượt thử ban đầu. [OWN-AD-02](OWN-AD-02.md) chốt renderer sau đánh giá.

Owner đã đồng ý với đề xuất trong cuộc trò chuyện và yêu cầu commit tài liệu cùng các Git files vào repository chính `chung6a8m/MyDmsVn.AvaloniaDesktop`. Việc ghi nhận này không yêu cầu duyệt lại cùng kiến trúc.

Các quyết định của VPS được dẫn làm bối cảnh và contract nguồn, không tự trở thành trạng thái hay quyền thực thi của repository này. Khi một increment phát hiện cần thay đổi đáng kể hướng đã duyệt, ghi rõ phương án, tác động và quyết định bổ sung; những chi tiết triển khai thông thường được giải quyết trong phạm vi yêu cầu đang có.
