# Dependency và giấy phép của spike AD-00B

Inventory lịch sử tại merge PR #2 (`67a1fd6f07914829e5640ad792877e090ed402f9`), trước khi spike chuyển sang project-backed grid. [Inventory hiện hành AD-00C](../ad-00c/README.md).

Đã đối chiếu 58 cặp package/version của hai lockfile với `contentHash` trong `.nupkg.metadata` sau restore. Bảng dùng `<license>` trong nuspec đọc trực tiếp từ nupkg và liệt kê các file license/notice ở thư mục gốc của từng archive. Có 48 khai báo MIT, 9 Apache-2.0 và 1 gói dùng license file. Hai lockfile lưu content hash đầy đủ cho từng package và các nhóm RID.

| Lockfile | SHA-256 của file |
| --- | --- |
| [App](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/blob/67a1fd6f07914829e5640ad792877e090ed402f9/spikes/ad-00b/GridLookupDock.Spike/packages.lock.json) | `89656793213d5376d91737c7c5776550fb231fb732b3af70caaa80f079fb40fa` |
| [Tests](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/blob/67a1fd6f07914829e5640ad792877e090ed402f9/spikes/ad-00b/GridLookupDock.Spike.Tests/packages.lock.json) | `1c7415e736ba8ddb298fbb13abe7c46379485700d683aa06860b06ce962bb683` |

## Phạm vi sử dụng

- ProDataGrid, hai FormulaEngine và Dock ở bản 12.2.0 khai báo MIT. Spike đánh giá kỹ thuật trong AD-00B. Khi phân phối thành phần MIT phải giữ copyright và permission notice đi kèm. [MIT](https://licenses.nuget.org/MIT)
- Các gói xUnit khai báo Apache-2.0 và phục vụ chạy test. Khi phân phối lại chúng cần kèm license, giữ các notice áp dụng và nêu thay đổi nếu sửa mã. [Apache-2.0](https://licenses.nuget.org/Apache-2.0)
- `Avalonia.Angle.Windows.Natives` khai báo file `LICENSE` có SHA-256 `54aff7276217df9f6b5181613999d208c9e40d2b1d51bf55217837e6871a4a63`. File chứa điều khoản BSD ba mệnh đề của ANGLE. Phân phối binary phải kèm copyright, điều kiện và disclaimer. Việc dùng tên chủ thể/contributor để chứng thực sản phẩm cần sự cho phép theo điều khoản. [License trong gói](https://www.nuget.org/packages/Avalonia.Angle.Windows.Natives/2.1.27548.20260419/License)
- Gói `Avalonia.Fonts.Inter` khai báo MIT cho package. Bảng `name` của sáu file TTF tại commit Avalonia ghi trong nuspec xác định font Inter 3.019 (`git-0a5106e0b`), copyright 2020 The Inter Project Authors và SIL Open Font License 1.1. Khi bundle font, giữ copyright và bản OFL đi cùng font. [TTF tại commit](https://github.com/AvaloniaUI/Avalonia/tree/5d9e6d1b0e87337f74f233bead580db186412357/src/Avalonia.Fonts.Inter/Assets) · [License Inter](https://rsms.me/inter/#license)
- `HarfBuzzSharp.NativeAssets.*` và `SkiaSharp.NativeAssets.*` chứa thư viện native cùng `THIRD-PARTY-NOTICES.txt`. Giữ các license và notice áp dụng cho binary thực có trong package của từng RID. Root-level notices của CommunityToolkit và Microsoft cũng được liệt kê dưới đây. [SkiaSharp Win32](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Win32/3.119.4) · [HarfBuzzSharp Linux](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.Linux/8.3.1.3)
- Publish self-contained còn mang runtime .NET từ SDK. Restore trên máy phát triển ghi các download dependency runtime/host 10.0.15 trong `obj/project.assets.json`; tập file thực được đóng gói phụ thuộc RID. Trước khi phân phối cho người dùng, đối chiếu output và notices của runtime, binary native và font trong chính artifact. Trial và phát hành sản phẩm nằm ngoài quyết định dependency của spike. [License runtime](https://github.com/dotnet/runtime/blob/v10.0.15/LICENSE.TXT) · [Third-party notices runtime](https://github.com/dotnet/runtime/blob/v10.0.15/THIRD-PARTY-NOTICES.TXT)

## Notices trong artifact

Sau publish, từ repository root chạy `python spikes/ad-00b/package-notices.py artifacts/ad-00b/package`. Công cụ đọc RID và các asset runtime/native/resource từ `GridLookupDock.Spike.deps.json`, tra đúng package/version trong cache của lần restore và ghi `third-party-notices/INDEX.txt` cùng các license/notice vào thư mục publish. Gói runtime tự chứa xuất hiện trong index theo version thực. Những package chỉ phục vụ build hoặc test nằm ở inventory bên dưới.

Các bản license bổ sung trong [notices](../../../spikes/ad-00b/notices/) được lấy từ commit ghi trong nuspec. Công cụ chọn chúng theo commit của package. Bản lưu dùng tên file riêng theo project và chuẩn hóa khoảng trắng cuối dòng.

| Source | File upstream |
| --- | --- |
| [Avalonia](https://github.com/AvaloniaUI/Avalonia/tree/5d9e6d1b0e87337f74f233bead580db186412357) | `licence.md`, `NOTICE.md` |
| [Dock](https://github.com/wieslawsoltes/Dock/tree/903b4b2d37a249f90846c694d72303c1217f130d) | `LICENSE.TXT` |
| [ProDataGrid](https://github.com/wieslawsoltes/ProDataGrid/tree/8ea600f0659664a1ec572716a261f6c349a02de4) | `licence.md`, `licence-avalonia.md` |
| [MicroCom](https://github.com/kekekeks/MicroCom/tree/cd2fa3c89525fbe7b46bd13f9ec8c77bd829e815) | `LICENSE` |
| [Tmds.DBus](https://github.com/tmds/Tmds.DBus/tree/b4a7fed0b878f74cb54f7cca84d2889af4e596ba) | `COPYING` |

## Inventory theo package

Cột Tests bao gồm dependency đi qua project reference tới app. Các package WebAssembly xuất hiện trong graph restore của NuGet. Chứng cứ asset thực được phân phối theo RID nằm trong output publish.

| Package | App | Tests | Khai báo nuspec | License/notice ở gốc nupkg | Bản đã restore |
| --- | --- | --- | --- | --- | --- |
| Avalonia | Trực tiếp | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia/12.2.0) |
| Avalonia.Angle.Windows.Natives | Bắc cầu | Bắc cầu | File `LICENSE` | `LICENSE` | [2.1.27548.20260419](https://www.nuget.org/packages/Avalonia.Angle.Windows.Natives/2.1.27548.20260419) |
| Avalonia.BuildServices | Bắc cầu | Bắc cầu | MIT | — | [12.0.0](https://www.nuget.org/packages/Avalonia.BuildServices/12.0.0) |
| Avalonia.Desktop | Trực tiếp | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Desktop/12.2.0) |
| Avalonia.Fonts.Inter | — | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Fonts.Inter/12.2.0) |
| Avalonia.FreeDesktop | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.FreeDesktop/12.2.0) |
| Avalonia.FreeDesktop.AtSpi | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.FreeDesktop.AtSpi/12.2.0) |
| Avalonia.HarfBuzz | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.HarfBuzz/12.2.0) |
| Avalonia.Headless | — | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Headless/12.2.0) |
| Avalonia.Headless.XUnit | — | Trực tiếp | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Headless.XUnit/12.2.0) |
| Avalonia.Native | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Native/12.2.0) |
| Avalonia.Remote.Protocol | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Remote.Protocol/12.2.0) |
| Avalonia.Skia | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Skia/12.2.0) |
| Avalonia.Themes.Fluent | Trực tiếp | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Themes.Fluent/12.2.0) |
| Avalonia.Win32 | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.Win32/12.2.0) |
| Avalonia.X11 | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Avalonia.X11/12.2.0) |
| CommunityToolkit.Mvvm | Trực tiếp | Bắc cầu | MIT | `License.md`, `ThirdPartyNotices.txt` | [8.4.2](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2) |
| Dock.Avalonia | Trực tiếp | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Avalonia/12.2.0) |
| Dock.Avalonia.Themes.Fluent | Trực tiếp | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Avalonia.Themes.Fluent/12.2.0) |
| Dock.Controls.DeferredContentControl | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Controls.DeferredContentControl/12.2.0) |
| Dock.Controls.ProportionalStackPanel | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Controls.ProportionalStackPanel/12.2.0) |
| Dock.Controls.Recycling | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Controls.Recycling/12.2.0) |
| Dock.Controls.Recycling.Model | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Controls.Recycling.Model/12.2.0) |
| Dock.MarkupExtension | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.MarkupExtension/12.2.0) |
| Dock.Model | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Model/12.2.0) |
| Dock.Model.Mvvm | Trực tiếp | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Model.Mvvm/12.2.0) |
| Dock.Settings | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/Dock.Settings/12.2.0) |
| HarfBuzzSharp | Bắc cầu | Bắc cầu | MIT | `LICENSE.txt` | [8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp/8.3.1.3) |
| HarfBuzzSharp.NativeAssets.Linux | Bắc cầu | Bắc cầu | MIT | `THIRD-PARTY-NOTICES.txt`, `LICENSE.txt` | [8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.Linux/8.3.1.3) |
| HarfBuzzSharp.NativeAssets.macOS | Bắc cầu | Bắc cầu | MIT | `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt` | [8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.macOS/8.3.1.3) |
| HarfBuzzSharp.NativeAssets.WebAssembly | Bắc cầu | Bắc cầu | MIT | `THIRD-PARTY-NOTICES.txt`, `LICENSE.txt` | [8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.WebAssembly/8.3.1.3) |
| HarfBuzzSharp.NativeAssets.Win32 | Bắc cầu | Bắc cầu | MIT | `THIRD-PARTY-NOTICES.txt`, `LICENSE.txt` | [8.3.1.3](https://www.nuget.org/packages/HarfBuzzSharp.NativeAssets.Win32/8.3.1.3) |
| MicroCom.Runtime | Bắc cầu | Bắc cầu | MIT | — | [0.11.7](https://www.nuget.org/packages/MicroCom.Runtime/0.11.7) |
| Microsoft.ApplicationInsights | — | Bắc cầu | MIT | — | [2.23.0](https://www.nuget.org/packages/Microsoft.ApplicationInsights/2.23.0) |
| Microsoft.Bcl.AsyncInterfaces | — | Bắc cầu | MIT | `LICENSE.TXT`, `THIRD-PARTY-NOTICES.TXT` | [6.0.0](https://www.nuget.org/packages/Microsoft.Bcl.AsyncInterfaces/6.0.0) |
| Microsoft.Testing.Extensions.Telemetry | — | Bắc cầu | MIT | — | [1.9.1](https://www.nuget.org/packages/Microsoft.Testing.Extensions.Telemetry/1.9.1) |
| Microsoft.Testing.Extensions.TrxReport.Abstractions | — | Bắc cầu | MIT | — | [1.9.1](https://www.nuget.org/packages/Microsoft.Testing.Extensions.TrxReport.Abstractions/1.9.1) |
| Microsoft.Testing.Platform | — | Bắc cầu | MIT | — | [1.9.1](https://www.nuget.org/packages/Microsoft.Testing.Platform/1.9.1) |
| Microsoft.Testing.Platform.MSBuild | — | Bắc cầu | MIT | — | [1.9.1](https://www.nuget.org/packages/Microsoft.Testing.Platform.MSBuild/1.9.1) |
| Microsoft.Win32.Registry | — | Bắc cầu | MIT | `LICENSE.TXT`, `THIRD-PARTY-NOTICES.TXT` | [5.0.0](https://www.nuget.org/packages/Microsoft.Win32.Registry/5.0.0) |
| ProDataGrid | Trực tiếp | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/ProDataGrid/12.2.0) |
| ProDataGrid.FormulaEngine | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/ProDataGrid.FormulaEngine/12.2.0) |
| ProDataGrid.FormulaEngine.Excel | Bắc cầu | Bắc cầu | MIT | — | [12.2.0](https://www.nuget.org/packages/ProDataGrid.FormulaEngine.Excel/12.2.0) |
| SkiaSharp | Bắc cầu | Bắc cầu | MIT | `LICENSE.txt` | [3.119.4](https://www.nuget.org/packages/SkiaSharp/3.119.4) |
| SkiaSharp.NativeAssets.Linux | Bắc cầu | Bắc cầu | MIT | `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt` | [3.119.4](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Linux/3.119.4) |
| SkiaSharp.NativeAssets.macOS | Bắc cầu | Bắc cầu | MIT | `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt` | [3.119.4](https://www.nuget.org/packages/SkiaSharp.NativeAssets.macOS/3.119.4) |
| SkiaSharp.NativeAssets.WebAssembly | Bắc cầu | Bắc cầu | MIT | `THIRD-PARTY-NOTICES.txt`, `LICENSE.txt` | [3.119.4](https://www.nuget.org/packages/SkiaSharp.NativeAssets.WebAssembly/3.119.4) |
| SkiaSharp.NativeAssets.Win32 | Bắc cầu | Bắc cầu | MIT | `LICENSE.txt`, `THIRD-PARTY-NOTICES.txt` | [3.119.4](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Win32/3.119.4) |
| Tmds.DBus.Protocol | Bắc cầu | Bắc cầu | MIT | — | [0.94.1](https://www.nuget.org/packages/Tmds.DBus.Protocol/0.94.1) |
| xunit.analyzers | — | Bắc cầu | Apache-2.0 | — | [1.27.0](https://www.nuget.org/packages/xunit.analyzers/1.27.0) |
| xunit.v3 | — | Trực tiếp | Apache-2.0 | — | [3.2.2](https://www.nuget.org/packages/xunit.v3/3.2.2) |
| xunit.v3.assert | — | Bắc cầu | Apache-2.0 | — | [3.2.2](https://www.nuget.org/packages/xunit.v3.assert/3.2.2) |
| xunit.v3.common | — | Bắc cầu | Apache-2.0 | — | [3.2.2](https://www.nuget.org/packages/xunit.v3.common/3.2.2) |
| xunit.v3.core.mtp-v1 | — | Bắc cầu | Apache-2.0 | — | [3.2.2](https://www.nuget.org/packages/xunit.v3.core.mtp-v1/3.2.2) |
| xunit.v3.extensibility.core | — | Bắc cầu | Apache-2.0 | — | [3.2.2](https://www.nuget.org/packages/xunit.v3.extensibility.core/3.2.2) |
| xunit.v3.mtp-v1 | — | Bắc cầu | Apache-2.0 | — | [3.2.2](https://www.nuget.org/packages/xunit.v3.mtp-v1/3.2.2) |
| xunit.v3.runner.common | — | Bắc cầu | Apache-2.0 | — | [3.2.2](https://www.nuget.org/packages/xunit.v3.runner.common/3.2.2) |
| xunit.v3.runner.inproc.console | — | Bắc cầu | Apache-2.0 | — | [3.2.2](https://www.nuget.org/packages/xunit.v3.runner.inproc.console/3.2.2) |
