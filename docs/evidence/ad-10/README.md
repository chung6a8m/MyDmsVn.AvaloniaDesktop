# AD-10 — LaptopWinX64 publication

**Phạm vi:** [OWN-AD-03](../../decisions/OWN-AD-03.md), [plan](../../superpowers/plans/2026-12-12-ad-10-laptop-winx64.md), [lệnh laptop](../../development/laptop-release.md). Trạng thái hiện hành ở [roadmap](../../roadmap/README.md).

## Baseline và thay đổi

- Observed main: `e9fa8bee2092f348cf37786774a998fc5dd941c8`; Git tree `3a35b55b390a46519382113afe2f2dfcf251d6c9`.
- Hai profile `LaptopWinX64` cho runtime và spike, Release / win-x64 / SelfContained=false, được chọn tường minh.
- Notices và runtime smoke có mode FDD tường minh; default self-contained và AD-07A candidate gate giữ nguyên.
- Đồng bộ rule Codex, build, test/evidence, encoding `.pubxml`, Owner decision và roadmap.

Các workflow, project `.csproj`, package locks, SDK/package/backend pins và nguồn nghiệp vụ không đổi. Thay profile publish không tự giảm disk của NuGet cache/restore; số tiết kiệm thực tế phải được đo.

## Kết quả kiểm chứng

Lượt Windows trên source `d37eb83` đạt locked restore, publish và startup FDD cho cả hai project. Bảng dưới đây tóm tắt phạm vi đã kiểm. Hồ sơ từng lượt giữ SHA riêng.

| Lớp | Điều kiện | Giới hạn |
| --- | --- | --- |
| Repository | Validator, links, encoding và whitespace | Không chứng minh MSBuild import |
| Python tooling | FDD/SCD shape, notices, native receipt rules và default-path regressions | Synthetic fixture/process mock; không khởi chạy .NET |
| Corpus/route | Frozen corpus và 57 route pairs | Không phải HTTPS/SQL run mới |
| Runtime boundaries | MSBuild đánh giá graph project/runtime | PASS trên Windows, 5 project và 7 edges |
| CI Default | Các workflow hiện hữu trên [PR #20](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20/checks) | Ubuntu còn vướng restore backend pin trong bước replay OpenAPI |
| Laptop locked restore/publish | SDK đúng pin; package win-x64 FDD; lockfiles không đổi | PASS cho runtime và spike với SDK 10.0.404 |
| Laptop native | Apphost ngoài checkout và kiểm SHA/hash bằng receipt | PASS cho runtime mở/đóng/cancel và spike dựng lưới Nested Sales 100 dòng ở trạng thái idle |
| Disk trước/sau | Cùng source, SDK, project, RID và notices trong output mới | MEASURED cho tổng độ dài tệp publish |

`LOCAL VERIFIED` áp dụng cho các ca Windows trong hồ sơ này. B trial `NOT_REQUESTED`. Trạng thái thực thi hiện hành và ngoại lệ Owner xem mục [Closeout 2026-12-13](#closeout-2026-12-13); các lượt chạy phía dưới giữ tested SHA và kết quả gốc.

## Cách bổ sung kết quả laptop

Chạy [lệnh hướng dẫn](../../development/laptop-release.md) trên exact candidate SHA. Lưu record tại `runs/<tested-sha>/win-x64/` với OS/CPU, profile/mode, SDK, required và actual runtime, command/exit code, lockfile diff, file count/bytes, notice inventory, raw smoke receipt/report và hashes. Chỉ lưu log đã loại thông tin riêng tư; không commit publish output, caches hay dữ liệu người dùng.

Ghi source tested SHA và evidence commit riêng. Sau commit chỉ chứa evidence/docs, giữ source SHA gốc và đối chiếu delta trước khi kế thừa kết quả. Bộ Python tooling kiểm FDD đã có fixture; lượt Windows thực không được thay bằng fixture.

## Execution record — source e5ca8843

**Tested source commit:** `e5ca8843e094ea20ecccf13e33afb04bc41fe64d`.
**Tested Git tree:** `29f2599112f938756cce912244e992dedd52e409`.
**Môi trường:** Linux x86_64, Python 3.12.16, không có .NET SDK hoặc Windows desktop. Đây là source/tooling verification, không phải `LOCAL VERIFIED` cho laptop Windows.

| Gate | Kết quả thực tế |
| --- | --- |
| Repository validator | PASS: 933 files, 560 text files, 673 local links, 19 increments tại tested source |
| Python tooling | PASS: 65 executed, 0 failed, 0 skipped |
| Frozen corpus | VERIFIED: 187 files |
| Route inventory | PASS: 57 unique pairs, missing/extra/duplicate = 0 |
| Whitespace từ base | PASS |
| Hai profile XML | PASS cho parse và giá trị tĩnh; MSBuild evaluation NOT_RUN |
| Workflow/project/lock/pin diff | NONE |
| Runtime boundaries local | BLOCKED_ENVIRONMENT: exit 1, thiếu executable `dotnet` |
| Actual laptop FDD restore/publish/native | NOT_RUN |
| Disk comparison | NOT_MEASURED |
| Independent code review | Không có finding chặn trong scope source/tooling/docs AD-10 |

[Machine-readable record và hashes](runs/e5ca8843e094ea20ecccf13e33afb04bc41fe64d/linux-tooling/verification.json) · [65 tests raw log](runs/e5ca8843e094ea20ecccf13e33afb04bc41fe64d/linux-tooling/tooling.txt) · [Runtime boundary environment error](runs/e5ca8843e094ea20ecccf13e33afb04bc41fe64d/linux-tooling/runtime-boundaries.txt).

Commit tiếp theo chỉ ghi evidence và progress của kế hoạch; không sửa profiles, tools, tests hay cấu hình. Khi kế thừa kết quả, giữ nguyên tested source SHA trên và xác nhận delta docs/evidence. Kết quả CI trên PR HEAD được ghi riêng trong PR; không coi trạng thái runtime-boundaries local là PASS từ CI. Lượt Windows dưới đây bổ sung bằng chứng riêng cho publish và native startup FDD.

## Lượt Windows x64 ngày 2026-12-13

Source `d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5`, tree `53f3cb57c3302f44cc236185ced5abae0275b638`, backend contract `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Máy Acer Nitro AN515-58, Intel Core i7-12700H, Windows 11 Home Single Language build 26300 x64, phiên desktop tương tác. Dùng Python 3.14.1 và SDK x64 10.0.404 từ ZIP Microsoft đã kiểm SHA-512, thêm đường dẫn SDK vào `PATH` của phiên chạy. Apphost FDD dùng .NET x64 cài sẵn trên máy. [Hồ sơ máy đọc được](runs/d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5/win-x64/verification.json).

| Gate | Kết quả |
| --- | --- |
| Repository, whitespace, protected paths | PASS. Validator kiểm 940 tệp và 677 liên kết nội bộ trên source đã test |
| Frozen corpus và route inventory | 187 tệp verified, 57 route pairs, 0 thiếu/thừa/trùng |
| Tooling và contract | 65/65 Python, 75/75 xUnit contract |
| Runtime | Locked restore và Release build PASS với 0 warning/error. Boundaries 5 project, 7 edges. API 317/317, Core 95/95, Avalonia Headless 125/125 |
| Platform | Hai lần chạy có 56 PASS và 1 FAIL khi dọn `drafts.sqlite3-journal` còn bị khóa trong ca kill-process. Chạy riêng cùng source, cấu hình và bộ test đạt 57/57 |
| Review | Bổ sung kiểm tra tệp runtime còn sót như `clrjit.dll`, `clrgc.dll`, `createdump.exe`, `mscordaccore.dll`. Regression cho notices và smoke đã fail trước sửa và pass sau sửa. Label desktop trong report FDD ghi theo phạm vi verifier quan sát được |

Các suite trong lượt đạt có 0 skip. MSBuild xác nhận hai project import `LaptopWinX64` với `Release`, `win-x64` và `SelfContained=false`. Cả hai locked restore, publish và thu thập notices thành công. Bản FDD của cả hai project yêu cầu `Microsoft.NETCore.App 10.0.0` và thực chạy `.NET 10.0.16`. Runtime FDD xác nhận mở, đóng, cancellation và hash DLL. Spike FDD xác nhận dựng lưới Nested cho fixture Sales 100 dòng, `vi-VN`, ngoài checkout và tự thoát mã 0. [Runtime smoke](runs/d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5/win-x64/native-smoke.json) · [Spike receipt](runs/d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5/win-x64/native-spike.json) · [Runtime notices](runs/d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5/win-x64/runtime-notices.json) · [Spike notices](runs/d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5/win-x64/spike-notices.json).

Lệnh restore và publish theo [hướng dẫn laptop](../../development/laptop-release.md), với `--inventory --deployment-mode framework-dependent` cho notices. Runtime smoke dùng `tools/verify-runtime-smoke.py` với mode FDD tường minh. Probe spike gọi apphost đã copy vào thư mục tạm ngoài checkout với các đối số sau. Hàm `validate` của `spikes/ad-00b/native-launch.py` kiểm lưới, RID, revision và hash DLL từ receipt.

```powershell
GridLookupDock.Spike.exe --renderer nested --editor-culture vi-VN --fixture sales --rows 100 --native-probe <report.json>
```

### Kích thước publish

Cùng source, SDK 10.0.404 và `win-x64`. Hai chế độ dùng thư mục mới và cùng tùy chọn notices `--inventory`. Default truyền `--self-contained true` và bỏ tham số profile. Số byte là tổng độ dài tệp sau notices. Cache, peak disk và allocated disk size chưa đo.

| Project | Default self-contained | LaptopWinX64 FDD | Giảm |
| --- | ---: | ---: | ---: |
| Runtime | 301 tệp / 226 495 443 byte | 112 tệp / 145 997 836 byte | 80 497 607 byte (35,54%) |
| Spike | 258 tệp / 218 388 424 byte | 69 tệp / 137 890 817 byte | 80 497 607 byte (36,86%) |

Archive runtime giảm từ 82 729 111 xuống 45 421 404 byte. Smoke Default runtime trên cùng máy đạt với .NET 10.0.15 đi kèm. Hai bản sao receipt runtime trong repo được thêm LF cuối tệp theo quy ước Git. Hồ sơ ghi cả hash raw của verifier và hash bản lưu. Spike Default chỉ được publish và kiểm notices để đối chiếu kích thước tại laptop. [Default runtime receipt](runs/d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5/win-x64/runtime-default.receipt.json) · [Hash và số liệu](runs/d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5/win-x64/verification.json).

### Giới hạn CI

CI trên source trước bản sửa tệp sót đạt 12/13 jobs. Check Contracts Ubuntu dừng tại locked restore cho replay OpenAPI của backend đã pin vì `NU1903` trên `Microsoft.Bcl.Cryptography 10.0.2`. Kết quả CI của HEAD PR được theo dõi trong tab Checks. Bản laptop này kiểm startup runtime và layout ban đầu của spike. Đăng nhập, luồng nghiệp vụ, IME, nâng cấp và HTTPS/SQL live nằm ngoài lượt smoke. [Check Ubuntu](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49002529869/job/150722403957) · [Advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg) · [PR #20 Checks](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20/checks).

## Kiểm chứng bản sửa F20-04

Source `ead766c7361058d624883bac1cd4eac20a23f96e` dùng chung một bộ kiểm tra FDD cho notices và smoke. Bộ kiểm tra so đường dẫn DLL với asset runtime, native và resource của target `win-x64` trong `.deps.json`. DLL `System.*` từ package hợp lệ và satellite assembly đúng thư mục vẫn được chấp nhận. [Finding F20-04](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20#discussion_r4901661205).

Trên Windows 11 x64 build 26300 với SDK 10.0.404, locked restore, publish mới và notices đạt cho cả runtime lẫn spike ở hai mode. Smoke runtime FDD và probe Nested Sales 100 dòng của spike FDD đạt trên .NET 10.0.16. Smoke Default runtime đạt trên .NET 10.0.15 đi kèm.

Chép `System.Private.Xml.dll` thật từ gói Default vào `stale/` trong bản sao FDD sạch, giữ nguyên hai manifest. Notices thoát mã 1 và smoke thoát mã 2, cùng báo DLL ngoài khai báo. Smoke dừng trước khi tạo archive hoặc report. Kiểm chứng regression đạt 68/68 tooling và 75/75 contract, 0 lỗi, 0 skip. Corpus 187 tệp, inventory 57 cặp route và runtime boundaries 5 project, 7 edges đều đạt. [Kết quả, mã thoát và hashes](runs/ead766c7361058d624883bac1cd4eac20a23f96e/win-x64/f20-04-verification.json).

## Closeout 2026-12-13

**DONE / SOURCE_MERGED / OWNER_ACCEPTED_CI_EXCEPTION** — chỉ phạm vi A của AD-10 (tooling publication LaptopWinX64, Default CI giữ nguyên). Không phải FULL_CI_PASS, MAIN_CI_VERIFIED toàn bộ, production hoặc security acceptance. B trial `NOT_REQUESTED`.

Owner ngày 2026-12-13 (Asia/Bangkok) thay lựa chọn Strict gate bằng ngoại lệ B, phê duyệt merge/closeout trên reviewed HEAD `a505c8884f50bc341a9ff3f4f1e114fb157ab93c`. Ngoại lệ giới hạn đúng lỗi CI do dependency backend pin ngoài phạm vi thay đổi AD-10; không phải xác nhận advisory vô hại. [Owner acceptance](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20#issuecomment-7664190348) · [Review vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20#pullrequestreview-6316828234) · [PR #20](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20). F20-04 đã FIXED/RESOLVED; không còn finding mới của AD-10.

- Base `e9fa8bee2092f348cf37786774a998fc5dd941c8`; PR reviewed HEAD `a505c8884f50bc341a9ff3f4f1e114fb157ab93c`; main merge `bc780646171609546577e420be35df30bcc1cee2`. GitHub compare reviewed HEAD → merge không có file delta. Không thay đổi workflow, package/SDK/backend pin, lockfile, NuGet audit hay branch protection.
- Lượt Windows ban đầu giữ tested SHA `d37eb83b106a0b5b88f009bc7a29ea21ed9a8bc5` (65 tooling, 75 contract, API 317, Core 95, Headless 125, Platform 57 khi chạy riêng sau hai lần lỗi cleanup). Lượt kiểm lại F20-04 giữ tested SHA `ead766c7361058d624883bac1cd4eac20a23f96e`: 68 tooling, 75 contract, cả hai FDD publications/notices/native startup và Default runtime smoke PASS theo hồ sơ. Negative control bằng DLL thật được từ chối. Delta `ead766c7..a505c888` chỉ bổ sung hai file evidence. Không gán các test lịch sử sang SHA mới.
- Tiết kiệm 80.497.607 byte mỗi publication (khoảng 161 MB cho hai project), tổng độ dài file, không phải peak disk/cache/allocated size. Native chỉ startup/shutdown/cancel và layout spike Nested Sales 100 dòng, không bao hàm nghiệp vụ, IME, mixed DPI hay OS khác.
- PR CI tại exact HEAD: 12/13 jobs PASS, 1 FAIL. [Checks](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20/checks) · [Ubuntu replay](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49051910367/job/150882722771). Raw CI xác nhận 68 tooling và 75 contract PASS trên cả ba OS; Ubuntu FAIL tại replay Kestrel HTTPS locked restore do NU1903, `Microsoft.Bcl.Cryptography 10.0.2`, pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125` ([High advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)).

### Main CI trên merge SHA

Snapshot tại lúc ghi closeout: **9/10 jobs PASS, 1 FAIL; 10/10 jobs đã kết thúc**. Ubuntu đã tái hiện cùng lỗi NU1903 tại [job main](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49055086652/job/150893070094); ngoại lệ không biến job thành PASS. Các run dưới đây giữ kết quả thật, không phải CI của commit tài liệu closeout. AD-07A candidate workflow không trigger trên push main; kết quả PR 3/3 RID giữ ở PR HEAD.

| Workflow | Run | Trạng thái quan sát |
| --- | --- | --- |
| Repository foundation | [49055086762](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49055086762) | SUCCESS |
| AD-01A runtime foundation | [49055086747](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49055086747) | SUCCESS |
| AD-00D Nested editor | [49055086713](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49055086713) | SUCCESS |
| AD-00A contracts | [49055086652](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49055086652) | FAILURE |

### Technical debt còn mở

[Issue #21 — backend dependency/baseline remediation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21) theo dõi audit graph, remediation tối thiểu ở MyDmsVn-Vps nếu cần, qualification commit mới, cập nhật provenance/contract với review và tái lập HTTPS replay cùng các gate CI. Không suppress NU1903, không đổi pin mù, không tự mở rộng ngoại lệ cho increment khác. Không có thay đổi backend hoặc triển khai production trong closeout này.

### Cập nhật follow-up 2026-12-13 — AD-11

[PR #22](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22) đã merge với backend pin `69a50c73468fc4536fc203503412c89548d4a14b`, SDK 10.0.405 và Microsoft.Bcl.Cryptography 10.0.16 trong Host/harness. Main merge `e289d75acc64ddbf469ac944f808385fd2e50986`: 10/10 jobs PASS, [Ubuntu HTTPS replay](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49076694495/job/150962241599) PASS; [closeout AD-11](../ad-11/README.md#closeout-2026-12-13) giải quyết [issue #21](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21). Giữ nguyên snapshot 9/10 Main CI và ngoại lệ AD-10 lịch sử; không kế thừa ngoại lệ.
