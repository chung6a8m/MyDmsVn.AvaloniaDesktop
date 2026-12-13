# AD-11 — Hồ sơ kiểm chứng

**DONE / SOURCE_MERGED / MAIN_CI_VERIFIED — phạm vi A của AD-11.** [PR #22](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22) · [Issue #21](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21) · [Kế hoạch](../../superpowers/plans/2026-12-13-ad-11-backend-sdk.md). B NOT_REQUESTED.

## Candidate và rủi ro được đối chiếu

Client base `2dd1bb9b6aa41d810b9a763fa278d21a933d5194`, planning HEAD `ce567eff43421e3e496a2369ae5c844ab0a19464`. Backend pin cũ `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125` là tổ tiên của candidate `69a50c73468fc4536fc203503412c89548d4a14b`, tree `e6a05a33bdc29b285cc5b1e424d0655ec4cb5d7a`. Git archive riêng được tạo từ full SHA. [Backend compare](https://github.com/chung6a8m/MyDmsVn-Vps/compare/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125...69a50c73468fc4536fc203503412c89548d4a14b)

| Nguồn | Thay đổi và tác động |
| --- | --- |
| `AuthController`, `LoginCommandHandler`, `SqlIdentityStore`, `SqlWebAuthSessionStore`, `SqlSecurityAdministrationStore` | Phiên phát hành sau kiểm lại credential đã xác minh. Reset mật khẩu thu hồi session family và refresh rows trong transaction. DTO, JWT và cookie wire giữ nguyên. AD-02A kiểm login, refresh, đổi actor và logout. AD-08 giữ một phiên qua reset. [VPS #76](https://github.com/chung6a8m/MyDmsVn-Vps/pull/76) |
| `SecurityWriteProtocol`, `ResolutionController`, `SqlMasterWriteJournal`, `023_SecurityRevisionConflict.sql` | Schema23 có thể chứng nhận xung đột Security versioned sau rollback, với exact identity, `Security.RevisionConflict` và case ID theo operation UUID. Desktop đọc certificate có kiểm tra kiểu và identity, giữ fence đến khi xác nhận với fresh baseline. API regression và AD-08 `race-certified` bao phủ thay đổi. [VPS #77](https://github.com/chung6a8m/MyDmsVn-Vps/pull/77) |
| Native composition, `CachedPermissionStore`, `SqlPermissionGenerationReader`, `Catalog/Caching`, scripts 020–022 | Permission generation và Product/Warehouse/Customer empty lookup cache có phạm vi bật riêng. Bản ghi mới, rowversion, thay đổi quyền và trạng thái inactive cần kiểm qua AD-03A/B và lookup của AD-04A/05B. Search không đi qua empty-query cache. |
| Retained desktop checkpoint và write recovery | Thay đổi ở client WinForms nguồn. Avalonia vẫn dùng draft/pending cục bộ và replay read-only. Kiểm AD-02B/04A/B/05A/B cho draft, posting, valuation và tồn kho qua client này. [VPS #78](https://github.com/chung6a8m/MyDmsVn-Vps/pull/78) |
| Route registration, DTO/scalars, capability/error và recovery corpus | Route source và registration, tất cả fixture WEB2–WEB6, master recovery runbook và manifest upstream khớp bytes. Không thấy thay đổi wire shape, retention hay quyền resend trong phần so sánh này. OpenAPI raw equality kiểm schema công bố, bao gồm methods, paths, status, type, required, nullability và security. |
| `Directory.Packages.props` và active Default Host lock | `Microsoft.Bcl.Cryptography` chuyển từ transitive 10.0.2 sang central transitive 10.0.16 qua graph có IdentityModel.Tokens và SqlClient. Harness lock được NuGet tạo lại với đúng delta package này. [VPS #79](https://github.com/chung6a8m/MyDmsVn-Vps/pull/79) · [Advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg) |

## Kết quả trước merge

Mã thực thi sau review `62e0b7c3b225b5c2eaade62fe4953e94373c9d52`, tree `1582ea9c1135ec2c6ee947e1e3c6bf592b5c4961`. [Biên nhận máy đọc được](qualification.json) giữ SHA nguồn, công cụ, hashes, số lượng, các check marker và đối chiếu SQL tối thiểu. Commit ghi hồ sơ chỉ thay tài liệu/evidence. Final PR HEAD và checks của commit đó được ghi trên [PR #22](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22).

| Gate | Kết quả đã quan sát |
| --- | --- |
| AD11-01 | **PASS.** Exact backend commit/tree và active Default Host graph được xác nhận qua locked restore. Host và harness audit trực tiếp/bắc cầu trên nuget.org báo 0 gói dễ tổn thương. Microsoft.Bcl.Cryptography 10.0.16. |
| AD11-02 | **PASS.** Importer kiểm self-contained bundle và 187 blob gồm 185 trùng, 2 sửa, 0 thêm/xóa. Bốn vendor license/notice blob trùng. Route và references khớp lock. [Import receipt](../../../contracts/backend/import-manifest.json) |
| AD11-03 | **PASS.** SDK root và Host 10.0.405, runtime 10.0.16. Locked restore cho solution, standalone contract, spike, live probes, Host và harness. Chỉ đổi lockfile harness theo graph mới. |
| AD11-04 | **PASS.** Kestrel Development 200, Production 404, 57/57 route, 0 thiếu/thừa/trùng. Windows capture, Windows replay mới và Ubuntu replay đều byte-equal với response AD-00A. Digest `84598ad67a9e112258064bef34312c2f6a73e2f9762433b493dcad88b4eb4192`. [Build provenance](../../../contracts/captures/openapi/build-provenance.json) · [Ubuntu job](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49067497844/job/150933150845) |
| AD11-05 | **PASS.** 13/13 job trên commit mã sau review. Trên mỗi RID, contract 75, Python 68, spike 142, API 325, Core 99, Platform 58, Avalonia Headless 125 đều pass, 0 fail/skip. AD-07A có 5 lần native launch/RID và 0 HTTP requests, gồm cài gián đoạn, nâng cấp, gỡ và rollback. [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49067497859) · [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49067497844) · [Spike](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49067497834) · [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49067497840) · [Packages](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49067497838) |
| AD11-06 | **PASS.** Hai disposable SQL Server 2022 fixtures chạy SQL TLS đã xác minh, Host Development Kestrel với HTTPS localhost tin cậy, principal runtime hạn chế và oracle chỉ đọc. Probe receipts và giới hạn bên dưới. |
| AD11-07 | **Sẵn sàng cho Owner nghiệm thu trước merge.** Review và fixes tại PR #22, issue #21 mở. Owner approval, merge và CI main là các bước sau nghiệm thu. |

Chạy validator, `git diff --check`, `git diff --cached --check`, tooling, offline import verify, route verify, runtime boundaries, locked restores và xUnit Release tại SDK 10.0.405. Windows 11 x64 build 26300 có shared runtime 10.0.16. Artifact CI Default trên Windows Server 2025 x64 build 26100, Ubuntu 24.04 x64 và macOS 15.8.3 arm64 chạy .NET 10.0.16. Các archive SHA-256 đã được tính lại từ ba artifact. LaptopWinX64 tiếp tục framework-dependent, còn matrix CI dùng Default. Không chạy publication FDD mới trong lượt AD-11.

## HTTPS và SQL synthetic

Host build từ Git archive candidate với `Vps04Server=true` và `Vps06bMediator=true`, chạy bằng SDK 10.0.405 và runtime 10.0.16 trên Windows. SQL Server 2022 Developer Linux x64 build 16.0.4305.5 chạy trong container loopback riêng. Bootstrap gốc dùng DbUp 001–013 và grants gốc. Bản sao tạm của bootstrap chỉ đổi cặp host/port bắt buộc sang cổng loopback của từng container. Không sửa nguồn hoặc assembly Host/migrator. Fixture schema23 nâng qua 18, 19, 20, 21, 22, 23 bằng CLI candidate từ principal migration riêng, giữ 2 journal được đối chiếu và schema23 fingerprint `1e33ecf44a7c1b5709022af00b42ee9649d8c59b3ab868c87db2f192964ae03f`. SQL oracle dùng TLS có xác thực và SELECT-only. WEB6 tắt.

Lệnh cho mỗi probe là `dotnet restore tools/<id>-live --locked-mode --configfile NuGet.config`, `dotnet build tools/<id>-live -c Release --no-restore` và `dotnet run --project tools/<id>-live -c Release --no-build --no-restore -- <phase>`. Output marker, thứ tự pha và SQL checks nằm trong [qualification.json](qualification.json). Đây là số check marker của probes, tách với xUnit discovery.

| Probe | Check markers PASS | Đối chiếu |
| --- | ---: | --- |
| AD-02A | 11 | Login, permissions, HTTPS cookie refresh qua hai GET sau hết hạn, đổi actor, 403 và logout trên schema13. |
| AD-02B | 16 | WEB5 lost ACK, process exit 42, WEB4 upgrade và journal hỏng. Mỗi cặp dispatch/recover chỉ tăng 1 Sales, 2 dòng và 1 journal, stock delta 0. Exact recovery phía client, 0 resend. |
| AD-03A/B | 9 + 33 | Product, Customer, Warehouse, Employee. Mỗi fixture tăng 4 commit, 1 terminal audit và 0 stock. Quyền WRITE bị thu hồi giữa session dưới permission generation cache. Thêm 3 check empty lookup trên Product, Warehouse và Customer quan sát SQL generation đổi khi active/inactive. |
| AD-04A | 7 | Nháp, thứ tự line, Gift, rowversion, lost ACK và 409. Oracle sau recover trùng sau dispatch; winner giữ đúng record, UUID race không có terminal row. |
| AD-04B | 11 | Pool 20/50 thành 17/42.5 sau một lần post. Recovery giữ nguyên SQL. Before-wire, insufficient stock, 401 và timeout có 0 journal row theo đúng UUID. Timeout có marker GATE_WAITER từ SQL. |
| AD-05A/B | 10 + 11 | Receipt có 3 exact committed operations; stock tăng 3.0001, valuation tăng 7.5003 đúng một lần. Hai kho, paging, biên thời gian, quyền Inventory và StockCard đối chiếu SQL. |
| AD-08 | 23 | 12/12 tuple kind/UUID/result khớp oracle. Password reset từ chối cả access và refresh cũ qua HTTP 401, actor khác vẫn dùng được. Process mới exact COMMITTED, permission revocation, 409 và exact conflict certificate. SQL ghi 1 terminal và 0 committed cho UUID xung đột. |

Các lần chạy trung gian phát hiện lỗi chuẩn bị fixture, một ca rate limit khi dùng chung Host quá lâu và assertion version cũ khi thử journal v3. Đã sửa cách chuẩn bị và chạy lại các pha với Host mới giữ cấu hình limiter mặc định. Biên nhận dùng các lượt PASS. Các ca native IME, in, Wayland và B trial ngoài scope.

## Review và xử lý findings

Lượt review độc lập bằng agent tại `2531c9eef9f349cc36e77542b072b3d592583692` kiểm toàn bộ diff từ main. Core regression ở ca certificate mới tái hiện `PendingUnknown` trước sửa và qua sau sửa. Một vòng kiểm diff của các bản sửa và các gate thực thi theo exact SHA xác nhận:

- Core và API dùng cùng quy tắc kiểu certificate, điều kiện scope và case ID. Security case dành riêng bị từ chối nếu thiếu rejection code. Recovery harness độc lập đã đồng bộ hợp đồng.
- Membership giữ role ID dạng số trong reservation SQLite. Chỉ ghi cột nullable bổ sung cùng transaction khi reserve Membership thành công. Journal vẫn cho bản cũ đọc theo schema 2 và khóa tại cùng HTTPS origin. Nếu bản ghi cũ thiếu role ID khi đối soát Security conflict, confirmation giữ fence. Exact COMMITTED của record cũ vẫn theo đường đối soát hiện có.
- Probe AD-08 tách HTTP 401 access và HTTP 401 refresh. Hướng dẫn fixture ghim 10.0.405 và mô tả migration schema23.
- Lượt package trên cả ba RID đọc draft/pending trước và sau upgrade, giữ layout, giữ hash hai DB khi ca thử không thêm membership và rollback về package trước. Review bổ sung không phát hiện lỗi chặn còn lại trong các kịch bản đã chạy.

Sources trước và sau fix ở `2531c9e`, `2eead8e`, `62e0b7c`. Lượt CI của commit trung gian bị hủy khi thay HEAD, không dùng làm acceptance. Không kế thừa ngoại lệ AD-10. B NOT_REQUESTED.

## Findings trên PR #22

[Lượt review trên `dc3280f9`](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22#pullrequestreview-6317959764) ghi nhận hai khoảng trống qualification. Các probe bổ sung chạy tại `abf55d08ba6fc4c1725617d31267cc6779eef48e`, cùng backend candidate đã ghim. [Biên nhận review](review-findings.json) lưu kết quả, source và hashes cho cả hai finding.

| Finding | Kết quả |
| --- | --- |
| F22-01 | **PASS HTTPS/SQL.** Hai tiến trình trên Windows 11 x64 build 26300 mở cùng SQLite journal. Role revision tăng sau admission và reservation, tạo HTTP 409 ở Membership. Recovery đọc đúng certificate, thấy GET user 200 và GET role 403 khi quyền role bị thu hồi, đồng thời giữ pending. Khôi phục grant thì xác nhận tường minh đọc lại cả hai baseline và certificate rồi clear, với 0 mutation ở tiến trình recover. Oracle SELECT-only cho kết quả giống nhau trước và sau confirmation, gồm 0 commit, 1 exact terminal audit, 0 membership rows. 6 check markers pass, gồm 2 check seed. [Probe và cách tái lập](../../../tools/ad-08-live/README.md#xung-đột-revision-của-membership) |
| F22-02 | **PASS package offline trên ba RID.** Candidate reserve Membership với role ID 37 qua production SQLite store. Binary tiền AD-11 tại exact `2dd1bb9b6aa41d810b9a763fa278d21a933d5194` mở cùng journal, nhận diện pending và giữ fence cùng origin. Candidate mở lại và đọc đúng role ID. Fixture riêng do binary tiền AD-11 ghi Membership legacy được candidate mở với role ID rỗng và giữ fence. Có 5 lượt mở bổ sung mỗi RID, 0 HTTP request, schema 2 và hash database giữ nguyên qua từng lượt mở lại. [Package CI và artifacts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49071399420) |

Phạm vi package là offline trên Windows x64, Ubuntu x64 qua X11 và macOS arm64. Ca thiếu role ID chứng minh đọc và giữ fence. Ca này không dùng package cũ để đối soát qua HTTPS. Với legacy pending thiếu role ID và exact Security conflict, giữ journal và chuyển Owner theo [hướng dẫn nâng cấp và xử lý](../../../build/packaging/README.md#kiểm-chứng-rollback-membership-ad-11). Exact COMMITTED vẫn đi qua luồng đối soát hiện có. Các package cũ chỉ dùng làm baseline kiểm thử. B NOT_REQUESTED.

## Closeout 2026-12-13

**DONE / SOURCE_MERGED / MAIN_CI_VERIFIED** — phạm vi A của AD-11. Owner phê duyệt ngày 2026-12-13 (Asia/Bangkok) tại exact reviewed HEAD `f8d5753c85354d27fd4f750b39adda93ea0070b1`. [Owner acceptance](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22#issuecomment-7667434052) · [Review vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22#pullrequestreview-6318314651) · [PR #22](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22). F22-01 và F22-02 RESOLVED, không có finding mới trong delta review. B NOT_REQUESTED.

- Base `2dd1bb9b6aa41d810b9a763fa278d21a933d5194`; main merge `e289d75acc64ddbf469ac944f808385fd2e50986`. Merge có hai parents là base và approved HEAD. GitHub compare approved HEAD → merge không có file delta. Closeout này chỉ cập nhật tài liệu, không thay runtime/backend pin/SDK, lockfile, workflow hoặc cấu hình LaptopWinX64/Default.
- Backend `69a50c73468fc4536fc203503412c89548d4a14b`, tree `e6a05a33bdc29b285cc5b1e424d0655ec4cb5d7a`; SDK 10.0.405, runtime 10.0.16. Active Host/harness graph resolve Microsoft.Bcl.Cryptography 10.0.16; audit all và warnings-as-errors, không suppress NU1903. Import 187 blob (2 sửa, 185 trùng), 57/57 route, Kestrel Development 200 / Production 404 và replay byte-equal. [Issue #21](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21) được giải quyết trong phạm vi này; ngoại lệ AD-10 vẫn là sự kiện lịch sử, không chuyển kết quả FAIL cũ thành PASS.
- HTTPS/SQL qualification ban đầu giữ source `62e0b7c3b225b5c2eaade62fe4953e94373c9d52` ([receipt](qualification.json)); F22-01 live và F22-02 package bổ sung giữ source `abf55d08ba6fc4c1725617d31267cc6779eef48e` ([review receipts](review-findings.json)). F22-01 có 6 PASS markers, hai process và oracle 0 commit/1 exact terminal/0 membership rows, zero resend. F22-02 có 5 lượt Membership offline/RID, giữ fence/hash DB qua rollback và re-upgrade với pre-AD-11 binary, gồm legacy pending. Delta từ tested F22 source đến final PR chỉ là README và receipt. Không gán HTTPS/SQL PASS sang merge SHA.
- Final PR CI tại `f8d5753c`: 5/5 workflows, 13/13 jobs PASS; [checks](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22/checks). Raw logs đối chiếu 69 tooling + 75 contract + 142 spike + 325 API + 99 Core + 58 Platform + 125 Headless = 793 lượt test mỗi OS, 2.379 lượt trên ba OS; 0 fail/skip/not-run xUnit và tooling OK. [Final package workflow](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49071781224) 3/3 RID, 5 native launches thường + 5 Membership launches/RID. Package artifacts là unsigned Default candidates, không phải publication.

### Main CI tại merge SHA

**10/10 jobs PASS, 4/4 workflows SUCCESS**, đúng merge SHA `e289d75acc64ddbf469ac944f808385fd2e50986`. Các trạng thái được kiểm qua jobs/run API, raw contract/runtime/spike logs trên cả ba OS xác nhận số test như final PR, không có lỗi hay skip test; Ubuntu replay đã qua kiểm tra byte equality, không còn blocker NU1903. Native smoke đạt trong phạm vi đã chạy. Các bước skip có điều kiện theo OS là cấu hình dự kiến, không phải test skip.

| Workflow | Run | Kết quả |
| --- | --- | --- |
| Repository foundation | [49076694497](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49076694497) | 1/1 PASS |
| AD-00A contracts | [49076694495](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49076694495) | 3/3 PASS |
| AD-00D Nested editor | [49076694519](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49076694519) | 3/3 PASS |
| AD-01A runtime foundation | [49076694496](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49076694496) | 3/3 PASS |

[Ubuntu HTTPS replay job](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49076694495/job/150962241599). AD-07A package workflow không trigger trên push main; giữ P evidence 3/3 RID ở exact final PR HEAD, có cùng source tree với merge, không gọi là 13/13 Main CI.

| RID | Final PR package artifact | SHA-256 inner archive theo PR |
| --- | --- | --- |
| win-x64 | [16658537896](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49071781224/artifacts/16658537896) | `e906833ede2d4458355727edcd0fb3eb7a9cbe9bff809805cdd0af3870c7821f` |
| linux-x64 | [16658018988](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49071781224/artifacts/16658018988) | `bef3a416a7e591ee5a38f3fdabec9b42b2a11d74e97726043161c8d83bfbc8f3` |
| osx-arm64 | [16658770123](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49071781224/artifacts/16658770123) | `e134a31847cb12a1e2eb4c2f7f93448d847e7f781fe0891a17716ed6b5e2e54f` |

Artifact metadata được kiểm: cả ba còn hạn đến 2026-12-27 (UTC). Closeout không tải lại archive/tính lại từng hash hay chạy lại HTTPS/SQL; các hash inner archive lấy từ hồ sơ producer. Giữ raw artifacts ở nơi bền vững được phép trước khi hết hạn hoặc tái tạo đúng SHA và ghi evidence mới riêng.

### Ranh giới và handoff

AD11-01 đến AD11-06 PASS; AD11-07 hoàn tất với Owner acceptance, merge, main CI và hồ sơ closeout. Không mở rộng claim production, native IME, mixed DPI, printing, Wayland, signing hoặc deployment; không chạy B trial hay publication LaptopWinX64 mới. Legacy Membership thiếu RoleId và exact Security conflict vẫn giữ fence theo [hướng dẫn](../../../build/packaging/README.md#kiểm-chứng-rollback-membership-ad-11). Không dùng package pre-AD-11 để đối soát live. AD-01B, AD-06, AD-07B giữ nguyên phạm vi còn mở; AD-09 không được mở từ closeout này.
