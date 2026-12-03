# Hồ sơ kiểm chứng AD-07A

- Baseline nâng cấp package là `13dfb93b9a31f6c512b6b18d17980010ff0fdb49`, build lại từ Git archive với SDK ghim. Candidate dùng version `1.1.0-ad07a.1`; hai bản chạy vào các thư mục cài riêng trong vùng tạm, dùng layout và đường dẫn smoke tổng hợp. [Pipeline](../../../.github/workflows/ad-07a-packaging.yml) · [Hướng dẫn cài](../../../build/packaging/README.md)
- Backend contract pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Workflow package không kết nối backend. B là NOT_REQUESTED.
- Chọn archive thủ công theo RID, giữ version cũ cạnh version mới, giữ nguyên schema và OS-owner + origin fence. Không lấy Velopack làm dependency. Candidate unsigned. Ký, notarize và phát hành chưa được yêu cầu.

| Scenario | Evidence và giới hạn |
| --- | --- |
| G-AD-07A-01 | `candidate.json` cho version/RID/OS/full SHA/SDK/runtime và hash từng file. Native apphost chạy từ archive đã giải nén ngoài checkout. Log launch chỉ xuất receipt whitelist. Signing/notarization NOT_RUN. |
| G-AD-07A-02 | Hai binary round-trip layout v1 với tab khác mặc định. Archive bị cắt ngang không hoàn tất cài. Binary cũ vẫn chạy được sau gián đoạn và sau gỡ candidate. SQLite tests mở snapshot lịch sử về draft/raw text/layout và pending, kiểm rollback transaction và source hashes. Kiểm thử SQLite FULL, schema quá mới và process kill chạy riêng trong runtime gate. |
| G-AD-07A-03 | Platform giữ exact identity WEB4 khi đọc journal v1 qua schema v2. Master Write cùng origin chịu fence cho đến exact settlement. API transport test kiểm endpoint WEB4 v1 và Core giữ readback Sales cũ. Kết quả C/I/P ghi theo từng lượt, fixture SQLite và package smoke không thay HTTPS/SQL upgrade. |
| G-AD-07A-04 | Thiết kế cài thủ công. Không có updater, activation/restart tự động hay replay. Hướng dẫn yêu cầu xử lý unresolved write trước khi đổi phiên bản. |

## Snapshot lịch sử AD-02B

Fixture SQL/JSON tổng hợp từ `741f9caf2c2531804f1316e18f992c4acc647feb` trong [test upgrade](../../../tests/MyDmsVn.Client.Platform.Tests/UpgradeSnapshotTests.cs). Draft schema 1 gồm raw UTF-8 với tiếng Việt, CRLF, tab và chuỗi số chưa hợp lệ. Layout schema 1 có thứ tự tab, tab active, floating và geometry. Pending journal schema 1 có WEB4-v1 unresolved, migration lên schema 2. Candidate test từ chối actor/protocol/fingerprint khác và giữ SHA256 của bản gốc. Lỗi CHECK giữa migration xác nhận rollback giữ SHA256 của bản nâng cấp lỗi và không cấp reservation mới.

SHA256 snapshot pristine ghi từ fixture trên Windows x64, do test tính lại mỗi lần chạy:

| File | SHA256 |
| --- | --- |
| workspace-layout.json | `33b84999baf2da6e753e81384e1c2e778a4389beb95fd13958ca75d34bf93496` |
| drafts.sqlite3 | `e8272527f20b458f3a245f95cedf2bc3bc59562d6818831277bf9afc3b939185` |
| pending-operations.sqlite3 | `8caf46a9295333e652236e13d48edf4cba441366b1307fe31970c72b05e658ff` |

## Kết quả theo HEAD

Kết quả chi tiết, lệnh và link artifact được ghi theo SHA trên [PR #18](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/18). Native candidate smoke chỉ bao gồm cài, khởi chạy/thoát, chuyển binary, lỗi gói dở, round-trip layout và gỡ thư mục chương trình. HTTPS/SQL, OS signing, clean-machine và AD-07B dùng hồ sơ riêng theo môi trường thực chạy.
