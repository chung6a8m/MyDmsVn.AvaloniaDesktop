# AD-06 PDF renderer và giấy phép

Ứng dụng tạo PDF cục bộ bằng bản Core của PDFsharp/MigraDoc đã ghim. Noto Sans Regular và Bold được nhúng từ assembly, độc lập với font hệ thống. File phát hành chứa các thông báo license dưới `ThirdPartyLicenses/`. Danh mục này áp dụng cho các thành phần được AD-06 sử dụng, trong đó DependencyInjection.Abstractions 10.0.15 đã thuộc baseline Desktop.

| Thành phần | Giấy phép và nguồn đúng phiên bản | SHA-256 gói NuGet |
| --- | --- | --- |
| PDFsharp-MigraDoc 6.2.4 | MIT, [NuGet](https://www.nuget.org/packages/PDFsharp-MigraDoc/6.2.4), [source LICENSE 9c3863a7](https://github.com/empira/PDFsharp/blob/9c3863a71b12067ff36e68a92c1a1f260114e2d1/LICENSE) | `994fca5bd569ea3067c4beb6254df2da520b9b33879cb531dbbe08c1aa2ea6e2` |
| PDFsharp 6.2.4 | MIT, [NuGet](https://www.nuget.org/packages/PDFsharp/6.2.4), [BigGustave vendored Unlicense](https://github.com/empira/PDFsharp/blob/9c3863a71b12067ff36e68a92c1a1f260114e2d1/src/foundation/src/PDFsharp/src/PdfSharp/Internal/Png/BigGustave/LICENSE) | `5647882339b327cbf6da9ea3f882efb335f8d602e6fd45323adf9e78da53cf67` |
| Microsoft.Extensions.Logging.Abstractions 8.0.3 | MIT, [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/8.0.3), [source LICENSE eba546b0](https://github.com/dotnet/runtime/blob/eba546b0f0d448e0176a2222548fd7a2fbf464c0/LICENSE.TXT) | `e4c498d5a13051b4577a148f1d8c3470167215c507e2392069b75dc61322bb74` |
| Microsoft.Extensions.DependencyInjection.Abstractions 8.0.2 (Platform) | MIT, [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/8.0.2), [source LICENSE 81cabf28](https://github.com/dotnet/runtime/blob/81cabf2857a01351e5ab578947c7403a5b128ad1/LICENSE.TXT) | `51f2df1100245f10da54f0bb7e813f277155117777d4fbbab902214e27372606` |
| Microsoft.Extensions.DependencyInjection.Abstractions 10.0.15 (Desktop) | MIT, [NuGet](https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/10.0.15), [source LICENSE a3788b71](https://github.com/dotnet/runtime/blob/a3788b71495457354b64ca8040b6ded5ff6ca4f9/LICENSE.TXT) | `0192135c4c8cf40f6287c64e482e0d0c0e5ee2893ae1624e79f91c034e7b06e2` |
| System.Security.Cryptography.Pkcs 10.0.15 | MIT, [NuGet](https://www.nuget.org/packages/System.Security.Cryptography.Pkcs/10.0.15), [source LICENSE a3788b71](https://github.com/dotnet/runtime/blob/a3788b71495457354b64ca8040b6ded5ff6ca4f9/LICENSE.TXT) | `72d349612da39d21ee2ee45dfbcf45c7d80908ccfabd5b64da5ba61c71b46a60` |

Nuspec của PDFsharp 6.2.4 khai báo Pkcs từ 8.0.1. Platform ghim 10.0.15 theo servicing .NET hiện hành của repository để xử lý hai cảnh báo khi restore 8.0.1. Lockfile Platform và Desktop đều resolve 10.0.15. [GHSA-2fmv-rv2c-59x7](https://github.com/advisories/GHSA-2fmv-rv2c-59x7) · [GHSA-846f-f764-76mx](https://github.com/advisories/GHSA-846f-f764-76mx).

Thông báo MIT và OFL nằm trong [Notices](Notices/). Hai bản thông báo phụ thuộc .NET được lấy từ `THIRD-PARTY-NOTICES.TXT` của gói Logging.Abstractions 8.0.3 và Pkcs 10.0.15. File thông báo dùng UTF-8, xuống dòng LF và bỏ khoảng trắng cuối dòng.

## Font

Noto Sans v2.015, source commit `c4a321e123e4d4ff315f57f4e0adf294fe3a95be`. Hai font TrueType static trong `NotoSans/hinted/ttf/` giữ nguyên byte từ ZIP release chính thức, kèm thông báo OFL của release. ZIP SHA-256 `0c34df072a3fa7efbb7cbf34950e1f971a4447cffe365d3a359e2d4089b958f5`. [Release Noto Sans v2.015](https://github.com/notofonts/latin-greek-cyrillic/releases/tag/NotoSans-v2.015) · [SIL OFL 1.1](Notices/NotoSans-OFL.txt).

| Tài sản | SHA-256 |
| --- | --- |
| [NotoSans-Regular.ttf](Fonts/NotoSans-Regular.ttf) | `478c558ea716033cd60c03438f628dfa75694dcf6b5f6d505a2f05fd2b4f3823` |
| [NotoSans-Bold.ttf](Fonts/NotoSans-Bold.ttf) | `1df075a380fc7cb898acf64c1f7b3b4dd780de3caa860178bf929de35817a913` |

Phạm vi font đã kiểm chứng là tiếng Việt và chữ Latin trong bộ mẫu. PDF dùng font nhúng với ánh xạ Unicode để hỗ trợ đọc và trích xuất. [Các mẫu và kết quả kiểm tra](../../../docs/evidence/ad-06/rendered/README.md).
