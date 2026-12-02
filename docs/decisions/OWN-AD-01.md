# OWN-AD-01 — Kiến trúc và lộ trình AvaloniaDesktop

- **Trạng thái:** APPROVED.
- **Ngày:** 01/12/2026 (Asia/Bangkok).
- **Căn cứ:** Owner trả lời “Tôi đồng ý với những đề xuất trên” và yêu cầu commit tài liệu cần thiết cho Codex, bao gồm Git files, vào [repository chính](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop).
- **Phạm vi lượt việc hiện tại:** tài liệu, source pin và Git/tooling foundation; chưa triển khai ứng dụng hoặc chạy increment AD.

[OWN-AD-02](OWN-AD-02.md) cập nhật mục Grid trong quyết định ban đầu dưới đây và ghi phạm vi kiểm chứng của editor chứng từ.

## 1. Các quyết định đã chốt

| Mục | Quyết định |
| --- | --- |
| Sản phẩm | Desktop client C# đa nền tảng Windows/Linux/macOS, độc lập với backend MyDmsVn-Vps |
| Runtime | .NET 10; dùng SDK 10.0.404 đã ghim, target chung `net10.0` |
| UI | Avalonia 12.2.0, MVVM theo feature, CommunityToolkit.Mvvm 8.4.2 |
| Theme/workspace | Official Fluent Compact; Dock từ shell đầu tiên, document lifecycle và layout persistence có increment riêng |
| Grid | ProDataGrid 12.2.0 là ứng viên ưu tiên, quyết định sử dụng dài hạn sau AD-00B; TreeDataGrid thương mại là phương án thay thế có điều kiện |
| API | HTTPS typed adapter + System.Text.Json theo contract; OpenAPI/corpus được ghim. Code generation chỉ bổ sung khi chứng minh parity |
| Tái sử dụng | Contract, test vectors và port có chọn lọc logic client. Không bê nguyên net48/DPAPI/WinForms hoặc reference Server/SQL |
| Nghiệp vụ | Server quyết định phân quyền, concurrency, tồn kho, giá vốn, posting; client phụ trách phiên soạn thảo và preview |
| Offline | Tiếp tục nhập, sửa và lưu nháp cục bộ; gửi online có chủ đích sau auth/capability/recovery/concurrency. Không posting nghiệp vụ offline |
| Persistence | SQLite cho draft và metadata recovery, kho bí mật OS cho thông tin phiên cần bảo vệ, layout tách riêng |
| Recovery | Dispatch barrier bền vững, không tự phát lại write; đối soát theo WEB4/WEB5/master-write và capability hiện tại |
| Quality | xUnit v3, Avalonia Headless từ đầu; HTTPS/SQL và native package evidence riêng, theo đúng môi trường thực thi |
| Triển khai | Vertical slice: danh mục → Sales → Goods Receipt/Inventory → print/export → package/qualification; Security administration mở rộng sau |
| Phát hành | PDF chuẩn phía server là đầu việc backend mới khi cần; Velopack là ứng viên package/update; kiểm chứng nâng cấp giữ draft/pending |
| Workflow | A phát triển thường xuyên; B thử sản phẩm theo nhu cầu; C/D dùng sản phẩm/tài liệu và phản hồi qua Owner |

Đây là phê duyệt trực tiếp cho AvaloniaDesktop. Phạm vi offline/docking không còn chỉ là giả định mượn từ RustDesktop.

## 2. Những lựa chọn đã cân nhắc

**Toolkit MVVM được chọn** vì form, command và trạng thái editor phù hợp C# hiện có. ReactiveUI vẫn là lựa chọn kỹ thuật khi có nhu cầu đã chứng minh; không đưa song song hai mô hình quản lý trạng thái ngay đầu project.

**Client mới với adapter tách biệt được chọn** thay cho đưa toàn bộ assembly net48 vào ứng dụng đa nền tảng. Có thể đóng gói client SDK sau khi thực tế có phần dùng chung ổn định; không đặt việc viết SDK tổng quát làm điều kiện mở màn hình đầu tiên.

**Offline nháp được chọn** để bảo toàn công việc nhập liệu mà giữ các bất biến nghiệp vụ ở server. Offline posting hoặc đồng bộ sổ/tồn kho là thay đổi kiến trúc riêng, không nằm trong roadmap này.

**Grid được chốt bằng thử nghiệm** vì official DataGrid đã deprecated và TreeDataGrid hiện có license thương mại. AD-00B dùng cùng bộ kịch bản để đánh giá ứng viên, không lấy tên package hoặc ảnh demo thay cho chứng cứ.

## 3. Chi tiết triển khai được phép quyết định trong increment

- Tên lớp/file và tách PR nhỏ phù hợp blueprint, miễn giữ dependency boundaries và contract.
- Giá trị layout/density cụ thể dựa trên thử nghiệm; khả năng theme Light/Dark/System không làm mất trạng thái editor.
- Native API/wrapper cho keyring, clipboard và mở PDF sau khi chứng minh trên OS mục tiêu.
- Patch dependency trong dòng đã chọn được đánh giá với lockfile và kiểm chứng tương thích; đổi major, grid hoặc mô hình auth cần nêu tác động rõ.
- OS release/CPU được công bố hỗ trợ theo bằng chứng thật; build matrix ba OS không tự chứng nhận mọi phiên bản/hardware.

## 4. Ranh giới phê duyệt

Phê duyệt kiến trúc không đồng nghĩa mua license, đổi license mã nguồn project, phát hành ứng dụng, truy cập dữ liệu production, thay schema/feature flags VPS hay tự triển khai toàn bộ AD. Những hành động đó theo phạm vi yêu cầu cụ thể của Owner. Không yêu cầu lại phép cho các công việc bình thường đã nằm trong increment đang được giao.

Trạng thái B khi chưa được yêu cầu là **NOT REQUESTED**; không ghi BLOCKED hoặc PASS. CI bị fail hoặc lỗi sản phẩm đã biết phải được xử lý trong A, không đổi tên thành “hạ tầng” để bỏ qua. Review bằng agent không được mô tả là kiểm chứng của người vận hành độc lập.

## 5. Nguồn và tài liệu triển khai

- [Kiến trúc tổng thể](../architecture/overview.md).
- [Technology stack](../architecture/technology-stack.md).
- [Contract backend](../contracts/backend-integration.md), [source lock](../../backend-contract.lock.json).
- [Offline/recovery](../architecture/offline-and-recovery.md).
- [Roadmap](../roadmap/README.md), [blueprints](../roadmap/implementation-roadmap.md).
- [Test policy](../testing/test-policy.md), [acceptance matrix](../testing/acceptance-matrix.md).
