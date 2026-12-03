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

## Closeout 2026-12-03

**DONE — phạm vi A, manual side-by-side unsigned package candidate.** [PR #18](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/18) đã merge. Final PR HEAD `dae042905a9dd837ff5e514c9f2d0765f2d4dd2d`; main merge `1931e220bf8c4a8ecc707df30d38d0a619d47841`. Compare hai SHA không có file thay đổi. [Review vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/18#pullrequestreview-6164662473): F18-01/F18-02 FIX VERIFIED, không finding mới, MERGE READY. Không diễn giải DONE thành production release.

### Main CI (push, exact merge SHA)

| Workflow | Kết quả |
| --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731128) | 1/1 |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731035) | 3/3 |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731024) | 3/3 |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731041) | 3/3 |

Main Full CI **10/10** jobs success. Đã đọc job logs cả ba OS tại merge SHA: mỗi OS tooling 48/48, Contracts 75/75, API 317/317, Core 95/95, Platform 57/57, Desktop Headless 125/125, Nested spike 142/142; tổng 859/859 case mỗi OS, zero xUnit errors/failed/skipped/not-run. Release build 0 warning/error; native startup/shutdown ngoài checkout PASS trên ba RID. Kestrel capture và X11 interaction có điều kiện chỉ chạy trên Ubuntu; không suy rộng sang hai OS khác.

| RID | Main runtime job | Main runtime artifact (ZIP metadata SHA256 từ GitHub) |
| --- | --- | --- |
| win-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731041/job/144058326707) | [15692443366](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731041/artifacts/15692443366) — `5a952c45be04d06a085cadc5e3532420e2a4f002722a579e422825421e6de7e1` |
| linux-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731041/job/144058327189) | [15692374380](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731041/artifacts/15692374380) — `bb187d1d80a050dc5f3355e88c2914cf69c56d2a68f8af765b2f8c24bf6a843e` |
| osx-arm64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731041/job/144058327256) | [15692580742](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47049731041/artifacts/15692580742) — `409fa3242ee903601aff9605c43330353ebe06fd43dec9a8a31bf316981d82fd` |

### Final PR package gate

[PR Full CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/18/checks) 13/13 jobs; [AD-07A Package CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47048500146) 3/3 tại `dae042905a9dd837ff5e514c9f2d0765f2d4dd2d`. Workflow AD-07A chỉ có pull_request/workflow_dispatch, không có push main. Vì vậy package upgrade trên merge SHA NOT_RUN; kết quả P gắn với artifact final PR, có cùng source tree với main merge, không chuyển thành 13/13 Main CI.

| RID | Package artifact final PR | SHA256 archive theo hồ sơ PR |
| --- | --- | --- |
| win-x64 | [15692175717](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47048500146/artifacts/15692175717) | `8acb5b2bf3db8b925411680eb59e54f741e5b85a355c7d2ccf63134ed78736aa` |
| linux-x64 | [15691676614](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47048500146/artifacts/15691676614) | `c7e1238dd42ae43d67b718b4d0fa67cf89919401e0ac400c83caaad876c4a988` |
| osx-arm64 | [15690469735](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47048500146/artifacts/15690469735) | `09b3aeb3afbcbd45780fe489cc6864d92588d9298722b6505f848a4e4d2f210e` |

Review vòng 2 kiểm code, regression, job logs và artifact metadata; producer báo đã kiểm hash cả 3 archive và 15 state receipts. Closeout không tự giải nén lại ZIP hoặc tính lại các hash archive/receipt package. Mỗi RID có 5 lần apphost smoke với raw draft, actor/profile, pending WEB5 và same-origin fence; 0 HTTP RequestStart, giữ hash SQLite qua cài dở, chuyển version, gỡ và rollback. Các artifact CI có retention 14 ngày; giữ archive/receipt được dùng làm evidence ở nơi bền vững được phép trước khi hết hạn hoặc tái tạo từ đúng SHA và ghi evidence mới riêng. Các link/hashes không thay thế raw bytes.

### HTTPS/SQL và provenance

Backend pin không đổi. Đọc lại 2 receipt, 12 PASS markers, các output oracle và tính SHA256 trên Git blob bytes: 8/8 log files, 1/1 WEB5 oracle summary, 1/1 SQL oracle query khớp (10/10). Không chạy lại LocalDB trong closeout.

| Protocol | Source thực chạy | Kết quả | Oracle before → after dispatch → after recovery |
| --- | --- | --- | --- |
| WEB4 | `d35bbdfa69ac435b895241d821abda6fe28628f1` | [6/6](runs/web4-d35bbdf/receipt.json) | (22,44,52,17) → (23,46,53,17) → (23,46,53,17) |
| WEB5 | `13dfb93b9a31f6c512b6b18d17980010ff0fdb49` → `628aaaf29a7dd7ea9f87ce0695095687d1b639f0` | [6/6](runs/web5-628aaaf/receipt.json) | (19,38,49,17) → (20,40,50,17) → (20,40,50,17); blocked không đổi |

Thứ tự: SalesReceipts, SalesReceiptLines, WebOperationJournal, StockLedger. WEB4 exact COMMITTED oracle row sau dispatch/recover giống byte-for-byte; WEB5 oracle summary ghi exact identity và kết quả không đổi. Không gán SQL PASS cho merge SHA: WEB4 fixture writer/recovery probe thực chạy ở SHA trên; thay đổi tiếp theo đến final PR là hồ sơ/SQL query, không thay runtime resolver. WEB5 source-built probes thuộc lượt trước; không claim live master-write dispatch (chỉ reservation), historical Avalonia WEB4 binary, production data hoặc native editor acceptance.

### Ranh giới và handoff

- G-AD-07A-01 PASS P/N trong phạm vi unsigned manual archive và runner thực chạy; G-AD-07A-02 PASS S/P với fixture; G-AD-07A-03 PASS C/I theo SHA thực chạy và P storage/fence; G-AD-07A-04 N/A vì không chọn updater, manual policy giữ nguyên. Signing/notarization, clean-machine qualification, installer tự động và publication NOT_RUN/không thuộc closeout.
- Không nâng support claim OS/IME/mixed DPI/printing hay thay backend, schema, protocol, package dependencies hoặc release. B NOT_REQUESTED.
- AD-06 và AD-01B vẫn IN_PROGRESS; AD-07B vẫn NOT_STARTED, phụ thuộc AD-06 qualification; AD-09 chưa mở. AD-07A hoàn tất không tự mở rộng phạm vi release/production.
