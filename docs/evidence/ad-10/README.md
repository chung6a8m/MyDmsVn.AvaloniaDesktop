# AD-10 — LaptopWinX64 publication

**Phạm vi:** [OWN-AD-03](../../decisions/OWN-AD-03.md), [plan](../../superpowers/plans/2026-12-12-ad-10-laptop-winx64.md), [lệnh laptop](../../development/laptop-release.md). Trạng thái hiện hành ở [roadmap](../../roadmap/README.md).

## Baseline và thay đổi

- Observed main: `e9fa8bee2092f348cf37786774a998fc5dd941c8`; Git tree `3a35b55b390a46519382113afe2f2dfcf251d6c9`.
- Hai profile `LaptopWinX64` cho runtime và spike, Release / win-x64 / SelfContained=false, được chọn tường minh.
- Notices và runtime smoke có mode FDD tường minh; default self-contained và AD-07A candidate gate giữ nguyên.
- Đồng bộ rule Codex, build, test/evidence, encoding `.pubxml`, Owner decision và roadmap.

Các workflow, project `.csproj`, package locks, SDK/package/backend pins và nguồn nghiệp vụ không đổi. Thay profile publish không tự giảm disk của NuGet cache/restore; số tiết kiệm thực tế phải được đo.

## Trạng thái kiểm chứng

Các kết quả tooling/CI theo tested SHA sẽ được ghi trong phần execution record và PR. Trước khi có log tương ứng, không suy PASS từ bảng yêu cầu bên dưới.

| Lớp | Điều kiện | Giới hạn |
| --- | --- | --- |
| Repository | Validator, links, encoding và whitespace | Không chứng minh MSBuild import |
| Python tooling | FDD/SCD shape, notices, native receipt rules và default-path regressions | Synthetic fixture/process mock; không khởi chạy .NET |
| Corpus/route | Frozen corpus và 57 route pairs | Không phải HTTPS/SQL run mới |
| Runtime boundaries | MSBuild đánh giá graph project/runtime | BLOCKED_ENVIRONMENT khi thiếu dotnet; CI có gate riêng |
| CI Default | Các workflow hiện hữu trên remote HEAD | Không tự chứng minh profile laptop FDD |
| Laptop locked restore/publish | SDK đúng pin; package win-x64 FDD; lockfiles không đổi | NOT_RUN trong môi trường sửa PR thiếu .NET SDK |
| Laptop native | Apphost ngoài checkout, exact source/hash, mở/đóng/cancel, shared runtime thật | NOT_RUN trong môi trường Linux không có Windows desktop |
| Disk trước/sau | Cùng source/SDK/project/RID, fresh outputs, notices và metric rõ | NOT_MEASURED |

Không ghi `LOCAL VERIFIED` cho các case laptop chưa chạy. B trial `NOT_REQUESTED`; native qualification AD-01B/06/07B giữ trạng thái riêng. PR tạo reviewable, merge/closeout cần Owner acceptance sau khi xem evidence và giới hạn.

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

Commit tiếp theo chỉ ghi evidence và progress của kế hoạch; không sửa profiles, tools, tests hay cấu hình. Khi kế thừa kết quả, giữ nguyên tested source SHA trên và xác nhận delta docs/evidence. Kết quả CI trên PR HEAD được ghi riêng trong PR; không coi trạng thái runtime-boundaries local là PASS từ CI. Increment giữ `IN_PROGRESS` để hoàn tất qualification laptop FDD.
