# Công nghệ, phiên bản và chính sách dependency

## 1. Baseline đã chọn

Baseline dưới đây là quyết định cho các increment tiếp theo theo [OWN-AD-01](../decisions/OWN-AD-01.md), không khẳng định các package đã restore/build trong repository này. Đợt bootstrap chỉ có toolchain config; package manifests và runtime project thuộc AD-00A/AD-01A. Không thay framework/theme vì một demo khác dễ dựng hơn.

| Thành phần | Baseline / trạng thái | Cách dùng |
| --- | --- | --- |
| .NET | Target `net10.0`; SDK `10.0.404` | SDK pin ở [global.json](../../global.json); không đặt target `net48` cho client mới. |
| Avalonia | `12.2.0` | Desktop native UI trên Windows, Linux, macOS. Giữ cùng version cho nhóm package Avalonia tương thích. |
| MVVM | `CommunityToolkit.Mvvm` `8.4.2` | Observable state/commands; business logic và write state machine vẫn ở Core. |
| Theme | Official Fluent, density Compact | Theme baseline. Fluent 2 có ở dòng 12.2 nhưng chưa được chọn. |
| Dock | Dòng `12.2.0`, MVVM | Workspace/document lifecycle; AD-00B khóa danh sách package cụ thể và thử restore/dispose. |
| Grid | `ProDataGrid` `12.2.0`, ứng viên dẫn đầu | Chỉ chốt sau AD-00B; chưa coi là production dependency được qualification. |
| JSON / HTTP | `System.Text.Json`, `HttpClient` | DTO/codec theo field, session isolation và write policy chuyên biệt. |
| Local storage | `Microsoft.Data.Sqlite` | Draft/pending metadata có schema version và migrations; version chính xác chốt ở AD-00A. |
| Unit/headless tests | xUnit v3; `Avalonia.Headless.XUnit` `12.2.0` | Package headless yêu cầu xUnit v3 từ `3.2.2`; pin phiên bản đã thử tương thích trong AD-00A. |
| Packaging/update | Velopack là ứng viên | Chốt theo RID, ký số, upgrade và recovery evidence; không tự bật updater. |

Nguồn phiên bản: [Avalonia 12 breaking changes](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes), [Avalonia.Desktop 12.2.0](https://www.nuget.org/packages/Avalonia.Desktop/12.2.0), [CommunityToolkit.Mvvm 8.4.2](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2), [Headless.XUnit 12.2.0](https://www.nuget.org/packages/Avalonia.Headless.XUnit/12.2.0), [Dock](https://github.com/wieslawsoltes/Dock), [themes](https://docs.avaloniaui.net/docs/styling/themes).

## 2. Grid và lookup: quyết định bằng spike

AD-00B dùng một prototype giới hạn, có thể bỏ đi, để chứng minh editor phù hợp nghiệp vụ. [ProDataGrid](https://www.nuget.org/packages/ProDataGrid/) là ứng viên, không phải lời hứa đã giải quyết IME, virtualization hoặc accessibility. Đọc [release tương ứng](https://github.com/wieslawsoltes/ProDataGrid/releases) và [editing interaction model](https://wieslawsoltes.github.io/ProDataGrid/articles/editing-interaction-model.html) trước khi đóng quyết định.

Spike cần ghi phiên bản package, OS, input method, dữ liệu giả lập, kết quả đo và hạn chế thực tế cho các tình huống:

- Nhập tiếng Việt bằng IME, giữ caret/selection/raw text; số chưa hoàn chỉnh và lỗi validation không làm mất nội dung.
- Điều hướng bằng Tab/Shift+Tab/Enter/Escape; commit/cancel cell và row; focus khi lookup popup mở/đóng.
- Lookup bất đồng bộ với cancellation, debounce và kết quả đến sai thứ tự; giữ đúng product identity khi hiển thị đổi.
- Dán nhiều ô, thêm/xóa/sắp xếp dòng; map lỗi về submitted snapshot và line ID, không theo index màn hình.
- Virtualization, scroll, resize, frozen columns nếu cần; đo trên quy mô chứng từ/corpus thực tế thay vì demo vài dòng.
- Sales có dòng sản phẩm trùng và `Gift`; GoodsReceipt chặn sản phẩm trùng mà không ép chung DTO.
- Dock/undock, đóng/mở lại document, dispose ViewModel, restore layout và DPI/multi-monitor theo khả năng OS được thử.

Kết quả là record pass/fail theo tiêu chí trong [kế hoạch AD-00](../superpowers/plans/2026-12-01-ad-00-foundation.md), cùng quyết định chọn/không chọn và các workaround có giới hạn. Không chữa một spike thất bại bằng việc giấu lỗi trong business code hoặc tuyên bố native support từ headless test.

Vendor TreeDataGrid là phương án dự phòng thương mại, chỉ được chọn sau quyết định license và chi phí. Không có yêu cầu bắt buộc mua control để tiếp tục bootstrap/spike. [Official DataGrid](https://docs.avaloniaui.net/controls/data-display/structured-data/datagrid/) đã deprecated/bugfix-only; TableView chủ yếu phục vụ read-only nên không là mặc định cho editor chứng từ. [TreeDataGrid](https://docs.avaloniaui.net/controls/data-display/structured-data/treedatagrid) cũng cần đánh giá đúng phiên bản/license, không suy từ package cùng tên cũ.

## 3. HTTP, serialization và local persistence

HttpClient là long-lived theo session/origin, có handler và CookieContainer riêng. Không dùng handler pooling chia sẻ cookie; không gắn policy retry mặc định cho mutation. Single-flight refresh và session generation fencing nằm ở Api; Core điều phối kết quả bằng typed ports. Xem [HttpClient guidelines](https://learn.microsoft.com/en-us/dotnet/fundamentals/networking/http/httpclient-guidelines) và [HTTP resilience](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience) để cấu hình có chủ đích, rồi kiểm thử bằng hợp đồng dự án.

System.Text.Json không bật `WriteAsString` toàn cục. Decimal, Int64, Security revisions, nullable và rowversion có wire representation khác nhau theo field. Codec phải chạy corpus nguồn đã pin; không coi DTO CLR hoặc OpenAPI generator là bằng chứng đầy đủ. Chi tiết ở [backend integration](../contracts/backend-integration.md).

SQLite dùng transaction cho draft revision và pending slot, với khóa liên tiến trình theo OS owner/origin. SQLite draft mặc định không được mã hóa; `Password` trong connection string không tự tạo encryption nếu SQLite provider không hỗ trợ. Xem [Microsoft.Data.Sqlite encryption](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/encryption). Không giới thiệu SQLCipher hay một key management stack mới trong bootstrap; nếu cần, tách thành quyết định có migration/backup/recovery rõ ràng.

Platform cung cấp port OS secret storage. Mặc định bearer và refresh CookieContainer ở RAM; không ghi password/cookie vào SQLite. Nếu bổ sung lưu credential lâu dài, chỉ dùng keyring/secret service phù hợp từng OS, được qualification trước khi bật. Keyring không sẵn sàng dẫn tới phiên không persist hoặc yêu cầu đăng nhập lại; không fallback plaintext. OS user access control không cách ly bí mật giữa hai business account chạy dưới cùng OS owner.

## 4. Chính sách pin và nâng phiên bản

AD-00A xác minh restore từ [NuGet.config](../../NuGet.config), exact version, framework compatibility và license của dependency trực tiếp/lây truyền trước khi tạo runtime baseline. Runtime package references dùng version xác định, không wildcard hoặc prerelease tùy tiện. Commit `packages.lock.json`; CI dùng locked restore khi có project và lock file. Không ignore lock files.

Một PR nâng dependency cần ghi lý do, phiên bản trước/sau, changelog có liên quan, thay đổi license và kết quả test cần thiết. Nhóm Avalonia, Dock và grid được kiểm tra cùng nhau; không suy rằng cùng số major là tương thích. Major upgrade hoặc đổi grid/theme đi qua quyết định kiến trúc, không đi kèm âm thầm một feature nghiệp vụ.

Không tuyên bố một phiên bản là “latest” trong baseline dài hạn. Nâng SDK có thể đổi analyzer/build outputs; nâng SQLite có thể đổi native assets. Chỉ mở rộng kiểm thử để giải quyết tác động thực tế hoặc gate đã quy định; không tạo lại toàn bộ acceptance không liên quan cho một sửa tài liệu.

Source import dưới `contracts/backend/**` ở increment sau giữ byte nguyên gốc, có provenance/checksum. Cập nhật backend pin là thay đổi có review: so route/wire/canonical/recovery, cập nhật lock/corpus/test liên quan rồi mới điều chỉnh adapter. Không lấy `main` động lúc build.

## 5. License và phân phối

Public repository không tự quyết định license của source dự án. Không tự thêm LICENSE hoặc tuyên bố quyền phân phối mã của Owner. Trước binary distribution phải có inventory dependency/license và third-party notices phù hợp; giữ bằng chứng license cho đúng package/version, gồm font, icon, native assets và control thương mại.

Các lựa chọn thương mại là tùy chọn có gate: TreeDataGrid, ProPdfViewer và các license PDF cần thiết. Không mua license, nhập license key hoặc chấp nhận một điều khoản trả phí trong công việc tài liệu này. Nếu một candidate không đáp ứng license, ghi rõ blocker của candidate và đánh giá fallback trong phạm vi đã duyệt; không đặt việc mua thành điều kiện ngầm của toàn bộ dự án.

## 6. In và PDF

AD-06 bắt đầu bằng mở PDF qua ứng dụng PDF của OS để giảm phụ thuộc viewer nhúng. Luồng cần kiểm tra Unicode tiếng Việt, font có quyền phân phối, A4/A5, landscape, ngắt trang, lề tối thiểu và máy in thực tế. In/xuất dùng dữ liệu server đã xác nhận; draft preview cần nhãn rõ ràng.

PDF canonical do server tạo là **deliverable backend mới**, không có sẵn chỉ vì đã có receipt API. Quyết định snapshot lịch sử, template/version, font và cách truy xuất phải được chốt ở backend riêng trước khi client hứa in chứng từ lịch sử y hệt bản gốc. Không tự thêm route PDF vào hợp đồng đã pin.

QuestPDF là candidate sau kiểm tra [điều kiện license](https://www.questpdf.com/license/community.html), không mặc định mọi trường hợp được dùng Community miễn phí. [License PDFsharp](https://docs.pdfsharp.net/General/License/License.html), kiểm tra ngày 2026-12-01, ghi AGPL/commercial cho dòng 6.5.0 trở lên và 7.0.0 Preview 2 trở lên; không áp một khẳng định MIT chung cho mọi bản hoặc suy license thư viện từ samples. Kiểm tra đúng nhánh/package/version và giữ URL license trong decision khi chọn dependency; chưa chọn thư viện PDF trong bootstrap.

ProPdfViewer là lựa chọn thương mại. Built-in printing của lựa chọn này hướng đến Windows/macOS; Linux cần custom service phù hợp. Không đưa viewer vào baseline chỉ để giả định đạt parity ba OS. Platform giữ port print/open-file; các adapter và lỗi theo OS không đi vào Core.

## 7. Packaging và qualification ba OS

Build matrix Windows/Linux/macOS bắt đầu từ nền tảng runtime; smoke package và native checks bắt đầu sớm. Self-contained RID artifacts cần ghi architecture/OS, SHA source, package versions và runtime. Chỉ gắn nhãn OS được hỗ trợ sau evidence native cho chính package đó, theo [supported platforms](https://docs.avaloniaui.net/docs/supported-platforms) và [test policy](../testing/test-policy.md).

[Velopack](https://docs.velopack.io/) là candidate cho cài đặt/cập nhật. AD-07A phải thử upgrade, downgrade policy, ký số/notarization khi cần, migration local data và interrupted update. Draft/journal nằm ngoài install directory. Không activate bản mới khi có unresolved write cho đến khi chứng minh nó đọc/giữ nguyên protocol và fence; không “reset state” để làm upgrade chạy qua.

Appium có hướng dẫn Avalonia cho Windows/macOS; [tài liệu chính thức](https://docs.avaloniaui.net/docs/testing/ui-testing-with-appium) không cung cấp một stable Linux desktop driver có thể mặc định dùng chung. Chọn native smoke/manual hoặc automation adapter phù hợp cho Linux và ghi rõ coverage. Compile/headless không thay thế thử IME, printing, keyring và window manager native.

.NET 10 trên Windows cần Visual Studio 2026 từ 18 hoặc VS Code + SDK tương ứng; Visual Studio 2022 giữ vai trò với dự án cũ khi cần. Tham chiếu [hướng dẫn cài .NET trên Windows](https://learn.microsoft.com/en-us/dotnet/core/install/windows); không ép dùng IDE cụ thể để chạy CLI/CI.

## 8. Những lựa chọn để sau

AOT, trimming, aggressive caching, thay grid, framework/theme mới hoặc micro-optimization chỉ được mở khi có số đo và vấn đề rõ ràng tại AD-09. Permission cache phía backend không cấp quyền cache dài hạn ở client. Synthetic data chỉ dùng phát triển/kiểm thử; telemetry, rollout production và secret thật không được suy ra từ việc chọn stack.

Thực thi theo [roadmap](../roadmap/implementation-roadmap.md) và [Codex workflow](../development/codex-workflow.md); tài liệu này không khởi chạy các increment.
