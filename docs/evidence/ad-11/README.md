# AD-11 — Hồ sơ kiểm chứng

**Trạng thái IN_PROGRESS.** [PR #22](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/22) · [Issue #21](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21) · [Kế hoạch](../../superpowers/plans/2026-12-13-ad-11-backend-sdk.md). B NOT_REQUESTED.

## Candidate và rủi ro được đối chiếu

Client base `2dd1bb9b6aa41d810b9a763fa278d21a933d5194`, planning HEAD `ce567eff43421e3e496a2369ae5c844ab0a19464`. Backend pin cũ `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125` là tổ tiên của candidate `69a50c73468fc4536fc203503412c89548d4a14b`, tree `e6a05a33bdc29b285cc5b1e424d0655ec4cb5d7a`. Git archive riêng được tạo từ full SHA. [Backend compare](https://github.com/chung6a8m/MyDmsVn-Vps/compare/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125...69a50c73468fc4536fc203503412c89548d4a14b)

| Nguồn | Thay đổi và tác động |
| --- | --- |
| `AuthController`, `LoginCommandHandler`, `SqlIdentityStore`, `SqlWebAuthSessionStore`, `SqlSecurityAdministrationStore` | Phiên phát hành sau kiểm lại credential đã xác minh. Reset mật khẩu thu hồi session family và refresh rows trong transaction. DTO, JWT và cookie wire giữ nguyên. AD-02A kiểm login, refresh, đổi actor và logout. AD-08 giữ một phiên qua reset. [VPS #76](https://github.com/chung6a8m/MyDmsVn-Vps/pull/76) |
| `SecurityWriteProtocol`, `ResolutionController`, `SqlMasterWriteJournal`, `023_SecurityRevisionConflict.sql` | Schema23 có thể chứng nhận xung đột Security versioned sau rollback, với exact identity, `Security.RevisionConflict` và case ID theo operation UUID. Desktop đọc certificate có kiểm tra kiểu và identity, giữ fence đến khi xác nhận với fresh baseline. API regression và AD-08 `race-certified` bao phủ thay đổi. [VPS #77](https://github.com/chung6a8m/MyDmsVn-Vps/pull/77) |
| Native composition, `CachedPermissionStore`, `SqlPermissionGenerationReader`, `Catalog/Caching`, scripts 020–022 | Permission generation và Product/Warehouse/Customer empty lookup cache có phạm vi bật riêng. Bản ghi mới, rowversion, thay đổi quyền và trạng thái inactive cần kiểm qua AD-03A/B và lookup của AD-04A/05B. Search không đi qua empty-query cache. |
| Retained desktop checkpoint và write recovery | Thay đổi ở client WinForms nguồn. Avalonia vẫn dùng draft/pending cục bộ và replay read-only. Kiểm AD-02B/04A/B/05A/B cho draft, posting, valuation và tồn kho qua client này. [VPS #78](https://github.com/chung6a8m/MyDmsVn-Vps/pull/78) |
| Route registration, DTO/scalars, capability/error và recovery corpus | Route source và registration, tất cả fixture WEB2–WEB6, master recovery runbook và manifest upstream khớp bytes. Không thấy thay đổi wire shape, retention hay quyền resend trong phần so sánh này. OpenAPI raw equality kiểm schema công bố, bao gồm methods, paths, status, type, required, nullability và security. |
| `Directory.Packages.props` và active Default Host lock | `Microsoft.Bcl.Cryptography` chuyển từ transitive 10.0.2 sang central transitive 10.0.16 qua graph có IdentityModel.Tokens và SqlClient. Harness lock được NuGet tạo lại với đúng delta package này. [VPS #79](https://github.com/chung6a8m/MyDmsVn-Vps/pull/79) · [Advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg) |

## Kết quả bước triển khai

- Full allowlist import qua `git cat-file`, self-contained bundle và importer. 187 files gồm 185 blob trùng, 2 đổi, 0 thêm, 0 xóa. Hai blob đổi là `AuthController.cs` và `SecurityWriteProtocol.cs`. Bốn license/notice blobs của vendor giữ nguyên. [Import receipt](../../../contracts/backend/import-manifest.json)
- Windows 11 x64 build 26300, SDK 10.0.405, runtime 10.0.16. Default Host và harness restore locked với audit trực tiếp/bắc cầu và warnings-as-errors. Lượt `dotnet list <project> package --vulnerable --include-transitive --no-restore --format json` không báo gói dễ tổn thương từ nuget.org.
- Kestrel loopback, Development 200, Production 404, 57/57 cặp method/path, missing/extra/duplicate 0/0/0. Raw SHA-256 `84598ad67a9e112258064bef34312c2f6a73e2f9762433b493dcad88b4eb4192` khớp toàn bộ bytes lịch sử. [Build provenance](../../../contracts/captures/openapi/build-provenance.json) · [Capture manifest](../../../contracts/captures/openapi/capture-manifest.json)
- Regression API về certificate Security chạy 7 ca. Trước sửa 2 fail ở hai positive cases, 5 pass. Sau sửa 7 pass, 0 fail, 0 skip. Thử sai proof, sai case ID, Create, kind lạ và Catalog.
- Cổng Ubuntu byte replay, matrix candidate/package và HTTPS/SQL synthetic đang được kiểm trên PR. Các kết quả cuối và review sẽ gắn exact SHA.

Không áp dụng ngoại lệ AD-10. Owner nghiệm thu trước merge hoặc đóng issue.
