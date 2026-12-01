# Build, đóng gói và release

## Baseline hiện tại

AD-00A có corpus và harness contract độc lập. AD-00B có [spike và hướng dẫn chạy](../../spikes/ad-00b/README.md) cùng [workflow publish theo RID](../../.github/workflows/ad-00b-spike.yml). Các lệnh build và phát hành ứng dụng sản phẩm thuộc các increment sau.

Workflow `AD-00A contracts` chạy từ repository root. Cần Python 3.11+, Git và .NET SDK 10.0.404. Tạo thư mục `artifacts/tests` trước khi chạy xUnit.

```sh
python tools/verify_repository.py
python -m unittest discover -s tests/tooling -v
python tools/import-backend-contract.py --verify --lock backend-contract.lock.json --output contracts/backend
python tools/verify-route-inventory.py --source contracts/backend/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs --expected-count 57 --inventory contracts/captures/routes/native-route-inventory.json --lock backend-contract.lock.json
dotnet restore tests/MyDmsVn.Client.Contracts.Tests --locked-mode --configfile NuGet.config
dotnet run --no-restore --project tests/MyDmsVn.Client.Contracts.Tests -c Release -- -xml artifacts/tests/contracts.xml
python tools/verify-test-results.py artifacts/tests/contracts.xml --require-nonzero --allow-skipped 0
git diff --check
```

Lockfile của harness ghi version và content hash cho 16 package. Theo license expression của các gói đã restore, chín gói xUnit dùng Apache-2.0, bảy gói Microsoft dùng MIT. Các gói này phục vụ project test.

Xem [chính sách kiểm thử](../testing/test-policy.md) và [ma trận nghiệm thu](../testing/acceptance-matrix.md). A bao gồm binary artifacts khi scope triển khai đã có runtime; B chạy thử theo yêu cầu. Không có gate laptop định kỳ, người thứ hai bắt buộc hoặc yêu cầu triển khai khách hàng tự động.

## Toolchain được duyệt

| Hạng mục | Baseline | Cách áp dụng |
| --- | --- | --- |
| Target framework | `net10.0` | Giữ đồng nhất các project; không kéo net48 desktop library vào runtime |
| SDK | `10.0.404` | `global.json` ở root là nguồn chọn SDK; CI đọc cùng file |
| IDE | VS 2026 >= 18.0 hoặc VS Code + SDK | VS 2022 dùng cho project cũ, không là baseline IDE của .NET 10 |
| UI | Avalonia `12.2.0`, Fluent Compact chính thức | Fluent 2 chưa là theme baseline; không thêm UI framework khác |
| MVVM / docking | CommunityToolkit.Mvvm `8.4.2`, Dock `12.2.0` | Lifecycle/document state phải được kiểm thử |
| Grid | ProDataGrid `12.2.0-mydmsvn.2` candidate, project trong spike | [Qualification AD-00C](../evidence/ad-00c/README.md); vendor TreeDataGrid chỉ sau quyết định license |
| Tests | xUnit v3, Avalonia.Headless.XUnit `12.2.0` | Pin runner và xUnit v3 tương thích, tối thiểu dependency core `3.2.2` |
| Local draft | Microsoft.Data.Sqlite, version pin khi triển khai | Không mặc định encrypted; pending identity riêng với draft body |

Kiểm tra SDK được chọn từ repository root bằng các lệnh chỉ đọc sau; chúng không chứng minh ứng dụng build được:

```sh
dotnet --info
dotnet --version
git status --short
```

Thiếu SDK thì cài đúng version qua phương thức phù hợp môi trường được phép; không tự sửa pin để dùng SDK tình cờ có sẵn. Thay pin là thay đổi được review cùng restore, compatibility và evidence. Microsoft ghi nhận [VS 2026 18.0+ cho .NET 10](https://learn.microsoft.com/en-us/dotnet/core/install/windows).

## Restore và dependency reproducibility

AD-00A/01A tạo project khi đến scope; giữ 5 ranh giới: Desktop, Client.Core, Client.Api, Client.LocalStorage và Client.Platform. Không dựng sibling backend checkout, reference Server assembly hoặc yêu cầu SQL Server client để build desktop.

Pin package version; commit `packages.lock.json` được sinh từ restore thật. CI dùng locked restore sau khi lock tồn tại. Không gitignore lockfiles hoặc dùng wildcard version. `NuGet.config` chỉ chứa source/config công khai; credentials thuộc secret store của môi trường chạy.

Metadata backend gồm commit và hash file trong `backend-contract.lock.json`. Frozen `contracts/backend/**` giữ nguyên bytes; không BOM/CRLF-reformat corpus. Client đọc từ fixture được duyệt, không tải latest contract khi khởi động hoặc build.

Các đường dẫn ứng dụng và solution dưới đây là đề xuất cho runtime.

## Lệnh tương lai: chỉ chạy sau khi có project

Các ví dụ sau không phải hướng dẫn chạy thành công ở baseline tài liệu. AD-01A phải xác nhận đường dẫn, runner, lock và ghi lệnh thực tế trong evidence:

```sh
# FUTURE: project và packages.lock.json phải đã tồn tại.
dotnet restore src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj --locked-mode
dotnet build src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj -c Release --no-restore

# FUTURE: ví dụ VSTest với xUnit v3 adapter; project/runner phải đã tồn tại.
dotnet restore tests/MyDmsVn.Client.Core.Tests/MyDmsVn.Client.Core.Tests.csproj --locked-mode
dotnet test tests/MyDmsVn.Client.Core.Tests/MyDmsVn.Client.Core.Tests.csproj -c Release --no-restore
```

Command thành công chỉ là một phần evidence: kiểm tra discovery không rỗng, test được chọn có chạy, actual skips và report theo runner. Không copy tùy chọn report của VSTest sang Microsoft.Testing.Platform mà chưa xác minh.

Local loop thường xuyên: restore khi dependency thay đổi, build project bị ảnh hưởng, focused tests và chạy ứng dụng trên OS đang phát triển. Không publish mọi RID sau mỗi sửa code. Chạy full matrix khi cần kiểm chứng ranh giới platform/package hoặc tạo candidate artifact.

## Ma trận build và native tối thiểu

| OS candidate | RID đầu tiên | Build/package | Kiểm chứng native riêng |
| --- | --- | --- | --- |
| Windows x64 | `win-x64` | Restore/build/test và self-contained publish | Launch, keyring, IME, DPI/focus/dock, file dialogs, print; install/signing khi có installer |
| Linux x64 glibc | `linux-x64` | Restore/build/test, dependencies và self-contained publish | Distro/session thực, fonts/keyring, X11; XWayland/native Wayland phải ghi riêng và chỉ claim khi chạy |
| macOS Apple Silicon | `osx-arm64` | Restore/build/test và `.app` packaging phù hợp | arm64 native launch, keychain, IME/menu/focus, scaling, file/print dialogs; signing/notarization theo scope |

Đưa cả ba RID vào kế hoạch CI từ đầu; không có runner thì nêu thiếu hụt và giữ gate tương ứng chưa đạt. Cross-publish không chứng minh target OS hoạt động. Native checks bắt đầu AD-00B/01A/01B; AD-07B tổng hợp, không đợi cuối dự án mới tìm lỗi platform.

Ghi OS version/build, SDK, architecture, native libraries, desktop backend và physical/VM trong record. Không suy support Windows ARM64, macOS x64 hoặc Linux musl từ ba RID trên. [Avalonia platform support](https://docs.avaloniaui.net/docs/supported-platforms) là đầu vào chọn môi trường, không chứng nhận app.

## Packaging sớm và pipeline tương lai

AD-01A tạo launchable artifact sớm theo từng RID để kiểm chứng native dependencies, fonts, paths và mở app ngoài checkout. AD-01B thêm restore workspace; AD-02B thêm persistence/recovery. Packaging smoke giai đoạn đầu có thể là thư mục/zip self-contained, chưa cần tự động cập nhật.

Ví dụ publish **tương lai**, chỉ sau khi có project, restore graph và runtime assets đúng RID:

```sh
# FUTURE: ví dụ một RID; chạy trên job/máy phù hợp khi cần artifact.
dotnet restore src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj -r win-x64 --locked-mode -p:SelfContained=true -p:PublishTrimmed=false -p:PublishAot=false
dotnet publish src/MyDmsVn.AvaloniaDesktop/MyDmsVn.AvaloniaDesktop.csproj -c Release -r win-x64 --self-contained true --no-restore -p:PublishTrimmed=false -p:PublishAot=false -o artifacts/publish/win-x64
```

Không bật trimming/AOT ở baseline. AD-09 mới đánh giá bằng đo thực tế và regression contract/native/package. Cấu hình self-contained phải được kiểm tra trên máy không dựa vào runtime dev đã cài sẵn; manifest ghi rõ runtime thực trong artifact.

| Gate tương lai | Khi bắt đầu | Nội dung |
| --- | --- | --- |
| Docs/config | Bootstrap hiện tại | Chỉ các kiểm tra validator thật sự thực hiện |
| Restore/build/unit/contract | AD-00A/01A khi project tồn tại | Locked restore, dependency boundary, non-empty discovery và report |
| Headless | AD-00B spike / AD-01A runtime | UI fixture và scenario ảnh hưởng; không đính nhãn native |
| HTTPS + SQL integration | AD-02A/02B trở đi | Backend artifact được pin, synthetic fixture, fault/recovery theo scope |
| Package smoke và native | Từ AD-01A, input spike có thể sớm hơn | Exact RID artifact, launch ngoài checkout, checklist/automation thực |
| Upgrade/distribution | AD-07A | Schema/protocol compatibility, install, signatures và notices |

Workflow headless, integration và native có tên/report tách biệt để review thấy phần đã chạy. Platform job không được skip âm thầm rồi quảng bá support. Có thể chạy gate tốn tài nguyên theo path/scope hoặc yêu cầu release; phải nêu điều kiện kích hoạt và phần chưa kiểm chứng.

## Disk budget và giữ artifact

Trước matrix publish, đo dung lượng trống và các đỉnh restore/build/publish/archive từ lần chạy tương đương. Budget cần chứa output đang build, bản trước phục vụ upgrade và khoảng dự phòng theo số liệu; ghi `chưa đo` khi chưa có baseline. Không bịa một con số disk tối thiểu bảo đảm mọi máy.

- Giữ NuGet cache dùng lại được; chọn một RID trong local loop. Matrix CI có thể tách job theo OS/RID và cache khóa theo SDK/lockfiles.
- Tránh publish lặp vào nhiều thư mục không version. Dùng `artifacts/<commit>/<rid>/` hoặc cấu trúc tương đương có nguồn gốc rõ.
- Chỉ dọn `bin/`, `obj/`, artifacts/test outputs đã xác định không cần; không xóa draft, pending journal, keyring, source, lockfiles hoặc artifact đang được viện dẫn.
- Thiếu đĩa thì dừng publish có giải thích, giữ evidence và nguồn có thể tái tạo; không dọn global cache hoặc dữ liệu người dùng một cách âm thầm.
- CI phải đặt retention rõ ràng. PR artifacts ngắn hạn theo cấu hình repository; release/candidate được dùng để B hoặc đối chiếu upgrade cần được giữ cùng hash/evidence đến khi có quyết định thay thế.
- Trước artifact hết hạn, chuyển evidence đang được trích dẫn sang nơi bền vững được phép. Link tới artifact đã bị xóa không đủ để đóng scenario.

Không upload mọi `bin/obj` hoặc cache vào release. Package chỉ chứa runtime cần thiết, assets/notices và manifest; log test đã redaction là artifact riêng. Không đóng gói dữ liệu synthetic seed như dữ liệu vận hành hoặc bundling database/token/certificate riêng tư.

## Version, manifest và phát hành

Mỗi candidate cần version, full client SHA, RID, SHA256, SDK/runtime, package lock hash và backend contract pin. Ghi backend artifact đã integration-test, scope OS/session đã chạy, known limits và đường dẫn evidence.

Tạo artifact và kiểm tra trước khi thao tác phát hành được yêu cầu. Publication chỉ trong phạm vi ủy quyền của task; bootstrap này không phát hành app, mua license, thay backend hoặc bật feature server. Public repository không tự quyết định license của mã nguồn dự án.

Trước phân phối, lập inventory direct/transitive dependencies, native binaries, fonts/icons và third-party notices từ version thật. Ghi license cùng URL/commit/package hash, nghĩa vụ phân phối và quyết định sử dụng. Thiếu quyết định thì giữ candidate nội bộ đúng phạm vi, không ghi “mọi thư viện đều MIT”.

Hướng dẫn C/D phải nói cách tải đúng RID, kiểm checksum, cài/mở app, cấu hình HTTPS origin, vị trí dữ liệu, backup và xử lý PendingUnknown. Không đưa secrets vào README, command history hoặc release manifest. B chỉ chạy các scenario được yêu cầu trên artifact đã chỉ định, chưa yêu cầu là `NOT_REQUESTED`.

## Upgrade, rollback và updater

Draft, pending metadata, settings và layout nằm ngoài install directory và có schema/version riêng. Installer/uninstaller không tự xóa dữ liệu người dùng. Backup phải giữ tính nhất quán SQLite; không tùy ý copy một file đang có WAL hoạt động rồi coi đó là snapshot hợp lệ.

AD-02B chuẩn bị fixture schema/protocol; AD-07A thử upgrade trên snapshot phiên bản cũ có raw text, draft, layout và unresolved pending. Kiểm tra migration thành công, thất bại, process kill, thiếu đĩa, downgrade được hỗ trợ hoặc bị chặn có giải thích. Giữ bản gốc để phục hồi; không mở write khi không đọc được metadata cũ.

Snapshot phải ghi version tạo, source SHA, schema, pending protocol và hash; dùng synthetic dữ liệu. Không chạy migration destructive trên snapshot gốc. Giữ pending readback protocol cũ xuyên upgrade và xác nhận exact identity vẫn được giải quyết đúng trước khi dọn compatibility code.

Velopack là candidate tùy chọn ở AD-07A, chưa là dependency hoặc cam kết auto-update. Nếu chọn, pin version/tool, kiểm license, OS packaging/signing và thử upgrade artifact thật. [Tài liệu Velopack](https://docs.velopack.io/) mô tả packaging/update; tính an toàn với pending của dự án phải do test dự án chứng minh.

Không activation/restart bằng updater khi có unresolved write cho đến khi compatibility với protocol/storage đã được chứng minh và có đường xử lý an toàn. Tải package không được dẫn tới auto resend. Nếu chưa chứng minh, giữ update ở trạng thái chờ, bảo toàn draft/pending và cho người dùng xử lý recovery.

## In, PDF và license candidate

AD-06 bắt đầu bằng tạo/mở PDF qua viewer OS phù hợp. Canonical PDF do server sinh là deliverable backend **mới**, chưa có trong baseline; cần contract và quyết định riêng trước khi desktop dựa vào nó. Quyền in lại historical snapshot và nguồn dữ liệu của bản in cần chốt rõ, không render lại dữ liệu hiện tại rồi gọi đó là chứng từ lịch sử.

| Candidate | Việc phải chốt trước khi chọn |
| --- | --- |
| QuestPDF | Pin release, kiểm điều kiện license của đúng release và chủ thể sử dụng; không mặc định Community miễn phí |
| PDFsharp/MigraDoc | Pin package/commit và đọc LICENSE tại pin; tài liệu chính thức ngày 2026-12-01 ghi AGPL/commercial cho dòng 6.5.0+ và 7.0.0 Preview 2+, không suy mọi version là MIT |
| ProPdfViewer / Avalonia PdfViewer | [Pro/Enterprise license](https://docs.avaloniaui.net/controls/data-display/pdfviewer/) và version; [native print Windows/macOS, Linux cần service riêng](https://docs.avaloniaui.net/controls/data-display/pdfviewer/printing-and-sharing) được kiểm chứng |
| OS PDF viewer | Viewer/runtime availability, đường dẫn file, lifetime/temp cleanup và thao tác mở/in trên OS thật |

Nguồn license: [QuestPDF Community terms](https://www.questpdf.com/license/community.html), [PDFsharp license theo dòng phiên bản](https://docs.pdfsharp.net/General/License/License.html) và [LICENSE nguồn để tra cứu](https://github.com/empira/PDFsharp/blob/master/LICENSE). Link hiện hành dùng để tìm candidate, không thay license record bất biến của version sẽ phân phối.

PDF QA phải kiểm font tiếng Việt/embedding license, Unicode, số dài, dữ liệu nhiều trang, A4/A5, portrait/landscape, minimum margins và page breaks. Native print QA ghi printer/driver/OS và giấy thật; PDF byte tồn tại hoặc viewer screenshot không chứng minh driver in đúng.

## Điều kiện báo hoàn thành

Kết luận build chỉ áp dụng source/config được chạy; kết luận package áp dụng artifact/RID đã kiểm; kết luận OS/thiết bị áp dụng môi trường native đã ghi. Test evidence phải có actual discovery/skips, không empty suite. Giới hạn còn lại phải xuất hiện trong release notes và roadmap, không bị giấu bởi một badge CI xanh.

Bootstrap tài liệu chỉ được báo hoàn thành theo validator tài liệu và kiểm tra repository. Việc chưa có runtime ở thời điểm này là scope chủ động; không ghi AD-00A/01A hay các scenario runtime thành PASS vì tài liệu đã sẵn sàng.
