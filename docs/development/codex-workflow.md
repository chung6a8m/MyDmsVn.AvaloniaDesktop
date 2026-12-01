# Hướng dẫn Codex triển khai

## 1. Điểm vào và quyền thực hiện

Đọc theo thứ tự: [AGENTS.md](../../AGENTS.md) → [OWN-AD-01](../decisions/OWN-AD-01.md) → [roadmap](../roadmap/README.md) → [architecture](../architecture/overview.md) → [backend contract](../contracts/backend-integration.md) → [test policy](../testing/test-policy.md) → kế hoạch increment.

Kiến trúc và roadmap đã được Owner duyệt. Không hỏi lại các quyết định đã ghi. Lượt việc tạo baseline hiện tại chỉ commit tài liệu/Git foundation. Khi được giao một increment, thực hiện hết code, docs, tests, review và branch/PR thuộc scope đó; không tự triển khai mọi increment, mua license, merge/publish/deploy hoặc sửa backend ngoài yêu cầu. Một yêu cầu commit trực tiếp vào main vẫn là authorization cho chính thao tác đó.

Các skill như `writing-plans`, `executing-plans`, `test-driven-development` hoặc `requesting-code-review` là hỗ trợ tùy môi trường. Nếu không có chúng, đọc kế hoạch và thực hiện bằng Git/.NET/Python cùng review phù hợp. Không dừng chỉ vì thiếu plugin hoặc bắt Owner cài công cụ không cần thiết.

## 2. Mở một increment

1. Quan sát HEAD/branch/status/remotes hiện tại; không đụng phần việc của người khác. Dùng branch hoặc checkout/worktree riêng khi có code đồng thời. Không force-push để vượt thay đổi mới trên remote.
2. Tra dependency và trạng thái thật tại roadmap. Đọc blueprint; với AD-00A/00B dùng [kế hoạch chi tiết](../superpowers/plans/2026-12-01-ad-00-foundation.md).
3. Xác định đường dẫn sẽ thay đổi, API có sẵn, acceptance scenarios và môi trường cần thiết. Ghi rõ backend/source pin, fixtures nhập hay chưa, và integration/native sẽ chạy ở đâu.
4. Với các increment sau AD-00B, tạo execution plan nhỏ trước khi sửa code: mục tiêu, ranh giới, task/file/test, thứ tự và tiêu chí hoàn tất. Việc này diễn giải blueprint đã duyệt; chỉ hỏi Owner khi có lựa chọn thực sự chưa được quyết định và ảnh hưởng scope/chi phí/quyền.
5. Chuyển trạng thái sang IN_PROGRESS với link công việc khi bắt đầu thực thi; đừng làm mất các ghi chú chưa hoàn tất từ lượt trước.

## 3. Vòng thực thi và review

- Với thay đổi hành vi, chọn tests có khả năng phát hiện lỗi contract, state transition hoặc business interaction thực tế. Khi phù hợp, quan sát test fail đúng lý do rồi implement tối thiểu để pass.
- Dùng fixture backend giữ nguyên byte; không đổi expected chỉ để hợp code. Tránh tests chỉ lặp lại implementation hoặc đánh dấu PASS khi test filter chọn 0 case.
- Giữ commit nhỏ theo feature/risk; mỗi bước có cancellation, error handling và lifecycle rõ. UI không trực tiếp gọi HTTP/SQL/file system.
- Review độc lập theo diff và yêu cầu, xử lý lỗi quan trọng, chạy lại gate bị ảnh hưởng trên HEAD cuối. Agent review là code review; native GUI/operational trial phải có evidence riêng.
- Kết quả phải ghi command, môi trường, counts và links thật. Không điền số PASS ước tính, không kế thừa counts của VPS và không gọi skip là thành công.

Nếu một phụ thuộc thật chưa có, hoàn thành phần có thể review, ghi BLOCKED cụ thể cho phần còn lại và nêu đường giải quyết. Ví dụ thiếu backend Development ngăn live capture nhưng không ngăn đọc source và kiểm tra corpus offline; thiếu máy macOS ngăn claim native macOS nhưng không ngăn sửa lỗi đã tái hiện trên Windows.

## 4. Kiểm tra ở baseline hiện tại

Chạy từ repository root với Python 3.11+ và Git:

```sh
python tools/verify_repository.py
git diff --check
git diff --cached --check
```

Validator kiểm tra cấu trúc/link tài liệu, source-lock metadata, roadmap dependencies và Git/encoding policy. Không fetch mạng, không chứng minh SHA-256 upstream còn đúng nếu chưa có bytes nguồn cục bộ, không thay thế security scan hoặc build/test .NET. Source reference hashes ban đầu được tính từ blobs đã đọc và đối chiếu Git blob SHA.

Workflow `Repository foundation` chỉ chạy các kiểm tra này. Baseline chưa có app `.csproj`/`.slnx`; **không chạy rồi coi lỗi “không có project” là runtime test đã thực hiện**. AD-00A thêm contract build/test gates; AD-01A thêm runtime build/headless/artifact gates. Chỉ dùng lệnh trong execution plan sau khi các file tương ứng tồn tại.

## 5. Pin toolchain và package

`global.json` ghim SDK 10.0.404 với roll-forward tắt; cài đúng SDK khi bắt đầu .NET work. `NuGet.config` hiện chỉ có feed công khai nuget.org. Khi thêm project, khai báo version tập trung, commit `packages.lock.json` và chạy restore locked mode trong CI. Không phụ thuộc feed local, ổ đĩa cá nhân hoặc binary trong sibling repo.

Khi cập nhật version, ghi lý do/compatibility/license và kiểm tra các gates liên quan. Giữ Avalonia, themes, Headless và các control đúng dòng tương thích. ProDataGrid chưa là quyết định adoption cuối trước AD-00B. Không thêm `LICENSE` cho mã nguồn project nếu Owner chưa chọn quyền cấp phép.

## 6. Cập nhật backend baseline

1. Đọc [backend-contract.lock.json](../../backend-contract.lock.json), xác định full commit SHA hiện tại và lý do cần đổi. Không lấy mutable `main` làm hợp đồng build.
2. Compare pinned commit với candidate: routes, DTO/scalars, auth/cookies, capabilities, errors, operation identity/outcome/retention và license. Thay đổi permission cache nội bộ không tự thay đổi wire contract.
3. Chạy importer AD-00A với nguồn Git được kiểm tra, chỉ allowlist paths. Import bytes/manifests/provenance vào `contracts/backend/`; không copy upstream agent instructions/build workflow hoặc secrets.
4. Kiểm tra hash và semantic parity; cập nhật source lock/import receipt/test expectations chỉ khi có lý do hợp lệ. WEB6 tiếp tục default-off nếu không có authorization và design tương ứng.
5. Nếu capture OpenAPI, dùng backend Development được phép truy cập. Ghi backend commit/artifact, environment, timestamp, document SHA-256 và phạm vi route. Redact secrets; không gọi source-only snapshot là capture.
6. Commit baseline change cùng evidence và review; build client về sau dùng corpus trong repo và package feeds đã khai báo. Không đọc mutable upstream hoặc sibling checkout trong CI thông thường.

## 7. Encoding và dữ liệu cục bộ

Giữ quy ước tại [.gitattributes](../../.gitattributes)/[.editorconfig](../../.editorconfig). Markdown ngoài `.github` và nguồn .NET/PowerShell dùng UTF-8 BOM + CRLF trong working tree. Python/YAML/JSON/shell/dotfiles dùng UTF-8 không BOM + LF. Git blob text thông thường là LF; BOM vẫn được giữ. Khi tạo file qua script hãy đặt encoding/newline rõ, không chỉ trông chờ editor.

`contracts/backend/**` giữ nguyên byte và có quy tắc `-text`; importer phải loại bỏ nested `.gitattributes`/instructions không thuộc allowlist để tránh thay đổi policy. Không chạy formatter hay normalize toàn bộ tree qua corpus đóng băng. Draft DB, pending DB, log, tokens và signing keys không được commit.

## 8. Kết thúc và bàn giao

PR/commit description nêu vấn đề, phạm vi thay đổi, behavior mới, evidence và phần chưa chạy. Dùng [PR template](../../.github/pull_request_template.md). Trạng thái DONE chỉ đi cùng điều kiện thực tế của increment; README/AGENTS cần được cập nhật nếu stage đã chuyển sang có code.

Phân biệt **A** (phát triển, review, CI và artifacts thuộc scope), **B** (Owner yêu cầu thử sản phẩm), **C/D** (dùng binary/tài liệu). B mặc định NOT REQUESTED. Không đưa trial laptop hoặc người xác nhận thứ hai vào required gate mặc định. Không bỏ qua CI fail bằng cách gọi đó là hoạt động B.

Sau push/merge đã được phép, kiểm tra remote HEAD và CI thật; báo đúng commit/checks. Các hướng dẫn dùng sản phẩm phải nằm trong repo để lần làm việc sau không cần đọc lại chat. Hành động kế tiếp mặc định của baseline này là chờ yêu cầu thực thi AD-00A, không tự chạy roadmap trong lượt commit tài liệu.

## 9. Mẫu giao việc tiếp theo

Owner có thể dùng nguyên văn:

> Triển khai AD-00A trong MyDmsVn.AvaloniaDesktop theo AGENTS.md và docs/superpowers/plans/2026-12-01-ad-00-foundation.md. Hoàn tất corpus/toolchain/contract tests, kiểm tra độc lập và tạo PR reviewable. Giữ backend pin nếu chưa có lý do đổi; không triển khai AD-00B hoặc runtime sản phẩm trong PR này. Báo rõ checks đã chạy, live OpenAPI chưa capture nếu thiếu backend Development, và các phụ thuộc còn lại.

Mẫu này là nội dung giao việc tương lai, không tự phát sinh authorization thực thi trong commit tài liệu.
