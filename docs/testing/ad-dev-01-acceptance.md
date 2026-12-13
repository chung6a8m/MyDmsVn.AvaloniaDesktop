# AD-DEV-01 — Acceptance cho LaptopNative

[Quyết định](../decisions/OWN-AD-04.md) · [Spec](../development/laptop-native.md) · [Plan](../superpowers/plans/2026-12-13-ad-dev-01-laptop-native.md) · [Roadmap](../roadmap/README.md).

## Trạng thái bàn giao

Router, Client publish guard và adapter Backend nằm trong [PR #23](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23). Xem [roadmap](../roadmap/README.md) và bằng chứng theo SHA tại PR. Pin có Windows Native audit đã qua Native SQL, oracle và Stop/Resume trên fixture Integration schema13. [Parity và bằng chứng theo SHA](../evidence/ad-dev-01/pin-parity.md). B NOT_REQUESTED.

## Gate tài liệu tại mốc bàn giao ban đầu

| Gate | Cách kiểm tra |
| --- | --- |
| D-01 | Quyết định, spec, plan, acceptance, prompt, AGENTS và các entry docs không chỉ dẫn laptop sang container/Default |
| D-02 | `python tools/verify_repository.py`, `git diff --check`, `git diff --cached --check`; stage file mới trước validator để chúng nằm trong indexed-file scan |
| D-03 | Diff chỉ Markdown; không sửa source, project, profile, SDK/locks/corpus hoặc workflows; kiểm tra riêng row/blueprint/dependency AD-DEV-01 vì regex validator hiện chỉ nhận AD với hai chữ số |
| D-04 | Hai repo thống nhất source/tools identity, native fixture interface, SQL ownership và thứ tự bàn giao; không tự ghi code DONE |

## Gate triển khai

| ID | Tình huống / kết quả bắt buộc | Evidence cần có |
| --- | --- | --- |
| LN-01 | Explicit LaptopNative và task/project allowlist; thiếu mode/task sai bị từ chối trước side effect | Test qua entry/process boundary thật; arguments/actions ghi nhận |
| LN-02 | Runtime/spike publish chọn LaptopWinX64, Release, win-x64, false; omission/wrong profile/RID/FDD bị guard độc lập profile từ chối | Negative guard tests, effective MSBuild/import proof, publication hash |
| LN-03 | Client locked restore không có profile/RID; Host restore+publish dùng laptop lock đúng property set; không tái dùng assets Default | Command/cwd và lock/asset identities; focused command tests |
| LN-04 | Build/unit/contract và OpenAPI SQL-free chạy không cần SQL/provider, không bị ép publish profile | Selected-task tests; capture receipt vẫn đúng format |
| LN-05 | tools SHA khác product pin vẫn build đúng Host+migrator/scripts của pin; nguồn/receipt lệch bị chặn | Provenance tests, tree/lock/artifact hashes và provider SHA |
| LN-06 | Không Docker/Compose/WSL/Testcontainers/fallback trong runner, kể cả thiếu SQL/certificate | Negative routing tests với fake boundary; log lệnh thật của native run |
| LN-07 | Live dùng instance native đã cấu hình, TLS xác minh, đúng SQL version/schema/fixture; runtime/migration/oracle tách quyền | Backend receipt + native SQL observation + supported probe/oracle result |
| LN-08 | Integration chỉ thao tác DB synthetic được sở hữu; Dev/B hoặc receipt/identity sai bị từ chối trước mutation | Fake admission negatives và bounded owned-fixture smoke; không test phá dữ liệu thật |
| LN-09 | Stop/Resume giữ DB/epoch/origin/draft/pending; chỉ dừng Host sở hữu, không SQL service | Lifecycle assertions và native process/state evidence |
| LN-10 | Receipt riêng đầy đủ, không secrets; 0 tests/skip/missing prerequisites không được coi PASS | Schema/tamper/redaction tests, actual command/exit/count record |
| LN-11 | CI Default/required checks và runtime boundaries không thay; không cần sibling repo để build Client | Final diff + CI/check URLs theo SHA; applicable existing gates |
| LN-12 | Windows FDD/native Host+SQL và một live scenario có liên quan chạy thật; unsupported scenarios vẫn NOT_RUN | Native dossier theo source/tool/artifact SHA; B NOT_REQUESTED |

## Phạm vi kiểm chứng

Chọn smoke theo impact, không dùng AD-DEV-01 để bắt chạy lại toàn bộ AD-11. `schema13-live`, `schema18-catalog`, `schema23-security` là các contract fixture khác nhau; một kết quả schema23 không chứng minh mọi probe schema13/18. Native fault adapter chưa hỗ trợ là dependency mở, không được đổi expected hay bỏ assertion để đánh dấu PASS.

Runtime/spike FDD verifier của Client không phải Host validator. SQL Server 2022/CI không chứng minh SQL Server 2017 native. Static guard và nhãn `LaptopWinX64` không chứng minh profile đã import hoặc runtime đã chạy. Build/harness ghi publication không áp dụng; không bắt chúng có profile chỉ để hợp schema evidence.

Chỉ đóng AD-DEV-01 khi phần tooling đã triển khai, acceptance áp dụng có evidence thật và findings được xử lý. Nếu thiếu Windows/native SQL/provider thì vẫn có thể bàn giao PR code reviewable với gate cụ thể BLOCKED/NOT_RUN, nhưng roadmap không ghi DONE. Không chuyển failed gate A sang B.

## Mẫu nội dung evidence

Ghi source Client, pin/candidate Backend, tools SHA, tree state; commands/cwd/exit; profile effective/import/hash, lock và publication/migrator hashes; OS/SDK/required-actual runtime; SQL expected/actual identity/version/schema/fixture/role đã lọc; scenario counts; Start/Stop ownership và state preservation. Dùng `laptop-verification.json` sidecar mới, tham chiếu hash tới receipt/capture cũ.

Mục no-container ghi rõ phạm vi runner đã quan sát và test chống fallback. Không khẳng định mọi chương trình trên máy đều không chạy container từ một trace hẹp. Không commit config private, credentials, raw SQL connection strings hoặc certificate keys.
