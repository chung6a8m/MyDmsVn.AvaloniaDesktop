# Kiểm chứng AD-00C bằng Codex trên laptop Windows

Đối với đợt Owner duyệt ngày 02/12/2026, dùng [hồ sơ focused qualification](../../evidence/ad-00c/focused-qualification/README.md) để chọn đúng SHA/package. Đợt này ưu tiên Virtualized và đo Nested. TreeDataGrid nằm ngoài phạm vi. Giữ bản quan sát cũ theo đúng SHA. Khi chứng minh nhập liên tục, gửi Shift+Tab và chữ số trong cùng chuỗi input. Với ca cuộn, gửi thao tác trở về và chữ số liên tiếp. Chỉ yêu cầu snapshot sau chữ số. Dùng nút **Đổi sáng/tối** để đổi theme trong cửa sổ spike hiện tại.

Bạn đang thực hiện kiểm chứng Windows cho AD-00C của MyDmsVn.AvaloniaDesktop. Hãy chủ động hoàn tất các bước tự động và các thao tác native có thể thực hiện; chỉ hỏi tôi khi còn một hành động native cụ thể mà công cụ không làm được, hoặc một quyết định Owner thật sự cần chốt.

## 1. Mục tiêu, phạm vi và nguồn chỉ dẫn

PR #2 đã merge tại `67a1fd6f07914829e5640ad792877e090ed402f9`. Cần kiểm chứng **HEAD mới nhất của PR riêng từ branch `codex/ad-00c-grid-qualification`**, gồm candidate Virtualized có patch và baseline Nested. Không kiểm lại SHA cũ rồi gọi đó là kết quả PR hiện tại.

Được phép đọc, build, đo, chạy spike synthetic và sửa lỗi thuộc phạm vi trên branch có thể review. Giữ nguyên công việc không liên quan; không reset/clean/stash, ghi đè checkout hoặc xóa cache/dữ liệu người dùng. Không tự merge PR mới, release/deploy, mua hay sử dụng license key chưa được cho phép, gửi thông báo cho người khác, hoặc triển khai Sales editor sản phẩm.

Đọc AGENTS.md của checkout được kiểm và các tài liệu sau trước khi làm:

- `docs/superpowers/specs/2026-12-01-ad-00c-grid-qualification-design.md` và plan cùng ngày trong `docs/superpowers/plans/`.
- `spikes/ad-00b/README.md`, CLI/parser thực tế, `native-launch.py`, `Diagnostics/NativeLaunch.cs`, `Diagnostics/GridProbe.cs`, source manifest và README của `ProDataGrid.Patched`.
- `docs/evidence/ad-00c/README.md`, quyết định AD-00C, `docs/testing/test-policy.md`, `docs/testing/acceptance-matrix.md`, `docs/development/build-and-release.md` và roadmap index.

Nếu final branch khác ví dụ lệnh dưới đây, đối chiếu source và README để dùng đúng giao diện đã được triển khai; ghi rõ khác biệt. Không bỏ một gate chỉ vì script thiếu. Skill/tool tùy chọn thiếu thì thực hiện tương đương bằng công cụ sẵn có.

## 2. Chốt đúng PR HEAD và tạo worktree riêng

Dùng GitHub CLI/API/connector để tìm PR theo repo và branch; không đoán số PR. Khi có GitHub CLI, ví dụ PowerShell:

~~~powershell
$ErrorActionPreference = 'Stop'
$env:AVALONIA_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
function Run([string]$Exe, [string[]]$Arguments) {
    Write-Host ("$Exe " + ($Arguments -join ' '))
    & $Exe @Arguments
    Write-Host "exit=$LASTEXITCODE"
    if ($LASTEXITCODE -ne 0) { throw "$Exe failed with exit code $LASTEXITCODE" }
}
$Repo = 'chung6a8m/MyDmsVn.AvaloniaDesktop'
$Branch = 'codex/ad-00c-grid-qualification'
$Prs = @(Run gh @('pr','list','--repo',$Repo,'--head',$Branch,'--state','all',
    '--json','number,url,state,headRefName,headRefOid,baseRefName') | ConvertFrom-Json)
$MatchingPrs = @($Prs | Where-Object { $_.headRefName -eq $Branch -and $_.baseRefName -eq 'main' })
if ($MatchingPrs.Count -ne 1) { throw 'Resolve the exact AD-00C PR from observed metadata before proceeding.' }
$Pr = $MatchingPrs[0]
$ExpectedSha = [string]$Pr.headRefOid
if ($ExpectedSha -notmatch '^[0-9a-f]{40}$') { throw 'Missing full PR head SHA.' }
$RunId = Get-Date -Format 'yyyyMMdd-HHmmss'
~~~

Lưu URL, số, trạng thái PR, full head SHA và thời điểm UTC. Nếu PR không tồn tại hoặc có nhiều kết quả, kiểm metadata/ref để giải quyết; không chọn PR #2 hay kết quả đầu tiên tùy tiện. Nếu PR đã merge/đóng, ghi trạng thái thực và chốt rõ nguồn đang kiểm; không coi branch label là chứng cứ.

Ưu tiên dùng repo local đã xác minh đúng remote, chỉ thêm worktree tại đường dẫn mới. Ghi `git status --short` và danh sách worktree trước thao tác; không chuyển branch trong checkout có thay đổi. Chọn một workspace parent có thật, đo dung lượng ổ chứa nó trước clone theo bước 3. Nếu chưa có repo phù hợp, clone `--no-checkout` vào thư mục mới trong workspace được phép:

~~~powershell
# $WorkspaceParent là absolute path của workspace parent vừa quan sát, ngoài checkout có thay đổi.
$TaskRoot = Join-Path $WorkspaceParent "ad-00c-verification-$RunId"
if (Test-Path $TaskRoot) { throw 'Choose a new task path; do not overwrite an existing run.' }
New-Item -ItemType Directory -Path $TaskRoot | Out-Null
$Source = Join-Path $TaskRoot 'source'
Run git @('clone','--no-checkout','https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop.git',$Source)
$FetchRef = "refs/remotes/origin/ad-00c-verify-$RunId"
Run git @('-C',$Source,'fetch','origin',"refs/pull/$($Pr.number)/head:$FetchRef")
$FetchedSha = (Run git @('-C',$Source,'rev-parse',$FetchRef)).Trim()
if ($FetchedSha -ne $ExpectedSha) { throw 'PR changed during fetch; refresh metadata and pin the newly observed SHA.' }
$Worktree = Join-Path $TaskRoot "verify-$($ExpectedSha.Substring(0,12))"
Run git @('-C',$Source,'worktree','add','--detach',$Worktree,$ExpectedSha)
Set-Location $Worktree
if ((Run git @('rev-parse','HEAD')).Trim() -ne $ExpectedSha) { throw 'Wrong verification HEAD.' }
Run git @('merge-base','--is-ancestor','67a1fd6f07914829e5640ad792877e090ed402f9','HEAD')
Run git @('status','--short')
~~~

Nếu tái sử dụng repo đúng remote thì thay bước clone bằng đường dẫn đã quan sát, giữ ref/worktree mới duy nhất. Không yêu cầu checkout chính sạch bằng cách tự dọn nó. Đối chiếu PR head thêm lần nữa ngay trước các gate và khi kết thúc bằng `gh pr view <số PR đã tìm> --repo chung6a8m/MyDmsVn.AvaloniaDesktop --json headRefOid --jq .headRefOid` hoặc API tương đương. Nếu head đổi trong lúc kiểm, giữ kết quả SHA cũ, fetch SHA mới và chạy lại gates cần thiết trên SHA mới; không trộn bằng chứng hai source thành một PASS.

## 3. Môi trường, dung lượng và gates tự động

Đo dung lượng trống trên ổ chứa worktree/artifacts và cache NuGet trước restore/build; ghi lại sau restore, build, publish và archive để thấy nhu cầu thực. Dùng `Get-PSDrive -PSProvider FileSystem` hoặc API tương đương, ghi path/volume liên quan. Nếu chưa có baseline thì ghi “chưa đo”; không bịa mức GB tối thiểu. Chỉ publish một RID local; không dọn global NuGet cache hoặc dữ liệu khác để lấy chỗ. Nếu thiếu đĩa, giữ logs và nêu đúng bước bị chặn.

Ghi Windows edition/version/build, OS/process architecture, CPU/RAM, physical/VM/remote session, màn hình/resolution, scale/DPI từng màn hình, kích thước client theo DIP và render scale, keyboard layout, IME/tên/version/chế độ đang dùng. Những thông số chưa quan sát được phải ghi rõ. Chọn RID theo môi trường thật và project hỗ trợ: Windows x64 dùng `win-x64`; không suy native ARM64 từ chạy x64 emulation.

Đặt hai biến telemetry trên **mọi process chạy dotnet**, kể cả `--info`, `--version`, restore/build/test/publish và process con. Phải dùng SDK `10.0.404`, `net10.0` và lockfiles hiện tại; không sửa `global.json` hay regenerate lock để né lỗi. SDK thiếu thì cài đúng version bằng phương thức được phép hoặc báo blocker cụ thể. Python cần 3.11+.

Tạo thư mục bằng chứng mới theo full source SHA/RID/run. Ví dụ sau chạy từ repository root; wrapper `Run` phải dừng khi exit code khác 0, và lưu command, stdout/stderr, exit code vào log:

~~~powershell
$Rid = 'win-x64' # Chỉ sau khi xác minh OS/process architecture.
$Evidence = Join-Path $Worktree "artifacts/ad-00c/$ExpectedSha/$Rid/$RunId/evidence"
$Package = Join-Path $Worktree "artifacts/ad-00c/$ExpectedSha/$Rid/$RunId/package"
New-Item -ItemType Directory -Force -Path $Evidence | Out-Null
Start-Transcript -LiteralPath "$Evidence/commands.txt"
$Pr | ConvertTo-Json | Set-Content -LiteralPath "$Evidence/pr-head.json"
Get-PSDrive -PSProvider FileSystem | Format-Table Name,Used,Free,Root
$ContractTests = 'tests/MyDmsVn.Client.Contracts.Tests/MyDmsVn.Client.Contracts.Tests.csproj'
$SpikeTests = 'spikes/ad-00b/GridLookupDock.Spike.Tests/GridLookupDock.Spike.Tests.csproj'
$App = 'spikes/ad-00b/GridLookupDock.Spike/GridLookupDock.Spike.csproj'
Run dotnet @('--info')
if ((Run dotnet @('--version')).Trim() -ne '10.0.404') { throw 'SDK does not match global.json.' }
Run python @('tools/verify_repository.py')
Run python @('tools/verify-prodatagrid-source.py')
Run python @('-m','unittest','discover','-s','tests/tooling','-v')
Run python @('tools/import-backend-contract.py','--verify','--lock','backend-contract.lock.json','--output','contracts/backend')
Run python @('tools/verify-route-inventory.py','--source','contracts/backend/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs',
    '--expected-count','57','--inventory','contracts/captures/routes/native-route-inventory.json','--lock','backend-contract.lock.json')
Run dotnet @('restore',$ContractTests,'--locked-mode','--configfile','NuGet.config')
Run dotnet @('run','--no-restore','--project',$ContractTests,'-c','Release','--','-xml',"$Evidence/contracts.xml")
Run python @('tools/verify-test-results.py',"$Evidence/contracts.xml",'--require-nonzero','--allow-skipped','0')
Run dotnet @('restore',$SpikeTests,'--locked-mode','--configfile','NuGet.config')
Run dotnet @('run','--no-restore','--project',$SpikeTests,'-c','Release','--','-xml',"$Evidence/spike.xml")
Run python @('tools/verify-test-results.py',"$Evidence/spike.xml",'--require-nonzero','--allow-skipped','0')
Run git @('show','--format=','--check','HEAD')
Run git @('diff','--check')
~~~

Ghi discovered/passed/failed/skipped thực tế. Không dùng số test lịch sử làm kết quả; zero-test filter, test không discover, XML cũ và skipped case không là PASS. Xác nhận suite thật có các hồi quy focus, fallback/empty surface, Gift, numeric hai culture, commit/cancel và Dock. Phân biệt headless/preedit mô phỏng với native GUI. Các CI khác OS và capture HTTPS chỉ dẫn kết quả thật theo SHA/link; không biến Windows local thành kiểm chứng ba OS hoặc integration backend.

## 4. Publish một RID và chốt danh tính package

Theo lệnh README/workflow cuối nếu restore graph yêu cầu tham số bổ sung; tối thiểu phải locked restore, self-contained, không trimming/AOT:

~~~powershell
Run dotnet @('restore',$App,'--locked-mode','--configfile','NuGet.config',
    '-p:SelfContained=true','-p:PublishTrimmed=false','-p:PublishAot=false')
Run dotnet @('publish',$App,'--no-restore','-c','Release','-r',$Rid,'--self-contained','true',
    '-p:PublishTrimmed=false','-p:PublishAot=false','-o',$Package)
Run python @('spikes/ad-00b/package-notices.py',$Package)
$Archive = Join-Path (Split-Path $Package) "spike-$Rid.tar.gz"
Run tar.exe @('-czf',$Archive,'-C',$Package,'.')
Get-FileHash $Archive -Algorithm SHA256
~~~

Lập manifest với full client SHA, backend contract pin, upstream grid `8ea600f0659664a1ec572716a261f6c349a02de4`, patch revision/version thực, SDK/runtime/RID, hash SHA-256 của `global.json`, NuGet config, **mọi lockfile tham gia** (contracts, spike tests, app, patched grid), source manifest, DLL grid trong publish và archive package. Giữ `third-party-notices/INDEX.txt`, cả hai MIT notices của grid và notices runtime/transitive đúng package. Thiếu notices/identity hoặc source verifier lỗi là FAIL, không thay bằng ghi chú “MIT”. Không cần private signing key hoặc source checkout ngoài repo để build.

Đóng gói output sau khi thêm notices, ghi archive hash và kiểm danh sách nội dung. So sánh DLL hash trong published package với hash của assembly **thực sự được load** trong native receipt, cùng FullName và InformationalVersion. AssemblyVersion `12.2.0.0` riêng lẻ không phân biệt patch. Không gán archive/hash của PR #2 hay NuGet gốc cho candidate đã patch.

## 5. Native launch: tiến trình mới cho từng mode/culture

Đọc parser cuối để xác nhận `--renderer virtualized|nested`, `--editor-culture vi-VN|en-US` và `--native-probe REPORT` đúng như triển khai. Cờ lạ/trùng/thiếu giá trị hoặc giá trị sai phải bị từ chối rõ ràng. Nếu culture option chưa được triển khai như tài liệu, ghi chênh lệch; không tự dùng cờ không tồn tại hoặc đổi Windows locale để giả định fixture en-US.

~~~powershell
foreach ($Renderer in @('virtualized','nested')) {
    foreach ($Culture in @('vi-VN','en-US')) {
        $Report = Join-Path $Evidence "launch-$Renderer-$Culture.json"
        Run python @('spikes/ad-00b/native-launch.py','--rid',$Rid,'--package',$Package,
            '--archive',$Archive,'--renderer',$Renderer,'--editor-culture',$Culture,'--report',$Report)
    }
}
~~~

Harness kiểm tra worktree sạch, kể cả file source mới chưa track. Output trong artifacts/ được Git ignore. Nếu phát hiện thay đổi, giữ nguyên chúng, dùng worktree sạch hoặc commit fix đã review rồi build lại. Giữ từng JSON gốc, file `.result.json` nối provenance với hash receipt và hai log stdout/stderr. Nếu một ca lỗi, ghi nhận lỗi rồi chạy các ca độc lập còn lại. Giữ dữ liệu của lần chạy lỗi trước khi thử lại, vì harness xóa receipt cũ cùng tên.

Harness phải khởi chạy **executable đã publish bằng absolute path**, với working directory mới nằm ngoài package/checkout, xóa hoặc tránh receipt cũ, giới hạn thời gian, kiểm process exit code và validate receipt. Chạy Virtualized và Nested bằng các process riêng; khi culture option có thật, chạy cả vi-VN và en-US trên cùng package. Giữ receipt lỗi, stdout/stderr và lý do timeout. Ví dụ giao diện app, không phải flags của Python harness:

~~~text
<absolute package>/GridLookupDock.Spike.exe --renderer virtualized --editor-culture vi-VN --native-probe <absolute evidence>/launch-virtualized-vi-VN.json
<absolute package>/GridLookupDock.Spike.exe --renderer nested --editor-culture vi-VN --native-probe <absolute evidence>/launch-nested-vi-VN.json
~~~

Kiểm schema/version, outcome, RID/process architecture, culture, fixture 10.000 × 40, viewport hữu hạn có kích thước dương, logical rows nằm trong tập dữ liệu, visible slots/columns đúng vùng hiển thị và assembly identity/hash. Window tiêu chuẩn là 1280 × 800 DIP; ghi kích thước thực nếu OS giới hạn, rồi so sánh cùng kích thước giữa hai mode. Không áp số 23 hàng hay 11 cột lịch sử cho mọi DPI.

- Virtualized chỉ đạt khi requested/effective mode đúng, không fallback, có surface gắn vào visual tree và render plans hoàn thành, nonempty logical rows và display columns được quan sát độc lập. Cần zero idle owned/attached cells và số row controls giới hạn trong vùng hiển thị. Ghi `rowless`, số row controls và thời điểm gắn UIA thực tế. OS accessibility có thể tạo row controls trong khi surface vẫn vẽ; trường hợp đó có thể đạt tiêu chí virtualization ngang. Chỉ xác nhận tối ưu rowless khi chính snapshot ghi `rowless=true` và không có row controls.
- Nested phải thấy retained rows/cells/content thực và nonempty display. Chi phí retained cells được ghi nhận để so sánh; nó không chứng minh đạt tiêu chí horizontal virtualization.
- Zero cells, không có ảnh lỗi hoặc process exit 0 riêng lẻ không đủ. Empty surface, snapshot unavailable, số 0 do thiếu reflection member hay Virtualized chạy retained fallback đều không được PASS.

Receipt khởi động xong rồi app thoát. Đây chỉ là **native launch**, không chứng minh follow-on typing, LineId/commit counter trong phiên sau, active IME hay accessibility.

## 6. Native interaction và phép đo không làm thay đổi renderer

Mở phiên **interactive mới, không có `--native-probe`**, từ ngoài package, với renderer/culture được ghi rõ. Trước baseline và các thao tác chuột/phím/scroll, không mở Inspect.exe, Accessibility Insights, UIA tree traversal hoặc automation peer của grid: chúng có thể materialize row controls trên chính instance ấy. Chạy accessibility ở một process mới riêng sau đó. Nếu công cụ điều khiển tự động đã tạo UIA peer, ghi phiên đó là automation-attached; tạo process khác cho baseline sạch.

Dùng input thật của Windows: keyboard/mouse/trackpad/clipboard. Không thay raw text bằng gọi setter rồi gọi đó là native input. Probe thụ động phải đọc state hiện hữu; không đăng ký CellPrepared/CellClearing, LoadingRow/UnloadingRow hoặc gọi API tạo compatibility cells để “đếm”. Không gọi Focus/BeginEdit bù vào giữa phép thử giữ focus.

Ghi bảng phase cho mỗi renderer: initial idle; horizontal-only tới cuối/về; vertical-only tới cuối/về; combined tới cuối/về; active edit; commit/cancel cleanup. Lặp ít nhất ba round trips để phát hiện tích lũy, giữ axis không kiểm ở vị trí cố định. Dùng extent−viewport và offset thực, chứng minh đã thấy display column 39 hoặc dòng cuối; không coi một lần cuộn nhỏ là đã tới cuối. Tách logical rows, row controls, displayed/compatibility/recycled row-owned cells và content, grid-wide attached cells, visible columns, surface/plans, editor thực và selected line. Nếu scope không đếm detached pools, nêu giới hạn ấy.

Thời gian/allocated bytes là số đo theo phase với cách đo cụ thể, loại snapshot/log/assert khỏi vùng timing; ghi có/không gồm render pumping. Không tạo ngưỡng SLO tùy ý từ một máy. Sau edit Gift, retained rows có thể còn do lifecycle của checkbox; ghi state thực, kiểm editor/compatibility-cell cleanup khi kết thúc row edit, không ép zero row controls ở mọi phase.

Ở headless, vertical-only và combined đưa dòng đang sửa ra khỏi viewport rồi quay lại đã giữ LineId/raw/caret nhưng focus=false. Trên laptop, gõ tiếp ngay sau khi quay về **trước khi click/F2/Focus** và ghi ký tự thật đi đâu. Nếu cần lấy lại focus, thử riêng và ghi thao tác phục hồi.

Ví dụ mở phiên thật với working directory tách khỏi package, sau đó ghi PID. Đóng phiên trước khi bắt đầu phép thử độc lập:

~~~powershell
$InteractiveDir = Join-Path $TaskRoot 'native-working-directory'
New-Item -ItemType Directory -Force -Path $InteractiveDir | Out-Null
$Renderer = 'virtualized'
$Culture = 'vi-VN'
$Process = Start-Process -FilePath (Join-Path $Package 'GridLookupDock.Spike.exe') -WorkingDirectory $InteractiveDir `
    -ArgumentList @('--renderer',$Renderer,'--editor-culture',$Culture) -PassThru
$Process.Id
~~~

Thực hiện các ca sau cho Virtualized, đối chiếu Nested trên cùng fixture/package; numeric hai culture dùng fixture thực chọn được:

| Ca | Thao tác và điều cần chứng minh |
| --- | --- |
| Giữ focus ngang — hồi quy chính | Mở Quantity bằng thao tác UI, chọn nội dung rồi gõ `-`. Ghi raw/caret/selection/focus và identity quan sát được. Layout/resize ngang, cuộn tới cuối ngang và về, giữ nguyên axis dọc. Gõ `7` ngay **không click lại editor, không Focus/BeginEdit/reopen**. Kết quả phải là `-7`, caret 2, vẫn edit, chưa commit; editor/LineId không đổi nếu có phép đo trực tiếp. Ghi cả lúc editor bị clip. Chạy thêm một ca có selection không rỗng rồi gõ thay selection sau round trip. |
| Cuộn dọc và combined | Tách hai phép thử, ghi row/editor lifecycle, dữ liệu/raw/caret khi quay lại, Gift và line identity. Nếu editor đã kết thúc hoặc cần F2/re-entry, ghi đúng thao tác đó; không gọi đây là bằng chứng same-editor/focus ngang. Kiểm không mất draft, không nhảy sang dòng trùng sản phẩm, không commit lặp. |
| Numeric, commit, cancel | Chạy Quantity/UnitPrice với vi-VN (`1,25`, raw `1,`) và en-US (`1.25`, raw `1.`). Raw `-`/separator dang dở và giá trị ngoài quy tắc không được commit khi Enter/Tab; giữ focus và báo đúng field/dòng. Giá trị hợp lệ commit một lần khi hành động commit; mở lại giữ giá trị đúng. Escape phục hồi giá trị/raw/caret đầu edit và không tăng commit. Kiểm Qty 0 bị từ chối, UnitPrice 0 được chấp nhận. Chọn cả dòng cuối/lookup-added để kiểm validation không làm rơi focus khi viewport đổi. |
| Gift, Tab/Shift+Tab, hai dòng trùng ProductId | Thêm cùng sản phẩm hai lần qua lookup; kiểm vẫn hai dòng độc lập, giữ thứ tự, unit, Qty, Price, Gift và LineId khi quan sát được. Tab đi Quantity → Price → Gift → Quantity dòng kế; Space đổi Gift đúng dòng; Shift+Tab đi ngược qua Gift tới Price, không thoát toolbar. Cuộn khỏi vùng rồi về để kiểm display refresh. |
| Clipboard và lookup | Dùng clipboard synthetic của Windows, Ctrl+A/C/V, undo và selection/caret; ghi giá trị trước/sau. Trong lookup, gõ mã/tên, ↓/Enter hoặc chọn bằng chuột, thêm đúng dòng. Không đọc/ghi log nội dung clipboard cá nhân. |
| Dock | Hai document có state riêng. Với raw `-` và lần khác với số hợp lệ nhưng chưa commit: Ghi nhớ bố cục → float bằng UI → di chuyển cửa sổ nổi → quay về/redock hoặc Khôi phục bố cục. Ghi HWND/window thực, raw/caret/Gift/session/line quan sát được và không tự commit do float. Lưu/khôi phục thứ tự tab, active tab, trạng thái floating; restore lặp để kiểm Enter chỉ commit một lần. Đóng document khi lookup đang chạy, kiểm callback không cập nhật document đã dispose và document kia còn hoạt động. Phân biệt state cùng phiên với persistence qua restart. |
| DPI | Ghi scale thực. Nếu có hai màn hình scale khác nhau, chuyển cửa sổ chính và floating khi đang edit, rồi kiểm text/caret/focus/hit target, clipping và kích thước. Không có cấu hình đó thì NOT_RUN cho mixed-DPI; không suy từ một màn hình 100%. |

**Giới hạn quan sát phải rõ:** UI thật có thể chứng minh text hiển thị, caret, focus và hành vi từng dòng. Exact VM LineId, cùng object editor, CommitCount hay disposal count chỉ PASS native khi có diagnostics thực sự đọc chúng trên cùng build/phiên. Idle receipt và screenshot không chứng minh các số đếm đó. Nếu chưa quan sát được, ghi subfield `NOT_OBSERVED` và ca kiểm chính xác tương ứng `NOT_RUN`, kèm headless evidence riêng. Có thể thêm diagnostics nhỏ, thụ động trên verification branch rồi review/rerun final SHA nếu cần; không dựng framework trace lớn hoặc lén sửa source đang được gắn hash cũ.

## 7. IME thật và accessibility là các ca riêng

Tách ba loại bằng chứng: (1) headless preedit mô phỏng; (2) gõ Telex đã tạo chữ tiếng Việt hoàn tất, ví dụ `trà`; (3) **native composition đang hoạt động** do IME giữ. Hai loại đầu không chứng minh loại thứ ba.

Ghi tên/version IME, keyboard layout, chế độ gõ và dấu hiệu native composition/candidate window thực. Khi composition còn mở, thử Enter, Tab, Shift+Tab và Escape phù hợp, kiểm IME hoàn tất/hủy đúng, grid không commit hoặc điều hướng sớm, giữ/recover raw và selection theo hành động đã quan sát. Thử horizontal layout và Dock transition trong composition như các ca riêng; không thay chuỗi bằng clipboard hay setter để giả lập. Telex hook chỉ trả chữ hoàn tất thì ghi PASS cho Telex và NOT_RUN cho active composition.

Nếu automation không tạo/quan sát được composition thật, hoàn tất phần còn lại, giữ app đúng field và chỉ nhờ tôi một bước cụ thể: bật IME đã có, bắt đầu composition chưa commit, thao tác phím được chỉ định, rồi trả quyền điều khiển. Không yêu cầu tôi làm lại toàn bộ build/tests. Nếu không có IME phù hợp hoặc bước đó chưa được làm, kết quả là NOT_RUN với lý do và hành động còn thiếu, không phải PASS.

Accessibility chạy trong process mới có nhãn riêng. Quan sát grid/row/active editor, name/automation ID, selection và thông báo validation thực sự exposed; ghi thay đổi row backend sau khi UIA attach. Đừng giả định có đầy đủ Grid/Cell patterns từ selection peer hoặc từ việc lấy được editor. Không trộn số row/cell sau UIA với baseline rowless sạch.

## 8. Nếu candidate còn lỗi: fallback có quyết định rõ

Giữ repro, source/package hash và FAIL gốc trước khi sửa hoặc đổi mode. Sửa nhỏ thuộc phạm vi được phép trên branch mới từ SHA đã kiểm, có test hồi quy và reviewable commit. Không dùng Focus/BeginEdit sau scroll để che lỗi giữ focus.

**Fallback 1 — Nested có chi phí đo được.** Chạy tường minh `--renderer nested`, giữ cùng fixture 10.000 × 40 để so sánh. Đo retained rows/cells/content, thời gian, allocation/memory và hành vi edit/Dock; bổ sung workload dự kiến thực tế nếu đã có yêu cầu. Nêu giới hạn số dòng/cột/document đồng thời và môi trường **đã đo**, cùng chi phí còn lại; không bịa một mức “an toàn”. Chỉ đề nghị ngoại lệ sau khi Owner chấp nhận giới hạn và tradeoff. Kết quả horizontal virtualization ban đầu vẫn FAIL; đổi requirement phải có decision riêng, không sửa lịch sử thành PASS.

**Fallback 2 — thử TreeDataGrid hiện hành, có license áp dụng.** Kiểm tài liệu/package/version/license tại ngày thực hiện. Tài liệu chính thức đã kiểm ngày 2026-12-01 cho biết [TreeDataGrid thuộc Avalonia Pro trở lên và dùng license key](https://docs.avaloniaui.net/controls/data-display/structured-data/treedatagrid); [CellsPresenter có horizontal virtualization](https://docs.avaloniaui.net/api/avalonia/controls/primitives/treedatagridcellspresenter). Đây là căn cứ chọn thử nghiệm, chưa chứng minh ứng dụng đạt yêu cầu. Không suy license của bản cũ cho bản hiện tại, mua gói, dùng key hoặc ghi key vào repo/log khi chưa được cho phép. Thiếu license thì báo chính xác điều cần Owner quyết, vẫn hoàn tất phần phân tích có thể làm.

Khi license được phép dùng, tạo experiment/branch riêng trên cùng 10.000 × 40 và API/edit semantics hiện tại: raw numeric hai culture, LineId/trùng sản phẩm, Gift, Tab/Shift+Tab, commit một lần, cancel, clipboard, active IME, Dock và số đo ngang/dọc. So sánh package/version/source/viewport tương đương; giữ contract/wire boundary. Chỉ đề nghị adoption sau review/decision, không tự thay production editor.

[TableView hiện là read-only và không virtualize columns](https://docs.avaloniaui.net/controls/data-display/structured-data/tableview), nên không giải quyết yêu cầu editor/horizontal ở đây. Không mở rộng thành một custom grid/framework lớn.

AD-01A có thể tiến riêng phần runtime/Dock shell với nội dung document trung tính theo amendment đã được Owner duyệt trong tài liệu. Việc đó không có nghĩa AD-01A đã triển khai hoặc Sales editor đã được chấp nhận. Roadmap là nguồn trạng thái; AD-00C giữ IN_PROGRESS khi qualification/decision còn mở, editor adoption tiếp tục bị gate bởi AD-00C.

## 9. Bàn giao bằng chứng và xác minh HEAD cuối

Giữ log lệnh/exit code, XML, snapshots/receipts, ảnh/video có timestamp, số đo theo phase, package/assembly hashes và notices. Mỗi kết quả ghi source SHA, RID, renderer/culture, OS/DPI/IME, thao tác thật, observed/expected, PASS/FAIL/NOT_RUN, lý do và artifact path. Phân tách rõ tooling/contracts, headless, native launch, native input, active composition, mixed-DPI và UIA. Không yêu cầu upload binary lớn vào git; dùng artifact được phép và ghi hash/retention.

Nếu có fix, tạo branch/commit reviewable; báo diff và lý do. Chạy lại focused regression trong quá trình sửa, rồi full required repository/tooling/contracts/spike gates, publish/notices/identity, native launch cả mode và các native cases bị ảnh hưởng trên **final SHA**. Evidence SHA cũ giữ lịch sử; không chuyển nhãn. Nếu sửa instrumentation/renderer/input/Dock thì rerun các pha chịu ảnh hưởng, gồm baseline sạch. Ghi CI đúng SHA; CI chưa chạy hoặc không truy cập được phải nói rõ. Không tự merge/release.

Ghi `Stop-Transcript` sau khi đã lưu các lệnh và exit code. Cuối cùng, kiểm `git rev-parse HEAD`, trạng thái worktree và PR head metadata một lần nữa. Báo ngắn gọn: PR/SHA đã kiểm và SHA hiện tại, kết quả từng lớp, lỗi còn lại hoặc native cases NOT_RUN, artifact paths/hash, fix branch nếu có, lựa chọn candidate/Nested exception/TreeDataGrid experiment và quyết định Owner cụ thể còn cần. Chỉ đề nghị đóng AD-00C khi đủ bằng chứng/decision theo scope; build xanh riêng lẻ không đủ.
