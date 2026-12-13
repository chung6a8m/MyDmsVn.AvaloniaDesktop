# Hướng dẫn Codex triển khai

## 1. Điểm vào và quyền thực hiện

Đọc theo thứ tự: [AGENTS.md](../../AGENTS.md) → [quyết định Owner](../decisions/README.md) → [roadmap](../roadmap/README.md) → [architecture](../architecture/overview.md) → [backend contract](../contracts/backend-integration.md) → [test policy](../testing/test-policy.md) → kế hoạch increment.

Kiến trúc và roadmap đã được Owner duyệt. Khi được giao một increment, thực hiện code, docs, tests, review và branch/PR thuộc scope đó. Việc mua license, merge, publish, deploy hay sửa backend cần quyền tương ứng.

Các skill như `writing-plans`, `executing-plans`, `test-driven-development` hoặc `requesting-code-review` là hỗ trợ tùy môi trường. Nếu không có chúng, đọc kế hoạch và thực hiện bằng Git/.NET/Python cùng review phù hợp. Không dừng chỉ vì thiếu plugin hoặc bắt Owner cài công cụ không cần thiết.

## 2. Mở một increment

1. Quan sát HEAD/branch/status/remotes hiện tại; không đụng phần việc của người khác. Dùng branch hoặc checkout/worktree riêng khi có code đồng thời. Không force-push để vượt thay đổi mới trên remote.
2. Tra dependency và trạng thái thật tại roadmap. Đọc blueprint; với AD-00A/00B dùng [kế hoạch chi tiết](../superpowers/plans/2026-12-01-ad-00-foundation.md).
3. Xác định đường dẫn, API, acceptance scenarios và môi trường trước khi chuẩn bị dependencies. Trên laptop chọn [LaptopNative](laptop-native.md) theo OWN-AD-04, kể cả Backend checkout/archive được gọi từ Client. Ghi backendSourceSha, toolsSha nếu có, task build/publish/harness/live, fixture và native sẽ chạy ở đâu; không dò hoặc gọi Docker/Compose/WSL/Testcontainers.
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

Workflow `Repository foundation` kiểm tra tài liệu và Git policy. Xem [lệnh chạy contract gate AD-00A](build-and-release.md). AD-00D chạy locked restore, Headless và publish spike theo [hướng dẫn build](build-and-release.md#ad-00d--chạy-editor-nested-và-lookup-inline). AD-01A bổ sung runtime sản phẩm.

### Release publication trên laptop

Áp dụng [OWN-AD-03](../decisions/OWN-AD-03.md) và [lệnh LaptopWinX64](laptop-release.md): chọn profile tường minh, Release, `win-x64`, `SelfContained=false`; dùng output mới và notices/smoke mode `framework-dependent`. CI giữ Default hiện hữu. Không truyền RID/profile vào mọi lệnh build/test hoặc restore của solution, không thay SDK/lockfile để làm local publish chạy được.

Ghi command/profile, tested SHA, SDK, required/actual shared runtime và phạm vi kiểm chứng. `LOCAL VERIFIED` chỉ áp dụng phần đã chạy thật trên laptop; thiếu SDK/native thì ghi `NOT_RUN`. Gate CI/candidate self-contained vẫn có evidence riêng.

### Daily Dev và kiểm chứng Backend trên laptop

[OWN-AD-04](../decisions/OWN-AD-04.md) áp dụng cho toàn bộ A trên laptop. Dùng SQL Server native đã cấu hình khi task cần SQL; build/unit/contract và OpenAPI composition harness không cần SQL. Client và Host publication có restore graph khác nhau, theo [spec](laptop-native.md). Không dùng native fixture chưa triển khai, giả CI flags hoặc bỏ TLS/admission để gọi CI bootstrap. Nếu thiếu provider/SQL, chỉ gate liên quan BLOCKED/NOT_RUN.

[Plan AD-DEV-01](../superpowers/plans/2026-12-13-ad-dev-01-laptop-native.md) và [prompt laptop](prompts/ad-dev-01-laptop-implementation.vi.md) là điểm vào cho code sau PR tài liệu. Stop/Resume giữ Dev database, origin, draft/pending; integration fixture riêng, B NOT_REQUESTED. CI Default giữ nguyên.

## 5. Pin toolchain và package

`global.json` ghim SDK 10.0.405 với roll-forward tắt; cài đúng SDK khi bắt đầu .NET work. `NuGet.config` hiện chỉ có feed công khai nuget.org. Khi thêm project, khai báo version tập trung, commit `packages.lock.json` và chạy restore locked mode trong CI. Không phụ thuộc feed local, ổ đĩa cá nhân hoặc binary trong sibling repo.

Khi cập nhật version, ghi lý do/compatibility/license và kiểm tra các gates liên quan. Giữ Avalonia, themes, Headless và các control đúng dòng tương thích. Editor chứng từ dùng official NuGet `ProDataGrid [12.2.0]` với Nested theo [OWN-AD-02](../decisions/OWN-AD-02.md). Không thêm `LICENSE` cho mã nguồn project nếu Owner chưa chọn quyền cấp phép.

## 6. Cập nhật backend baseline

Chọn execution mode trước bước 1. Trên laptop, source pin/candidate vẫn chính xác dù working directory đổi sang Backend; provider dùng full tools SHA riêng và build Host/migrator/scripts từ product source đó. Không sửa pin chỉ để lấy tooling mới.

1. Đọc [backend-contract.lock.json](../../backend-contract.lock.json), xác định full commit SHA hiện tại và lý do cần đổi. Không lấy mutable `main` làm hợp đồng build.
2. Compare pinned commit với candidate: routes, DTO/scalars, auth/cookies, capabilities, errors, operation identity/outcome/retention và license. Thay đổi permission cache nội bộ không tự thay đổi wire contract.
3. Chạy importer AD-00A với nguồn Git được kiểm tra, chỉ allowlist paths. Import bytes/manifests/provenance vào `contracts/backend/`; không copy upstream agent instructions/build workflow hoặc secrets.
4. Kiểm tra hash và semantic parity; cập nhật source lock/import receipt/test expectations chỉ khi có lý do hợp lệ. WEB6 tiếp tục default-off nếu không có authorization và design tương ứng.
5. Nếu capture OpenAPI, theo [capture runbook](../contracts/openapi-capture.md): composition harness hiện hữu SQL-free dùng build và receipt riêng, không cần publish profile. Nếu kiểm chứng live HTTPS/SQL, dùng Host publication LaptopWinX64 và native fixture provider theo [LaptopNative](laptop-native.md), ghi product/tools SHA, effective profile, SQL version/schema/identity và scenario. Cả hai ghi artifact/hash/environment thật; không đổi nhãn harness thành live SQL hoặc gọi source-only snapshot là capture.
6. Commit baseline change cùng evidence và review; build client về sau dùng corpus trong repo và package feeds đã khai báo. Không đọc mutable upstream hoặc sibling checkout trong CI thông thường.

## 7. Encoding và dữ liệu cục bộ

Giữ quy ước tại [.gitattributes](../../.gitattributes)/[.editorconfig](../../.editorconfig). Markdown ngoài `.github` và nguồn .NET/PowerShell dùng UTF-8 BOM + CRLF trong working tree. Python/YAML/JSON/shell/dotfiles dùng UTF-8 không BOM + LF. Git blob text thông thường là LF; BOM vẫn được giữ. Khi tạo file qua script hãy đặt encoding/newline rõ, không chỉ trông chờ editor.

`contracts/backend/**` giữ nguyên byte và có quy tắc `-text`; importer phải loại bỏ nested `.gitattributes`/instructions không thuộc allowlist để tránh thay đổi policy. Không chạy formatter hay normalize toàn bộ tree qua corpus đóng băng. Draft DB, pending DB, log, tokens và signing keys không được commit.

## 8. Kết thúc và bàn giao

PR/commit description nêu vấn đề, phạm vi thay đổi, behavior mới, evidence và phần chưa chạy. Dùng [PR template](../../.github/pull_request_template.md). Trạng thái DONE chỉ đi cùng điều kiện thực tế của increment; README/AGENTS cần được cập nhật nếu stage đã chuyển sang có code.

Phân biệt **A** (phát triển, review, CI và artifacts thuộc scope), **B** (Owner yêu cầu thử sản phẩm), **C/D** (dùng binary/tài liệu). B mặc định NOT REQUESTED. Không đưa trial laptop hoặc người xác nhận thứ hai vào required gate mặc định. Không bỏ qua CI fail bằng cách gọi đó là hoạt động B.

Riêng AD-00D, Owner đã yêu cầu lượt laptop Windows trên chính PR. [Prompt bàn giao](prompts/ad-00d-laptop-verification.vi.md) tìm PR theo branch/base, khóa tested SHA, chạy và lưu evidence, rồi push commit evidence và bình luận vào PR. [Dossier](../evidence/ad-00d/README.md) theo dõi trạng thái lượt này.

Sau push hoặc merge đã được phép, kiểm tra remote HEAD và CI thật. PR ghi commit, checks, bằng chứng và các phụ thuộc còn mở.

## 9. Mẫu giao việc tiếp theo

Owner có thể dùng nguyên văn:

> Triển khai AD-00A trong MyDmsVn.AvaloniaDesktop theo AGENTS.md và docs/superpowers/plans/2026-12-01-ad-00-foundation.md. Hoàn tất corpus/toolchain/contract tests, kiểm tra độc lập và tạo PR reviewable. Giữ backend pin nếu chưa có lý do đổi; không triển khai AD-00B hoặc runtime sản phẩm trong PR này. Báo rõ checks đã chạy, live OpenAPI chưa capture nếu thiếu backend Development, và các phụ thuộc còn lại.

Mẫu này là nội dung giao việc tương lai, không tự phát sinh authorization thực thi trong commit tài liệu.
