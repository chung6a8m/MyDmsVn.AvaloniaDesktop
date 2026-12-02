# Hồ sơ kiểm chứng AD-01B

Phạm vi là workspace Dock và vòng đời của hai chứng từ mẫu. Kiến trúc theo [OWN-AD-01](../../decisions/OWN-AD-01.md), [OWN-AD-02](../../decisions/OWN-AD-02.md) và [blueprint](../../roadmap/implementation-roadmap.md#ad-01b--document-workspace).

- Baseline client `1d08f6acac985430747d054d41749674a0a3ac76` từ `origin/main`. Backend corpus ghim tại `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Các kịch bản workspace dùng dữ liệu tổng hợp trong process.
- SDK `10.0.404`, xUnit v3 `3.2.2`, Avalonia `12.2.0`, Dock `12.2.0`, lockfiles của repository.
- Bản ghi SHA thử, số test phát hiện/chạy/đạt/lỗi/bỏ qua, kết quả package smoke và link CI được giữ trong PR tại [PR #7](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/7). Kết quả kiểm tra sau merge được ghi riêng.

| Scenario | Kiểm tra |
| --- | --- |
| G-AD-01B-01 | Cách ly nội dung, kích hoạt lại cùng editor, hủy và xác nhận đóng tab/app, bỏ qua completion đến muộn, dispose editor đúng tab. |
| G-AD-01B-02 | Điều hướng bằng phím, focus sau khi hủy đóng, tách/đưa về thanh tab, khôi phục thứ tự và tab được chọn. Tệp layout chỉ có metadata schema v1. Đối chiếu nhãn tab trong theme Light trên Windows. |
| G-AD-01B-03 | Fit cửa sổ theo work area và scale, trường hợp tọa độ ngoài màn hình, kích thước quá lớn, layout hỏng hoặc version lạ và draft/pending sentinel. |

## Workspace native trên Windows

Bộ gốc của lượt probe 8/8 được lưu cùng dossier, gồm report, ảnh giao diện Sáng, manifest SHA-256 và mã harness. Hướng dẫn tái lập khóa source ở commit đã chạy. [Hồ sơ Windows x64](runs/50782fbad4b9cacb1487100797cb56a87b4a7c4e/win-x64/README.md).

## Tái lập

Chạy [gate contract và runtime](../../development/build-and-release.md) và đọc [hướng dẫn workspace](../../development/build-and-release.md#ad-01b--document-workspace). `WorkspaceTests`, `WorkspaceLayoutStoreTests` và `WorkspaceGeometryTests` nằm trong runner xUnit của runtime. CI lưu XML đã loại thông tin máy và report package smoke cùng artifact của mỗi RID.

Kiểm tra native workspace và smoke startup/shutdown là hai lớp bằng chứng riêng. Mixed DPI và đổi màn hình vật lý cần phiên native có phần cứng tương ứng. AD-01B dùng ô nhập ghi chú mẫu; kịch bản lookup trong ô chứng từ có [hồ sơ AD-00D](../ad-00d/README.md). B ở trạng thái **NOT REQUESTED**.
