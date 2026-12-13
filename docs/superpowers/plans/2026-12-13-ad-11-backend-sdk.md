# AD-11 — Backend baseline requalification và SDK 10.0.405

Ngày: 2026-12-13. Scope được Owner giao: xử lý issue #21 và nâng SDK. Tài liệu này là execution plan, không phải báo cáo PASS.

## 1. Identity và lý do

- Client base: `2dd1bb9b6aa41d810b9a763fa278d21a933d5194`.
- Pin đang active: `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, SDK 10.0.404.
- Candidate backend: `69a50c73468fc4536fc203503412c89548d4a14b`, tree `e6a05a33bdc29b285cc5b1e424d0655ec4cb5d7a` (main quan sát ngày 2026-12-13; không dùng mutable main để build).
- [VPS PR #79](https://github.com/chung6a8m/MyDmsVn-Vps/pull/79) đã merge tại `c14dc751a5cb7b3b79c2b1e398f29577fbb130b4`. Candidate chứa patch; SDK của Host 10.0.405, active Default lock `packages.vps06b.lock.json` resolve Microsoft.Bcl.Cryptography 10.0.16 thay vì 10.0.2 (IdentityModel.Tokens và SqlClient là các đường phụ thuộc).
- [Issue #21](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21) và [AD-10 closeout](../../evidence/ad-10/README.md): CI exception một lần, không phải waiver bảo mật. Không sửa lịch sử hoặc kế thừa exception.

## 2. Preliminary source comparison

[Backend compare](https://github.com/chung6a8m/MyDmsVn-Vps/compare/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125...69a50c73468fc4536fc203503412c89548d4a14b) báo ahead 79, behind 0, 285 file entries. So 187 đường dẫn của import receipt cũ với recursive candidate tree (không truncated): 185 Git blob IDs trùng, 2 khác, không thiếu đường dẫn cũ. Đây không phải chứng minh không có file mới thuộc allowlist hoặc semantic parity.

| Source path | Delta quan sát | Hệ quả phải kiểm |
| --- | --- | --- |
| `src/MyDmsVn.Contracts/SecurityWriteProtocol.cs` | Thêm ConflictCode, ConflictCasePrefix, IsVersionedMutation | Revision conflict, exact outcome, khả năng giữ pending và fresh intent |
| `src/MyDmsVn.Server.AspNetCoreHost/Features/Auth/AuthController.cs` | Issue session bằng verified credential từ LoginCommand thay vì UserId | Login/refresh/logout, credential change/session revocation, response fencing |
| Active Host lock và Host global.json | Crypto 10.0.16; SDK 10.0.405 | Locked restore, audit, runtime graph và actual SDK |

Route contract và registration trong corpus cũ có blob không đổi; phải chạy route inventory và OpenAPI thật. Review [PR #76](https://github.com/chung6a8m/MyDmsVn-Vps/pull/76), [PR #77](https://github.com/chung6a8m/MyDmsVn-Vps/pull/77), [PR #78](https://github.com/chung6a8m/MyDmsVn-Vps/pull/78) cùng các thay đổi backend cache/behavior liên quan. Không giả định mọi thay đổi ngoài corpus vô hại.

## 3. Execution tasks (cùng PR độc lập từ main)

1. **Baseline audit.** Đọc AGENTS, test policy, AD-00A provenance và AD-10. Kiểm HEAD, branch và clean worktree; sử dụng candidate exact SHA ở trên. Fetch Git objects trong artifacts riêng; xác nhận ancestry, tree, active Host lock, central pin và dependencies. Review đầy đủ diff contract/DTO/scalar, capability, auth/cookies, permission/cache, errors, write/recovery/retention và license. Ghi file-level delta và impact matrix. Nếu candidate khác, phải ghi lý do và re-review, không tự bump latest.
2. **SDK và harness.** Cài .NET SDK 10.0.405; xác nhận dotnet --version và --info. Đồng bộ `global.json` (rollForward disable, allowPrerelease false), `backend-contract.lock.json` toolchain và mọi executable pin/active prerequisite, gồm docs/build-and-release, codex-workflow, laptop-release, openapi-capture. Không sửa evidence lịch sử bằng search/replace. Workflow đang dùng global-json-file; giữ CI check identities, matrix và Default. Không đổi target net10.0, Avalonia/grid hoặc package khác không cần thiết. Runtime self-contained artifact phải ghi runtime thực tế; framework-dependent laptop xác nhận shared runtime servicing phù hợp 10.0.16 trở lên trong 10.0. Không thay đổi OWN-AD-03.
3. **Candidate import.** Lấy exact bytes qua git cat-file; cập nhật source pin/referenceFiles (blob ID, SHA-256, length, URL). Thực hiện import staging bằng `tools/import-backend-contract.py` với bundle đầy đủ, lock candidate ở trạng thái NOT_IMPORTED phù hợp. Không xóa corpus đang dùng trước khi staging thành công. Kiểm allowlist cả additions/deletions, upstream manifests, attributes và license. Đọc receipt mới để cập nhật corpus metadata, bundle/receipt hashes, count. Giữ blob bytes, không copy AGENTS/build scripts backend. Review diff trước khi thay corpus và snapshot; lưu lịch sử cũ qua Git và evidence links.
4. **Restore và OpenAPI.** `tools/capture-pinned-openapi.py` lấy backend từ exact pin, kiểm imported tree, dùng Default/flags Vps04Server=true và Vps06bMediator=true. Harness được copy vào archive backend; kiểm SDK thực tế tại đúng working directory (tránh backend SDK8 root chi phối). Regenerate `tools/live-openapi/packages.lock.json` bằng NuGet trong isolated candidate graph nếu cần; ghi lệnh, diff, audit trực tiếp/transitive và xác nhận locked restore lại, không hand-edit hash hoặc thay đổi backend archive. Audit Host/harness actual restored graph; dùng audit hiện hành và warnings-as-errors; NU1903 không được suppress. Kiểm SDK/provenance validation hiện có (capture_evidence.py buộc capture sdk == lock toolchain); vì vậy SDK bump, import và capture phải được hoàn tất cùng candidate, không giả mạo metadata capture cũ.
5. Capture raw Development HTTP 200, Production HTTP 404 bằng HTTPS probe, route parity 57/57, missing/extra/duplicate 0. So schema và raw bytes với historical capture; giải thích tất cả khác biệt (schema/required/nullability/type, method, path, status, security). Nếu có incompatibility, xử lý tối thiểu trong scope hoặc ghi BLOCKED và trình Owner. Chỉ thay raw/capture manifest/build provenance/inventory và các digest trong lock từ actual outputs. Replay lần nữa vào fresh directory, so exact bytes, không weaken verifier.
6. **Client regression.** Chạy tooling/unit/contract, Core/API/Platform/Headless, runtime và spike package smoke trên ba RID hiện có; applicable AD-07A package/upgrade workflow. Chạy real HTTPS/SQL synthetic probes theo impact, tối thiểu AD-02A, AD-02B, AD-08 (session, revocation, Security versioned conflict, lost ACK, exact outcome/fence, fresh intent), thêm AD-03A/B, AD-04A/B, AD-05A/B cho shared permission/cache, catalog, write/recovery và inventory theo delta; ghi từng result hoặc lý do không chạy/blocked. Thêm regression focused nếu existing probes thiếu coverage; tuyệt đối không đổi expected để che mismatch, không dùng production DB. WEB6 không tự enable. Verify no token/body/secret trong evidence. AD-06/07B native gaps không tự chuyển PASS. B NOT_REQUESTED.
7. **Review/closeout.** Verify final HEAD, raw test counts, audit/lock hashes, actual backend artifact identity và workflow jobs (không chỉ workflow success). Nếu có review fixes, rerun impacted gates và ghi exact tested SHA; no inherited CI exception. Chuẩn bị Owner review, chưa merge/close issue tự động; sau merge được duyệt, ghi main CI riêng và closeout. Roadmap NOT_STARTED khi chỉ có plan, IN_PROGRESS khi thực thi, DONE chỉ theo gate.

## 4. Gate tối thiểu và commands

Các lệnh từ client root, dùng output mới cho từng lần chạy. Thực hiện sau khi candidate metadata và SDK đồng bộ; xem workflow hiện hữu cho lệnh chi tiết. Các lệnh không phải kết quả đã chạy.

```sh
dotnet --version
dotnet --info
python tools/verify_repository.py
python -m unittest discover -s tests/tooling -v
python tools/import-backend-contract.py --verify --lock backend-contract.lock.json --output contracts/backend
python tools/verify-route-inventory.py --source contracts/backend/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs --expected-count 57 --inventory contracts/captures/routes/native-route-inventory.json --lock backend-contract.lock.json
dotnet restore tests/MyDmsVn.Client.Contracts.Tests --locked-mode --configfile NuGet.config
dotnet restore MyDmsVn.AvaloniaDesktop.slnx --locked-mode --configfile NuGet.config
python tools/capture-pinned-openapi.py --output artifacts/ad11-openapi-replay
python -c "from pathlib import Path; assert Path('contracts/captures/openapi/v1-native.json').read_bytes() == Path('artifacts/ad11-openapi-replay/v1-native.json').read_bytes()"
git diff --check
git diff --cached --check
```

Dùng [build/test commands](../../development/build-and-release.md), [test policy](../../testing/test-policy.md), các README live probes và workflow để thực thi test suites, audit, packaging. Audit backend bằng dotnet list <project> package --vulnerable --include-transitive --no-restore --format json với đúng restored graph; cũng kiểm audit output/NU190x và exit code (không chỉ exit code). Không dùng Laptop profile cho CI Kestrel. Laptop FDD chỉ khi cần local publication; giữ CI Default.

## 5. Acceptance gates

| Gate | Pass khi |
| --- | --- |
| AD11-01 Source/dependency | Exact backend commit/tree, active lock 10.0.16 hoặc reviewed fixed patch; clean audit, no suppression; diff được review |
| AD11-02 Corpus | All allowlist bytes, reference hashes, receipt, route inventory và licenses khớp |
| AD11-03 SDK/restore | Root 10.0.405 exact, harness/Host thực chạy SDK đúng; all applicable locked restores pass, chỉ lock churn có lý do |
| AD11-04 OpenAPI | HTTPS 200/404, route parity, reviewed schema diff, manifests/provenance/hash khớp; Ubuntu replay byte-equal |
| AD11-05 Client | Full applicable foundation/contracts/spike/runtime/package CI trên final HEAD; zero unexpected skip, failure, NU1903; test counts và links |
| AD11-06 Live impact | Auth/session/recovery/Security và các path ảnh hưởng có HTTPS/SQL synthetic evidence với đúng pin và oracle; nếu blocked thì chưa DONE |
| AD11-07 Closeout | Owner review, issue #21 traceability, exact SHA, merge riêng được duyệt, main CI separately recorded |

Không mở rộng phạm vi AD-11 sang refactor app, backend deployment, đổi matrix hoặc native support claim. Hồ sơ [AD-11](../../evidence/ad-11/README.md) lưu kết quả thực tế.
