# AD-DEV-01 — Kiểm chứng LaptopNative

Windows 11 x64 build 26300, PowerShell 7.7.0, Python 3.14.1 và SDK .NET 10.0.405. Chạy trong checkout hiện tại, với Backend product và tools ở hai checkout Git riêng. Đây là lượt kiểm chứng pin cũ khi increment ở IN_PROGRESS. [Bàn giao pin Native audit và live](pin-parity.md). [PR #23](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23) · [Checks](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23/checks)

- Client code `87bb3e9e156134edb32fc3fbe063feb9ec88b696`, tree `7ae9567ab344fa9c675a92f29e4b794f6a4e18b9`.
- Backend product `69a50c73468fc4536fc203503412c89548d4a14b`, tree `e6a05a33bdc29b285cc5b1e424d0655ec4cb5d7a`.
- VPS-DEV-01 tools `2f7dcb5519c3eea231dc6d703a6630a061e51b96`, tree `f4e22c9a659afacd56a8368bde79c013cc67f60f`. [Backend PR #80](https://github.com/chung6a8m/MyDmsVn-Vps/pull/80)

## Kết quả trên laptop

| Lệnh qua wrapper, với `-ExecutionMode LaptopNative` | Kết quả |
| --- | --- |
| `Invoke-LaptopVerification.ps1 -Task Build` | PASS, locked restore và Release solution build, 0 warning, 0 lỗi. |
| `Publish-LaptopClient.ps1 -Project Runtime -NativeSmoke` | PASS, FDD và Windows startup/shutdown 1/1. Shared runtime yêu cầu Microsoft.NETCore.App 10.0.0, thực chạy .NET 10.0.16. |
| `Publish-LaptopClient.ps1 -Project Spike` | PASS, FDD publication. Native spike NOT_RUN. |
| `Invoke-LaptopVerification.ps1 -Task OpenApi -BackendSourcePath <git-store>` | PASS, HTTPS Development 200 và Production 404, đối chiếu 57/57 method/path. SQL-free composition harness. |
| `Invoke-LaptopVerification.ps1 -Task Publish -Project Host` | PASS, Backend Build preflight và Host FDD. Hai shared frameworks Microsoft.NETCore.App và Microsoft.AspNetCore.App yêu cầu 10.0.0. Host actual runtime NOT_RUN. |
| `Invoke-LaptopVerification.ps1 -Task Live -Scenario SalesDraft -PrepareFixture` | BLOCKED, exit 2. Source pin thiếu Windows Native audit capability. Router dừng ở bước kiểm source, trước khi gọi native provider để tạo fixture. |

Mỗi lượt trên dùng output mới và lệnh Host/Live truyền rõ `-BackendSourcePath -BackendToolsPath -BackendToolsSha`. Client restore dùng locked graph không profile/RID. MSBuild đánh giá profile đã import và Release/win-x64/FDD với cùng flags dùng để publish. Host restore/publish dùng profile laptop và laptop lock ở SDK thư mục Host, với guard của provider cho pin cũ. Kiểm graph Host từ manifest bằng hash file assets thực, RID target và đường dẫn project exact pin. Build và OpenApi ghi publication không áp dụng.

| Publication | Tệp | Profile SHA-256 | Lock SHA-256 | Restore assets SHA-256 | DLL chính SHA-256 |
| --- | ---: | --- | --- | --- | --- |
| runtime | 112 | `4bf9d075f54ba5c67c79e931d6fc9d4c49a625d9728b5b6d598cf3ff3cfb595b` | `bf022ab04eb891c13e200358f1bf385c25bbfe22cc59171c015e6562909bb82b` | `4be153ff021ee27776b51296e45666b2cc8aed155e247f41fa4e6617f5421ab7` | `dbc9f5b310b80c00226f149142e2d659b401af0cf0681636b54e9bf8596cb0fd` |
| spike | 69 | `4bf9d075f54ba5c67c79e931d6fc9d4c49a625d9728b5b6d598cf3ff3cfb595b` | `89656793213d5376d91737c7c5776550fb231fb732b3af70caaa80f079fb40fa` | `c3c63091b1b8ef3b0f86da910e1d0eb927892f2546eae9b56f247cfd50a6e4f6` | `73ce63907a026f464eaf0238aa599ee80fcefe9301045323cbf216cbf58ca986` |
| host | 58 | `f1ce1722ee6936ba3383b91165eca389d3aad281a05949b5f42579db3ebb67b5` | `c991e6818a26afc1eef22530b15b5493060fd222360fe81a6d6554115a5fede4` | `d822bc76d3819e223e0bda6974df3f874fd33a2938f661a78e02c8f58daad372` | `93919d43dfaaec2eee98d88a1aa8ccf4d0ff94ea07f80b78547e9620913fc362` |

- Runtime archive SHA-256 `a59e80a4a928e518fcbfa0601dcadf3113c16344ce1daa4c1d259c21c802ac34`. Native smoke receipt SHA-256 `231c640ba3a050b55c83ee8c3f9b7333fd59eb9464d19ca36524fad3d62bda0e`. Apphost exit 0.
- Host Build preflight receipt SHA-256 `a500065a7b6fe08bb20210600f50aa72d7041765a60481f4c26cd29ee9ec50a8`. Publication manifest SHA-256 `680b2cb363e9f04cc13bac2b5f2f65a8fb6231fd1061a789fa5083fc5d55b991`.
- OpenAPI response SHA-256 `84598ad67a9e112258064bef34312c2f6a73e2f9762433b493dcad88b4eb4192`. Build provenance SHA-256 `58e8a7a66b82fe8ea31c370a47702c47f1b886701e0df6449fdf0a6ddf14a40d`.

## Gates và các phần còn mở

- `python -m unittest discover -s tests/tooling` 82/82, 0 skip, gồm 13 ca tooling LaptopNative. `pwsh -NoProfile -File tests/tooling/laptop_workflow_contract.ps1` 12/12. Fake boundary xác nhận fixture/DB/TLS và pin sai không spawn provider. Ca âm publish kiểm lỗi profile/RID/FDD và không tạo output.
- AD-00A corpus 187 file và route inventory 57 cặp PASS. xUnit Contract 75/75, Platform 58/58, Desktop Headless 125/125, mỗi suite 0 fail và 0 skip. Runtime boundaries 5 project net10.0 / 7 cạnh PASS.
- Review độc lập đã xử lý config có thể bị thay giữa lượt chạy, profile Host override, provenance restore Host và trạng thái thiếu prerequisite. Kiểm lại các gate trên code SHA đã ghi. CI macOS sau đó phát hiện đường dẫn tạm trong test đi qua symlink. Chuẩn hóa đường dẫn fixture trong test và tái hiện bằng Windows junction. Thay đổi này chỉ tác động test.
- Integration preflight SQL, Host Start, SQL engine/schema/roles, live HTTPS/oracle và Stop/Resume với Client draft/pending đều NOT_RUN. Không chạy mutation để thử một DB khác. Không có bằng chứng cho native spike hoặc riêng Linux/macOS FDD. B NOT_REQUESTED.

## Sidecar cục bộ

Hash của `artifacts/ad-dev01-final-<task>/laptop-verification.json`. Sidecar ghi argv/cwd/exit của tiến trình trực tiếp. Host provider và OpenAPI harness có receipt riêng. Phạm vi không gọi container/WSL là các đường thực thi và ca âm đã quan sát.

| Task | SHA-256 |
| --- | --- |
| build | `9bb009d2054c63f22ba35ee96e22281271f6695adaf1202f963ba2caa177724b` |
| runtime | `29b41152ed4a0f4787d4181acd97cb6132b671a68ae06496e94e656511f77eda` |
| spike | `ece72846b33cd391184ff07bc7a7acf60eb2ea445524ab658c1cf315c22bfc83` |
| host | `79bcbe7d3f98b727fe800e9bd3930b478cf2a529051c5ad0f12e5511f6b01c29` |
| openapi | `7ae38c7cebd4b2c0a7e3979b2d1b4e939abc28ed6072c18215645c33ed514b68` |
| live | `6aee8c4fa6fa80ca1a93b9fa9700074c4c337cce79c795d1d2257f2f06f41315` |

## Closeout 2026-12-13

**DONE / OWNER_ACCEPTED / SOURCE_MERGED / MAIN_CI_PENDING** — phạm vi A đã triển khai của AD-DEV-01. Owner phê duyệt ngày 2026-12-13 (Asia/Bangkok) tại exact reviewed HEAD `bb54291908773798759f54cb75ad641b56ec2cdb`. [Owner acceptance](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23#pullrequestreview-6320368109) · [Review vòng 3](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23#pullrequestreview-6320364133) · [PR #23 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23). F23-01, F23-02 và F23-01a RESOLVED; không có finding mới. B NOT_REQUESTED.

- Merge commit trên main: [`71de208dc247e3a463de17afdfc7b5a37fa5db12`](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/commit/71de208dc247e3a463de17afdfc7b5a37fa5db12); GitHub compare approved HEAD → merge không có file delta. Final PR CI 5/5 workflows, 13/13 jobs PASS. [PR checks](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23/checks) · [AD-07A package candidates 3/3 RID](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49120855715). CI Default không đổi; package candidate workflow không trigger trên push main.
- Native qualification giữ Client tested SHA `33f17261be42dcd067302658034fe65b00f5ff08`; Backend product/tools `2f7dcb5519c3eea231dc6d703a6630a061e51b96`, tree `f4e22c9a659afacd56a8368bde79c013cc67f60f`. [Parity và native qualification](pin-parity.md) · [Receipt](native-audit-verification.json). Runtime/Host LaptopWinX64 Release win-x64 FDD; Windows .NET 10.0.16; SQL Server 2017 Developer 14.0.2160.6 Integration 12/12, SELECT-only oracle và Stop/Resume PASS. Lượt pin cũ ở trên vẫn giữ BLOCKED/NOT_RUN đúng thời điểm. Không gán native run cho merge SHA hoặc HEAD sau review.
- F23-02: router tách BLOCKED khỏi FAIL và giữ partial provider progress; Windows contract CI của vòng 2 xác nhận 84 tooling tests gồm regression mới. [Vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23#pullrequestreview-6320323090).
- F23-01/F23-01a: [review bundle](review-bundle/README.md), manifest SHA-256 `f1159d10af39b95f0768272787b516c370e7b20eda3efe7fea78f5c29c64c3c2`. Review vòng 3 xác nhận độc lập 8/8 export hashes và 3/3 reconstructed original helper hashes, nguyên inventory gốc; mapping/content sai không khớp original hash. Lượt Oracle bổ sung chỉ đọc fixture retained. Delta vòng 3 chỉ README, manifest và verifier; không replay native SQL/Stop/Resume.
- Owner exception EncryptedLoopback chỉ cho fixture Integration mới đã duyệt theo [OWN-AD-04](../../decisions/OWN-AD-04.md); Verified là mặc định, HTTPS xác thực chứng chỉ. Không mở rộng sang Dev/B/CI/production. Native spike, các scenario chưa chạy, Linux/macOS FDD và các qualification còn mở không chuyển thành PASS. Không phát hành/deploy hoặc mở increment khác.

### Main CI tại merge SHA

Tại thời điểm ghi closeout, Main CI đã khởi chạy đủ bốn workflow tại merge SHA; chưa hoàn tất. Không ghi MAIN_CI_VERIFIED hoặc Main Full CI PASS khi còn pending. Cần đối chiếu kết quả cuối theo các run dưới đây. Package evidence 3/3 RID giữ ở final PR HEAD, không tính vào Main CI.

| Workflow | Run | Số jobs dự kiến | Trạng thái quan sát |
| --- | --- | ---: | --- |
| Repository foundation | [49121663174](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49121663174) | 1 | PASS |
| AD-00A contracts | [49121663239](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49121663239) | 3 | PASS |
| AD-00D Nested editor | [49121663184](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49121663184) | 3 | PENDING (in_progress) |
| AD-01A runtime foundation | [49121663186](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/49121663186) | 3 | PENDING (in_progress) |

Closeout này chỉ cập nhật tài liệu, giữ nguyên runtime, Backend pin, SDK/lockfiles, workflow và native evidence.
