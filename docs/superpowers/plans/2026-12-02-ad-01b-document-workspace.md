# Kế hoạch triển khai AD-01B

Áp dụng [blueprint AD-01B](../../roadmap/implementation-roadmap.md#ad-01b--document-workspace), [OWN-AD-01](../../decisions/OWN-AD-01.md) và [OWN-AD-02](../../decisions/OWN-AD-02.md). Baseline là `main` tại `1d08f6acac985430747d054d41749674a0a3ac76`. Triển khai trên branch trong checkout hiện có.

1. Core định nghĩa identity/metadata workspace. LocalStorage quản lý JSON có version, kích thước giới hạn, kiểm tra danh sách tab và thay file nguyên tử. Test round-trip, file lỗi, schema lạ và giữ nguyên draft/pending.
2. Workspace quản lý các tab mẫu A/B, vòng đời ViewModel và đường đóng qua Dock. Dùng xác nhận mặc định giữ nội dung đang nhập. Test mở lại cùng tab, cách ly hai editor, hủy đóng tab/app, discard và bỏ qua completion đến muộn.
3. Giữ bố cục một nhóm tab chính và từng cửa sổ tách riêng. Test chuyển cửa sổ giữ nguyên editor, khôi phục metadata với editor rỗng, và đặt lại geometry vào work area theo scale màn hình. Kiểm tra keyboard, focus và nhãn tab theme Light.
4. Chạy các gate foundation, contract AD-00A và runtime AD-01A. Kiểm chứng tương tác native trong môi trường có sẵn, ghi SHA, lệnh, counts và giới hạn. Review diff, sửa findings và kiểm tra HEAD cuối. Mở PR về `main` với hồ sơ kiểm chứng. B ở trạng thái NOT REQUESTED.

Dùng dữ liệu mẫu cục bộ cố định cho editor; mọi luồng session, lưu nháp bền vững và ghi nghiệp vụ thuộc increment sau.
