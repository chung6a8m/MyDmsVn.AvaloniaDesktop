# Prompt Codex — Kiểm chứng AD-00D trên laptop Windows x64

Sao chép phần từ “Nhiệm vụ” đến hết vào Codex đang chạy trên laptop Windows x64 có desktop session tương tác và quyền Git vào repository. Phiên này thực hiện kiểm chứng Owner đã yêu cầu cho AD-00D và gắn evidence vào đúng PR.

## Nhiệm vụ

Kiểm chứng editor chứng từ Nested + `ProDataGrid [12.2.0]` và lookup inline của AD-00D trên laptop này. Chạy code trong PR hiện tại của `chung6a8m/MyDmsVn.AvaloniaDesktop`, branch `codex/ad-00d-nested-inline-lookup` hướng vào `main`. Dùng dữ liệu tổng hợp đi kèm và giữ kết quả, giới hạn và lỗi quan sát được. Commit/push hồ sơ đã làm sạch vào cùng PR và thêm bình luận tóm tắt vào PR. Giữ nguyên trạng thái merge, release và deployment.

### 1. Xác định đúng source và môi trường

1. Đọc `AGENTS.md`, [OWN-AD-02](../../decisions/OWN-AD-02.md), [thiết kế AD-00D](../../architecture/inline-product-lookup.md), [hướng dẫn build](../build-and-release.md), [hồ sơ](../../evidence/ad-00d/README.md) và [ca kiểm chứng](../../evidence/ad-00d/cases.json) từ PR đang mở.
2. Quan sát remote, repo status và PR thật. Nếu có GitHub CLI, dùng lệnh dưới đây từ repo. Dùng API tương đương nếu CLI không có. Chọn đúng một PR mở, xác nhận repo của cả hai đầu, head branch và base branch đúng như trên. PR #3, PR #4 và các SHA trong bundle là tham chiếu lịch sử. Ghi PR number, URL, full HEAD SHA, base branch và base SHA quan sát được.

   ```powershell
   $repo = 'chung6a8m/MyDmsVn.AvaloniaDesktop'
   $branch = 'codex/ad-00d-nested-inline-lookup'
   gh pr list --repo $repo --state open --base main --head $branch --json number,url,headRefName,headRefOid,headRepository,headRepositoryOwner,isCrossRepository,baseRefName
   # Thay <number> bằng số PR đã quan sát được.
   gh api "repos/$repo/pulls/<number>" --jq '{head: .head.sha, base: .base.sha}'
   git remote -v
   git status --short
   git fetch origin "refs/heads/$branch" "refs/heads/main"
   git ls-remote origin "refs/heads/$branch" "refs/heads/main"
   ```

3. Xác nhận fetched commit trùng head OID của PR, tạo worktree mới ở đúng SHA và xác nhận trạng thái sạch trước khi chạy. Gắn mỗi lệnh và artifact với SHA đã chạy. Khi PR HEAD thay đổi trước hoặc trong phiên, xác định diff và kiểm lại đúng commit nếu code/gate đổi. Giữ kết quả đã chạy theo SHA cũ.

   ```powershell
   $testedSha = '<full head SHA đã xác nhận>'
   $worktree = Join-Path ([IO.Path]::GetTempPath()) "ad-00d-$([guid]::NewGuid())"
   git worktree add --detach $worktree $testedSha
   Set-Location $worktree
   git rev-parse HEAD
   git status --porcelain
   ```
4. Ghi giờ UTC, Windows edition/version/build, RID `win-x64`, physical/VM, kiểu desktop session, scale thực, input method được dùng, SDK/runtime .NET thật và version app. Chạy `dotnet --version` từ worktree, SDK phải khớp `global.json`. Ghi base provenance từ backend lock và tham chiếu Kit. Che tên máy, tên tài khoản, thư mục cá nhân và mọi bí mật trước khi lưu.

### 2. Chạy gate trên checkout sạch

**Quy tắc publication hiện hành (OWN-AD-03):** khi tạo Release package mới trên laptop, dùng [LaptopWinX64](../laptop-release.md) với `win-x64`, `SelfContained=false`, notices mode `framework-dependent` và output mới. Giữ các bước build/test của AD-00D. Bản CI Default/self-contained có thể được dùng làm evidence package riêng nếu đúng SHA; không gọi gate/probe chỉ hỗ trợ SCD trên gói laptop FDD rồi đổi nhãn kết quả. Ghi command/profile, deployment mode và shared runtime thật của lượt FDD.

1. Dùng các lệnh AD-00D ở [build và release](../build-and-release.md) và workflow tại SHA đã checkout. Chạy repository validator, locked restore, Release build, toàn bộ spike unit/Headless bằng xUnit XML, verifier yêu cầu test count dương, và publish `win-x64` nếu chọn chạy bản packaged. Ghi argv, exit code, thời gian, artifact/report. Đọc total/passed/failed/skipped/errors/not-run thật từ XML. Nếu chạy thêm filter để chẩn đoán, lưu report độc lập với full suite.
2. Kiểm tra declared và resolved package, `contentHash` từ lock, SHA-256 của nupkg/assembly từ restore cache hoặc output và informational version của assembly đã load nếu có snapshot. Ghi rõ file nào thực sự đã hash và cách lấy version. Ở G-AD-00D-01, xác nhận snapshot có retained rows/cells đã hiện thực hóa và `surfaceCount=0`, `rowless=false`, `fallback=false`, đồng thời `assembly.sha256` khớp DLL chính thức trong `spikes/ad-00b/native-launch.py`. Ở mọi snapshot tương tác, đối chiếu revision trong `clientAssembly.informationalVersion` với `$testedSha` và `clientAssembly.sha256` với SHA-256 của `GridLookupDock.Spike.dll` thuộc chính output đang chạy; thực hiện cả khi dùng receipt CI cho package. Chỉ hash grid DLL là chưa đủ để nhận dạng source của client. Nếu dùng evidence đóng gói thay cho snapshot nhận dạng, đính kèm `*.result.json` có `outcome=PASS` và `provenance.clientCommit` khớp tested SHA, cùng RID, package đang chạy, raw receipt và hash. Dùng `NOT_RUN` hoặc `BLOCKED` nếu thiếu quan sát bắt buộc.
3. Chạy native từ output Release của SHA vừa build hoặc artifact `win-x64` có provenance đúng SHA. Ghi tên/hash artifact (hoặc exe và grid DLL), đường dẫn rút gọn, argv và fixture được chạy. Dùng thư mục capture riêng trong `artifacts/` và bật snapshot theo mục AD-00D của build guide. Lên lịch job gửi `.request` trước khi đưa spike ra trước và bắt đầu ca. Khi cần capture trong lúc edit, giữ spike ở foreground đến hết chuỗi. Snapshot dùng xác nhận focus cần `isActive=true` và `editor.focused=true` ở các mốc editor phải giữ focus. Capture native chỉ được tính khi thao tác trực tiếp vào cửa sổ hiện trên Windows, bằng phím/chuột thật hoặc công cụ input đã xác nhận focus ở cửa sổ spike. Nếu cần Owner thao tác thủ công vì công cụ local không điều khiển được cửa sổ, ghi chính xác ai và cách thực hiện. Chạy Headless riêng nếu thiếu desktop session.

### 3. Chạy ca người dùng trong cửa sổ native

Lấy từng ID và expected từ [cases.json](../../evidence/ad-00d/cases.json). Dùng fixture Sales nhỏ, mở document có sẵn và ghi LineId, ProductId/mã/tên/đơn vị, Qty, đơn giá và Gift trước khi chỉnh. Chọn mã từ catalog hiện tại. Ghi lại phím thực sự được gửi, ô đang focus, nội dung textbox/popup và thay đổi trên đúng LineId. Dùng snapshot trước/sau cho mỗi ca liên quan đến state và ảnh đã cắt và làm sạch cho popup đang mở, validation và kết quả sau commit. Khi kỹ thuật capture chỉ lấy được cửa sổ chính, dùng vùng màn hình chứa popup rồi xác minh ảnh còn thấy kết quả và chỉ chứa dữ liệu tổng hợp.

- Chứng minh lần lượt gõ ngay ký tự đầu từ ô Product, F4/Alt+Down để mở popup, Up/Down và Enter, Tab/Shift+Tab, Escape hai bước, text không match và chọn bằng chuột. Đối chiếu highlight và giá trị đã commit qua UI hoặc snapshot `grid.inlineLookup`. Ca Escape kiểm tra lần đầu trả text về giá trị gốc, đóng popup và giữ edit, rồi lần hai hủy edit. Tab/Shift+Tab cần ca hợp lệ và ca bị validation chặn. Thử cả Shift+Enter, Ctrl+Enter và Alt+Enter với text không hợp lệ: phải giữ text/focus và không chuyển dòng. Thử xác nhận mã hoặc tên khớp chính xác một sản phẩm, đồng thời ghi trạng thái trước khi xác nhận để chứng minh gõ chữ chưa làm commit.
- Bấm **Thêm dòng** trong một chứng từ và kiểm tra Product editor của đúng dòng nháp được mở ngay. Ghi dòng mới và ProductId ban đầu, gõ mã rồi xác nhận ngay trong ô và kiểm tra cùng LineId đã nhận đủ dữ liệu sản phẩm. Ca này ghi riêng ở `G-AD-00D-11`.
- Sửa liên tiếp các dòng thực sự khác LineId, trong đó có hai dòng cùng sản phẩm. Khi search đang chạy, cancel hoặc chuyển/xóa dòng hay đóng document rồi quan sát editor hiện hành. Dùng những lượt thật có thể tái lập. Chỉ ghi PASS cho thứ tự A hoàn tất sau B ở lớp có harness điều khiển được thứ tự. Ghi workload, scale và hiện tượng cuộn nếu thực hiện ca viewport.
- Scope Windows lần này là workflow inline. UIA TextPattern selection, phát âm qua screen reader, native IME đang composition, mixed DPI và độ rõ nhãn tab LightDock theme Light nằm trong backlog của OWN-AD-02. Focus và keyboard editor vẫn thuộc checklist AD-00D. Ghi `NOT_RUN` hoặc `BLOCKED` cho case native khi thiếu khả năng thao tác hoặc quan sát bắt buộc, kèm lý do. Với mỗi ca fail, lưu bước tái hiện, kết quả mong đợi/quan sát, LineId và ảnh/snapshot có liên quan. Commit của lượt laptop chỉ chứa evidence và tài liệu. Mọi sửa hành vi và kiểm lại commit mới được thực hiện trong lượt kỹ thuật riêng.

### 4. Lưu và gắn vào chính PR

1. Sinh folder `docs/evidence/ad-00d/runs/<tested-sha>/win-x64/` với `README.md`, `manifest.json`, `commands.json`, `results.json` và artifact chọn lọc theo [schema hồ sơ](../../evidence/ad-00d/README.md). Gõ đường dẫn full SHA chính xác. Dùng thư mục con UTC khi có lượt đã lưu tại cùng SHA. Markdown dùng UTF-8 BOM + CRLF, JSON dùng UTF-8 LF. Giữ file ảnh/snapshot đủ review và chỉ chứa cửa sổ/dữ liệu tổng hợp. Lược bỏ secret, cookie, token, account/hostname, path riêng tư và log không cần thiết rồi tính hash từ file đính kèm thực tế sau khi làm sạch.
2. Cập nhật [dossier AD-00D](../../evidence/ad-00d/README.md) với link run, tested SHA và pass/fail/not-run theo lớp. Dùng status khớp với bằng chứng. Chạy validator và whitespace trên diff/index, xác nhận file staged thuộc phạm vi và SHA/hash report khớp.
3. Quan sát lại PR HEAD và remote branch. Nếu branch đã tiến, giữ run gắn với source thật, hòa vào remote hiện tại bằng fast-forward/cherry-pick phù hợp và chạy lại gate nếu code/workflow thay đổi. Không force-push. Commit và push vào đúng head branch của PR bằng refspec rõ ràng, ví dụ `git push origin "HEAD:refs/heads/$branch"` từ worktree evidence. Kiểm tra remote evidence commit và URL file đã xuất hiện. Commit evidence mới có SHA riêng, dùng trường `testedSha` cho source đã chạy.
4. Bình luận vào chính PR đã xác định bằng GitHub CLI/API với tested SHA, evidence commit, Windows/build/RID, renderer/package, số case/test từng lớp, các fail/not-run và link run theo commit. Với GitHub CLI, lưu nội dung vào một file tạm rồi chạy `gh pr comment <number> --repo $repo --body-file <summary.md>`. Nếu không có quyền push/comment, giữ folder đã kiểm chứng, ghi chính xác hành động bị chặn và báo vị trí kết quả trên laptop.
5. Trả về PR URL, tested SHA, evidence commit SHA, link run, kết quả và case còn mở. Không đóng PR hay merge.
