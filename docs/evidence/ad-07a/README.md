# Hồ sơ kiểm chứng AD-07A

- Baseline nâng cấp package là `13dfb93b9a31f6c512b6b18d17980010ff0fdb49`, build lại từ Git archive với SDK ghim. Candidate dùng version `1.1.0-ad07a.1`; hai bản chạy vào các thư mục cài riêng trong vùng tạm, dùng layout và đường dẫn smoke tổng hợp. [Pipeline](../../../.github/workflows/ad-07a-packaging.yml) · [Hướng dẫn cài](../../../build/packaging/README.md)
- Backend contract pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Workflow package không kết nối backend. B là NOT_REQUESTED.
- Chọn archive thủ công theo RID, giữ version cũ cạnh version mới, giữ nguyên schema và OS-owner + origin fence. Không lấy Velopack làm dependency. Candidate unsigned. Ký, notarize và phát hành chưa được yêu cầu.

| Scenario | Evidence và giới hạn |
| --- | --- |
| G-AD-07A-01 | `candidate.json` cho version/RID/OS/full SHA/SDK/runtime và hash từng file. Native apphost chạy từ archive đã giải nén ngoài checkout. Log launch chỉ xuất receipt whitelist. Signing/notarization NOT_RUN. |
| G-AD-07A-02 | Hai apphost chạy từ archive đã giải nén và dùng chung vùng smoke. Baseline ghi raw draft và pending WEB5 qua runtime composition. Candidate đọc đúng draft, scope, layout, exact pending identity và giữ fence cùng origin. Năm lượt trên mỗi RID có 0 HTTP RequestStart, với hai SHA256 SQLite giữ nguyên qua gián đoạn cài, nâng cấp, gỡ và rollback. SQLite tests mở snapshot lịch sử về draft/raw text/layout và pending, kiểm rollback transaction và source hashes. Kiểm thử SQLite FULL, schema quá mới và process kill chạy riêng trong runtime gate. |
| G-AD-07A-03 | Resolver thực mở journal WEB4 schema 1, migrate sang schema 2 rồi đối soát exact qua HTTPS v1. Sai actor và fingerprint giữ fence. Master-write cùng origin chỉ giữ chỗ được sau settlement. WEB5 từ binary probe cũ sang mới có lượt HTTPS/SQL riêng. Xem receipt và oracle bên dưới. |
| G-AD-07A-04 | Thiết kế cài thủ công. Không có updater, activation/restart tự động hay replay. Hướng dẫn yêu cầu xử lý unresolved write trước khi đổi phiên bản. |

## Snapshot lịch sử AD-02B

Fixture SQL/JSON tổng hợp từ `741f9caf2c2531804f1316e18f992c4acc647feb` trong [test upgrade](../../../tests/MyDmsVn.Client.Platform.Tests/UpgradeSnapshotTests.cs). Draft schema 1 gồm raw UTF-8 với tiếng Việt, CRLF, tab và chuỗi số chưa hợp lệ. Layout schema 1 có thứ tự tab, tab active, floating và geometry. Pending journal schema 1 có WEB4-v1 unresolved, migration lên schema 2. Candidate test từ chối actor/protocol/fingerprint khác và giữ SHA256 của bản gốc. Lỗi CHECK giữa migration xác nhận rollback giữ SHA256 của bản nâng cấp lỗi và không cấp reservation mới.

SHA256 snapshot pristine ghi từ fixture trên Windows x64, do test tính lại mỗi lần chạy:

| File | SHA256 |
| --- | --- |
| workspace-layout.json | `33b84999baf2da6e753e81384e1c2e778a4389beb95fd13958ca75d34bf93496` |
| drafts.sqlite3 | `e8272527f20b458f3a245f95cedf2bc3bc59562d6818831277bf9afc3b939185` |
| pending-operations.sqlite3 | `8caf46a9295333e652236e13d48edf4cba441366b1307fe31970c72b05e658ff` |

## HTTPS và SQL

Hai lượt trên Windows 11 x64 build 26300, SDK 10.0.404, runtime .NET/ASP.NET Core 10.0.15 và LocalDB 15.0.4382.1 schema13. Dùng Host Development từ backend pin, chứng thư HTTPS localhost được tin cậy, Desktop API và WEB5 bật, WEB6 tắt. Oracle có principal SELECT riêng. [Hướng dẫn chạy và oracle](../../../tools/ad-02b-live/README.md#web4-xuyên-nâng-cấp).

### WEB4 v1 — resolver thật qua nâng cấp journal

Lượt source `d35bbdfa69ac435b895241d821abda6fe28628f1` đạt **6/6**, 0 lỗi, 0 bỏ qua. Harness xây từ Git archive của commit đó. Writer tổng hợp dùng schema 1 từ AD-02B, lấy v1 context, lưu identity bền vững rồi gửi một Sales.Create thật. Writer nhận HTTP 200 và cố ý bỏ body trước khi xử lý kết quả để giữ journal unresolved. Phạm vi writer là fixture giao thức WEB4.

Tiến trình mới dùng `SessionClient`, `WriteRecoveryCoordinator` và SQLite của client. Actor khác nhận DifferentActor trước khi gọi endpoint recovery. Với fingerprint sai, v1 status thật giữ PendingUnknown và giữ nguyên fence. Với identity khớp, resolver xác thực v1 context, đọc v1 status và settle qua guard hiện hành. Harness chặn mọi lời gọi ghi nghiệp vụ từ tiến trình recovery. Ca master-write kiểm việc giữ chỗ trong journal của cùng origin trước và sau exact settlement. Gửi và đối soát master-write trên SQL chưa được chạy trong lượt này.

[Receipt và hash](runs/web4-d35bbdf/receipt.json) · [Dispatch](runs/web4-d35bbdf/dispatch.txt) · [Recovery](runs/web4-d35bbdf/recover.txt) · [Oracle trước](runs/web4-d35bbdf/oracle-before.txt) · [Oracle sau dispatch](runs/web4-d35bbdf/oracle-after-dispatch.txt) · [Oracle sau recovery](runs/web4-d35bbdf/oracle-after-recover.txt).

### WEB5 — probe bản trước và candidate

Lượt `13dfb93b9a31f6c512b6b18d17980010ff0fdb49` → `628aaaf29a7dd7ea9f87ce0695095687d1b639f0` đạt **6/6**, 0 lỗi, 0 bỏ qua. Probe bản trước bỏ ACK sau khi HTTPS Sales.Create thành công. Probe candidate đọc exact WEB5 COMMITTED từ cùng journal với actor gốc, giữ fence với actor khác hoặc 404 và không phát lại POST. Kho hỏng được thử riêng và chặn dispatch. Oracle ghi +1 Sales receipt, +2 dòng, +1 journal và +0 stock ledger, giữ nguyên cả sau recover lẫn blocked.

[Receipt và hash](runs/web5-628aaaf/receipt.json) · [Dispatch](runs/web5-628aaaf/dispatch.txt) · [Recovery](runs/web5-628aaaf/recover.txt) · [Blocked](runs/web5-628aaaf/blocked.txt) · [Số đếm oracle từ receipt gốc](runs/web5-628aaaf/oracle-summary.txt).

## Kết quả theo HEAD

Kết quả chi tiết, lệnh và link artifact được ghi theo SHA trên [PR #18](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/18). F18-01 đạt 3/3 RID trên source `275f548f45e5793b6df7d2151a618ea0d97b238f`. Đã tải từng artifact và đối chiếu SHA256 archive và năm raw state receipt trên mỗi RID. Trong `receipts/` có raw receipt apphost và storage cho từng lượt. [Windows Server 2025 AMD64](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47047966825/artifacts/15691807344) · [Ubuntu 24.04 x86_64, X11 qua Xvfb](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47047966825/artifacts/15690894893) · [macOS 15.8.2 arm64](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47047966825/artifacts/15690713372). Signing, notarization, clean-machine và AD-07B chưa chạy.
