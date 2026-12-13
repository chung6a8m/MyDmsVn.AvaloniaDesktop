# LaptopNative — Dev A và Backend verification từ Client

[Quyết định OWN-AD-04](../decisions/OWN-AD-04.md) · [Kế hoạch AD-DEV-01](../superpowers/plans/2026-12-13-ad-dev-01-laptop-native.md) · [Acceptance](../testing/ad-dev-01-acceptance.md) · [Prompt laptop](prompts/ad-dev-01-laptop-implementation.vi.md).

Router nằm ở [tools/laptop](../../tools/laptop/Invoke-LaptopVerification.ps1). [VPS-DEV-01 PR #80](https://github.com/chung6a8m/MyDmsVn-Vps/pull/80) cung cấp provider. [Roadmap](../roadmap/README.md) ghi trạng thái thực thi.

## 1. Vấn đề và phạm vi

Profile `.pubxml` chỉ có tác dụng khi được chọn. Hướng dẫn publication riêng chưa chọn môi trường cho bước chuẩn bị Backend từ repo Client. Các live probe còn dẫn đến CI container bootstrap; OpenAPI harness lại là build SQL-free. Vì vậy bổ sung một workflow có task và phạm vi rõ, cùng guard và evidence cho lệnh thật.

PR #22 / AD-11 là hồ sơ lịch sử theo môi trường đã ghi, không được sửa thành LaptopNative. Không suy việc thiếu `PublishProfile` ở lệnh build là lỗi publication; quy tắc này chỉ bắt buộc profile ở thao tác publish tương ứng.

## 2. Ma trận lệnh và prerequisite

| Tác vụ trên laptop | Publish profile / restore | Backend / SQL |
| --- | --- | --- |
| Docs, unit, contract, headless, build Client | Lệnh hiện hữu; không inject profile/RID vào solution hoặc libraries | Không cần sibling checkout hoặc SQL |
| Publish runtime/spike Release | Restore graph hiện hữu **không** truyền RID/profile; publish chọn LaptopWinX64, Release, win-x64, false | Không cần SQL; runtime native yêu cầu shared runtime phù hợp |
| Capture OpenAPI từ pin | Giữ locked restore/build của `tools/capture-pinned-openapi.py`; không profile publish | Cần source pin; composition harness SQL-free, không phải Host live-SQL |
| Publish ASP.NET Host phục vụ live test | **Cả restore và publish** chọn LaptopWinX64 và các property của Host; dùng lock graph Backend riêng | Cần đúng source pin, SDK tại Host; publish không cần SQL |
| Live HTTPS/SQL hoặc Dev Start/Resume | Dùng Host publication đã xác minh; chỉ publish lại khi nguồn/cấu hình thay đổi | Cần SQL native/certificate/fixture hợp lệ, không fallback |
| CI / candidate self-contained | Default và matrix hiện hữu | Môi trường CI hiện hữu; evidence riêng |

Không chạy Docker/Compose/WSL/Testcontainers để kiểm tra máy hay chữa lỗi. Không tự cài/start một instance SQL khác. `CiDefault` là mô tả môi trường CI hiện hữu, không phải tham số để tắt guard của wrapper laptop.

### Restore không giống nhau giữa hai repo

Client giữ [lệnh LaptopWinX64](laptop-release.md): restore app với `--locked-mode -p:SelfContained=false --configfile NuGet.config`, **không** `-r` hoặc `PublishProfile`; publish app với profile/RID/Release/FDD. Không làm hẹp plural-RID lock graph hoặc truyền các property này xuống mọi project.

Backend Host có `packages.laptop-win-x64.lock.json` riêng do profile chọn. CWD của dotnet phải chọn `global.json` ở Host, không nhầm SDK root legacy. Restore/publish cùng `Configuration=Release`, `RuntimeIdentifier=win-x64`, `SelfContained=false`, `PublishProfile=LaptopWinX64`, `Vps04Server=true`, `Vps06bMediator=true`. Không tái dùng `obj/project.assets.json` sau restore Default cho publish `--no-restore` LaptopWinX64. Tham khảo [runbook Backend](https://github.com/chung6a8m/MyDmsVn-Vps/blob/docs/vps-dev-01-laptop-native/docs/development/laptop-native.md); link branch là nơi đọc thiết kế, không là identity đầu vào thực thi.

## 3. Source pin và tooling provider

`backend-contract.lock.json` vẫn quyết định product pin; candidate SHA chỉ được chọn trong tác vụ nâng pin có phạm vi đã duyệt. Native provider Live/Host nhận checkout Git sạch ở đúng full SHA; archive đã giải nén không đủ hợp đồng này. Task OpenApi nhận checkout/Git object store hợp lệ qua `-BackendSourcePath`, chuyển sang `--backend-git` của capture tool và để tool tạo/đối chiếu archive/tree/receipt nội bộ như hiện hữu. Giữ bytes nguồn, profile, migrations và lockfiles của pin; không copy file mới từ tools checkout vào pin để làm nó chạy được.

Backend provider có thể mới hơn pin, nên ghi riêng:

| Identity | Cách sử dụng |
| --- | --- |
| `clientSourceSha` | Source Client/probes đang kiểm chứng; kèm tree state |
| `backendSourceSha` / tree | Host, migrator, SQL scripts và product dependencies của pin/candidate |
| `toolsSha` | Commit chính xác của Backend workflow provider; kèm source path đã kiểm tra và fixture/seed version |
| Artifact hashes | Bind publication, migrator, fixture receipt và live run với các source trên |

Tool provider chạy từ checkout riêng ngoài product source. Nó phải nhận `-SourcePath` và kiểm tra build inputs/artifact provenance thật. Chỉ ghi `backendSourceSha` vào JSON trong khi migrator lấy từ tools checkout là sai. Backend bootstrap hiện link source/SQL từ checkout của nó; không gọi phiên bản mới rồi coi đó là pin cũ.

Trước invocation, kiểm tra compatibility của tools SHA với profile, schema target, scenario và product source. Pin không có profile/schema/API cần thiết thì gate liên quan `BLOCKED`; không tự nâng pin hoặc sửa frozen corpus. Source/capture receipt hiện hữu giữ format; thêm evidence LaptopNative riêng.

## 4. SQL native và vòng đời dữ liệu

Dùng config private ngoài Git để chọn instance đang cài trên laptop. SQL Server 2017 Developer là expectation ban đầu, không phải kết quả đo. Preflight đọc server/database identity, engine version/edition, compatibility, schema/fingerprint và quyền đúng với scenario. Dùng Verified TLS mặc định cho SQL và xác thực chứng chỉ cho HTTPS. Ngoại lệ SQL `EncryptedLoopback` chỉ áp dụng fixture Integration mới đã được Owner cho phép ở phần lệnh bên dưới.

Ví dụ oracle trong các probe dùng biến thể **sqlcmd ODBC** có hỗ trợ `-N`, endpoint TCP/port và database lấy đúng từ fixture đã xác minh. Xác định binary/version trước khi dùng; không chuyển cú pháp mù sang sqlcmd Go hoặc dùng lệnh tạo/start SQL của công cụ. `-N` yêu cầu encryption với certificate validation khi không có `-C`; giữ password trong cơ chế secret đã bảo vệ, không `-P` hoặc log connection string. Nếu phiên bản công cụ cần cú pháp khác, provider chọn cú pháp tương thích đã kiểm tra hoặc trả BLOCKED, không hạ TLS. [Microsoft: sqlcmd variants và encryption options](https://learn.microsoft.com/en-us/sql/tools/sqlcmd/sqlcmd-utility?view=sql-server-ver17).

| Purpose | Lifecycle |
| --- | --- |
| `Development` | Database Dev bền vững; initialize riêng, upgrade riêng theo admission. Start/Resume bảo toàn dữ liệu và deployment identity |
| `Integration` | Database tổng hợp mới theo run/suite, tên/ownership receipt/SQL identity được đối chiếu; không dùng Dev/B. Chỉ provider đã được triển khai mới được tạo/seed/cleanup |
| Owner B | Database trial độc lập, chỉ theo yêu cầu riêng; không được chọn ngầm bởi task A |

Runtime principal, migration/provisioning principal và oracle SELECT-only có quyền riêng theo Backend runbook. Grant SQL Server 2022 không mặc nhiên hợp lệ trên SQL Server 2017; provider cần nhánh kiểm tra có evidence cho engine thật. Không dùng sysadmin hoặc principal migration để chạy Host.

VPS-DEV-01 phải cung cấp catalog native fixture: `schema13-live`, `schema18-catalog`, `schema23-security`, cùng actors, feature flags, seed version và oracle grants theo probe. Schema13/18/23 không được gộp thành một fixture schema23 cho mọi test. `development-schema23` của provider chỉ phục vụ Dev bền vững, không thay thế các Integration profiles. Migration và seed phải dùng đường Backend hỗ trợ, không suy chain từ các CI scripts. Fault helpers hoặc ca chưa có native adapter ghi `NOT_RUN` với dependency cụ thể.

`provision-isolated-ci` giữ admission CI/container hiện hữu. Không giả `CI`, `GITHUB_ACTIONS`, `GITHUB_WORKSPACE`, `VPS04A_CI_EPHEMERAL_SQL` hoặc sửa temporary copy của bootstrap để chạy native. Thiếu native preparation là dependency phải giải quyết trong VPS-DEV-01.

Stop chỉ dừng Host có PID, start time, artifact identity và ownership receipt khớp. Không dừng SQL service, kill theo tên chung hay tự xóa DB/draft/pending. Resume tái dùng DB, origin và state hợp lệ; không tự seed/migrate. Dữ liệu state/test artifact phải nằm trong path sở hữu riêng; cleanup không vượt path/DB đã ghi receipt.

## 5. Lệnh LaptopNative

Tất cả entry point mới có `-ExecutionMode LaptopNative` bắt buộc. Không suy mode từ OS, hostname hoặc cờ CI.

| Entry point | Input / trách nhiệm |
| --- | --- |
| `tools/laptop/Publish-LaptopClient.ps1` | `-Project Runtime\|Spike`, `-OutputPath`, `-ExecutionMode`; chọn profile, restore graph đúng, output mới, effective MSBuild properties/import proof, FDD checks/notices |
| `tools/laptop/Invoke-LaptopVerification.ps1` | `-Task Build\|Publish\|OpenApi\|Live`, `-ExecutionMode`; project/scenario allowlist, chạy prerequisite theo task và ghi sidecar |
| OpenApi task | Thêm `-BackendSourcePath` là checkout/Git object store, chuyển sang `--backend-git`; đọc pin/candidate đã khóa, capture tool tự tạo archive đã xác minh; không yêu cầu SQL/native fixture |
| Live task | Thêm `-BackendSourcePath`, `-BackendToolsPath`, `-BackendToolsSha`, `-ConfigPath`, `-Scenario`; xác minh source/tool identities rồi gọi provider Backend |
| Backend calls | `scripts/dev/Test-LaptopEnvironment.ps1`, `Publish-LaptopHost.ps1`, `Initialize-LaptopDatabase.ps1`, `Start-LaptopBackend.ps1`, `Stop-LaptopBackend.ps1`; nhận `-SourcePath/-SourceSha/-ToolsSha`, config/output theo contract VPS-DEV-01 |

Backend preflight có `-Scope Build|Integration`; config SQL chỉ bắt buộc cho Integration. Initialize là thao tác tường minh với `-Purpose Development|Integration`, `-SchemaTarget 13|18|23`, `-FixtureProfile` và `-Action Inspect|Create|Migrate|Seed|Verify` theo provider. Mutation là bước tường minh, Start không tự gọi Initialize. Config fields/secret-file handling do [Backend spec](https://github.com/chung6a8m/MyDmsVn-Vps/blob/docs/vps-dev-01-laptop-native/docs/development/laptop-native.md) sở hữu; Client chuyển path đã kiểm tra, không in/copy connection strings.

Chạy từ Client repo bằng PowerShell. Tác vụ gọi provider cần PowerShell 7 (`pwsh.exe`). Mỗi lệnh yêu cầu output mới. Build dùng được với working tree đang phát triển. Khi capture hoặc publish, runner yêu cầu checkout Client sạch để bind evidence theo SHA.

```powershell
$entry = './tools/laptop/Invoke-LaptopVerification.ps1'
& $entry -ExecutionMode LaptopNative -Task Build -OutputPath artifacts/laptop/build-01
& ./tools/laptop/Publish-LaptopClient.ps1 -ExecutionMode LaptopNative -Project Runtime `
    -OutputPath artifacts/laptop/runtime-01 -NativeSmoke
& $entry -ExecutionMode LaptopNative -Task OpenApi `
    -BackendSourcePath $backendGit -OutputPath artifacts/laptop/openapi-01

$backend = @{
    BackendSourcePath = $exactProductCheckout
    BackendToolsPath = $exactProviderCheckout
    BackendToolsSha = '2f7dcb5519c3eea231dc6d703a6630a061e51b96'
}
& $entry -ExecutionMode LaptopNative -Task Publish -Project Host @backend `
    -OutputPath artifacts/laptop/host-01
```

`$backendGit` có thể là Git object store chứa pin. Host cần checkout sạch ở pin `2f7dcb5519c3eea231dc6d703a6630a061e51b96` và checkout provider sạch riêng. Publish Host chạy Build preflight và ghi receipt dưới `host-publication/`. Có thể bỏ `-NativeSmoke` để chỉ publish Runtime, hoặc chọn Spike để publish spike. Spike chưa có smoke tự động trong wrapper.

`-Task Live -Scenario SalesDraft -PrepareFixture -ConfigPath <private-json>` chọn duy nhất smoke của provider trên Integration `schema13-live`, với các tham số Backend như trên. `-PrepareFixture` cho phép provider gọi tường minh Create, Migrate, Seed và Verify trên database synthetic mới. Provider điều phối HTTPS, draft trên server, SELECT-only oracle và Stop/Start/Stop. Giữ config riêng ngoài checkout. Router giữ file config ở chế độ chỉ đọc cho đến khi provider kết thúc. Verified SQL TLS là mặc định. Owner cho phép ngoại lệ `EncryptedLoopback` theo OWN-VPS-15 cho fixture Integration mới ở đây. Dùng `-AllowEncryptedLoopback` cùng `sqlTlsMode=EncryptedLoopback`. Provider đối chiếu transport và cổng TCP loopback của mọi kết nối. Smoke này chưa kiểm draft/pending cục bộ của Client, schema18/23 hoặc CI-only fault scenarios.

Pin hiện hành có capability Windows Native audit. [Đối chiếu pin và trạng thái live](../evidence/ad-dev-01/pin-parity.md). Provider build preflight và Host publication có thể chạy độc lập với live SQL.

### Guard cần có hiệu lực thật

Runner kiểm tra mode, task, target và command arguments trước spawn. Client và Backend source mới bổ sung guard project-scoped nạp độc lập với `.pubxml` cho publication được đánh dấu `ExecutionMode=LaptopNative`, để omission của `PublishProfile` cũng bị từ chối. Pin Backend cũ chưa có import guard được bảo vệ bằng preflight/effective-property/command guard của wrapper bắt buộc; không copy target vào pin hoặc tự nâng pin để có guard. Evidence ghi rõ lớp guard thực áp dụng, không coi direct publish của pin cũ đã được bảo vệ. Guard chỉ áp dụng cho publish executable tương ứng; build/test, libraries, OpenAPI harness và CI không bị ép profile.

Không chỉ grep script hoặc ghi nhãn profile vào receipt. Kiểm tra MSBuild evaluation với property set thật: configuration, RID, self-contained, selected/imported profile path/hash và lockfile; đối chiếu artifact FDD và required/actual runtime. Không ghi secret vào binlog/public report. Không mở rộng Client-only output validator cho ASP.NET Host bằng cách bỏ kiểm framework; Backend sở hữu validator Host.

## 6. Evidence và giới hạn kết luận

Tạo sidecar `laptop-verification.json` (`schemaVersion=1`, `executionMode=LaptopNative`) bên cạnh evidence của tool hiện hữu. Không thêm fields tùy ý vào strict capture/import receipts. Record tối thiểu:

- Run ID/time, task/scenario, client/source/tool SHAs, tree state và source/lock/artifact hashes.
- Commands/cwd/exit codes router trực tiếp quan sát sau lọc secret; bước nội bộ đọc từ receipt của provider và capture tool khi có. Effective publication properties/import proof nếu có publish. Task build/harness ghi publication `notApplicable`, không giả `LaptopWinX64`.
- SQL expected/actual identity, engine/schema/fixture profile và principal role sau lọc, chỉ khi có SQL; thiếu prerequisite ghi rõ trước khi mutation.
- Required và actual runtime, native/SQL scenario counts; `PASS`, `FAIL`, `BLOCKED`, `NOT_RUN` theo thực tế. Không dùng 0 tests làm PASS.
- Lệnh con trong phạm vi runner và bằng chứng negative tests không gọi container/WSL. Đây là claim có phạm vi quan sát, không chứng nhận mọi tiến trình trên laptop đều chưa dùng Docker.

`LOCAL VERIFIED` chỉ dành cho scenario chạy thật trên Windows laptop. CI Default, SQL Server 2022, Linux/macOS và historical AD-11 evidence giữ phạm vi riêng. Kiểm chứng theo impact: một smoke có liên quan cùng ca guard âm và lifecycle là đủ cho phạm vi tooling được chứng minh; không bắt replay mọi business suite nếu không bị ảnh hưởng. B mặc định `NOT_REQUESTED`.
