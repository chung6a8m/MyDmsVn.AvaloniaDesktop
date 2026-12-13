# AD-DEV-01 — Parity pin Backend có Windows Native audit

Owner giao nâng pin và kiểm chứng live trên cùng [PR #23](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23). Product dùng commit merge VPS-DEV-01 `2f7dcb5519c3eea231dc6d703a6630a061e51b96`, tree `f4e22c9a659afacd56a8368bde79c013cc67f60f`. Provider dùng cùng full SHA từ checkout Git sạch riêng. Pin cũ `69a50c73468fc4536fc203503412c89548d4a14b` là tổ tiên của candidate. [Backend compare](https://github.com/chung6a8m/MyDmsVn-Vps/compare/69a50c73468fc4536fc203503412c89548d4a14b...2f7dcb5519c3eea231dc6d703a6630a061e51b96) · [Backend PR #80](https://github.com/chung6a8m/MyDmsVn-Vps/pull/80)

## Parity

- Toàn bộ 11 tham chiếu trong source lock và 187 blob allowlist khớp Git blob ID, SHA-256, độ dài, path và bytes cục bộ. Inventory license giữ nguyên. Commit này đổi import provenance. Bundle SHA-256 `d3bdf2608edf3e8e453aa08f9541d74edfecd7a9efb398b6d7c314da3760955c`.
- Product diff `src/` và `deployment/` có 10 file. Host thay audit config/sink, capability và publication guard. CLI migrator thêm admission cho fixture TCP loopback và giữ guard cho luồng Verified. Route/API registration, DTO, SQL migration scripts và dependency lock của Host giữ cùng blob.
- SQL-free Kestrel HTTPS từ exact candidate trả Development 200, Production 404. Đối chiếu 57/57 method/path và raw OpenAPI trùng từng byte với baseline AD-11. Các receipt theo pin nằm trong [contracts/captures](../../contracts/openapi-capture.md).
- Verified SQL TLS của instance laptop bị từ chối ở certificate chain, trước SQL SELECT. Owner phê duyệt `EncryptedLoopback` cho fixture Integration mới. Tạo ba login riêng sau khi đối chiếu SQL 2017 Developer 14.0.2160.6 và TCP loopback trên instance đã cấu hình. [Quyết định và phạm vi](../../decisions/OWN-AD-04.md#ngoại-lệ-integration-ad-dev-01-được-owner-duyệt)

## Kiểm chứng live và Stop/Resume

Code Client sạch ở `33f17261be42dcd067302658034fe65b00f5ff08`. Windows 11 x64 build 26300, SDK 10.0.405 và CoreCLR thực chạy 10.0.16 cho Client lẫn hai lượt Host bổ sung. SQL Server 2017 Developer x64 `14.0.2160.6`, database compatibility 140. [Receipt đã lọc](native-audit-verification.json)

| Gate | Kết quả |
| --- | --- |
| Client Runtime FDD và startup/shutdown | PASS 1/1 trên Windows, runtime .NET 10.0.16 |
| Backend ASP.NET Host từ product pin | PASS. `LaptopWinX64`, Release, `win-x64`, framework-dependent, 58 tệp. Project guard có hiệu lực và hash assets khớp Host laptop lock. |
| Live SalesDraft | PASS 12/12. Publish, Create, Migrate, Seed, Verify, Start, LoginAndRead, CreateSalesDraft, Oracle, Restart, OracleAfterRestart, Stop. Oracle SELECT-only đọc đúng một bản nháp trước và sau restart. |
| Integration preflight và Stop/Resume bổ sung | PASS. Hai launch WindowsProtected audit mới dùng cùng publication, DB, epoch và HTTPS origin. CoreCLR 10.0.16 được đọc từ hai process sở hữu. Host cuối đã dừng và PID dịch vụ SQL giữ nguyên. |
| Draft và pending cục bộ qua Stop/Resume | PASS. Gieo bằng apphost FDD đang chạy với smoke-data riêng. Mở lại sau Resume, đối chiếu dữ liệu đúng scope, pending fence và SHA-256 bất biến của hai SQLite DB. Cả hai lượt có 0 HTTP request. |
| Gate Client | 83/83 Python tooling, 12/12 Windows router/guard và 75/75 xUnit Contract. Corpus và route inventory PASS. |

Lượt đầu dùng provisioning Integrated Windows qua provider trả SQL 18452 ở Create. Kiểm tra tên DB còn trống, rồi thử lại với login provisioning SQL riêng có quyền tạo DB. Provider chạy Host bằng login runtime hạn chế, dùng login Migration riêng và Oracle SELECT-only. Thu hồi ba quyền server tạm của hai login provisioning/migration sau khi hoàn tất. DB tổng hợp, backup và state được giữ.

Lượt live dùng `Invoke-LaptopVerification.ps1 -ExecutionMode LaptopNative -Task Live -Scenario SalesDraft -PrepareFixture -AllowEncryptedLoopback` với hai checkout và private config. Lượt bổ sung gọi các entry `Test-LaptopEnvironment -Scope Integration`, `Start-LaptopBackend` và `Stop-LaptopBackend` trên publication đã chuẩn bị. StateProbe từ [hook của gói kiểm chứng](../../../build/packaging/StateProbe/StartupHook.cs) được build ở output cục bộ với origin/epoch của fixture, chạy seed trước Stop và read sau Start trong cùng smoke-data. Kịch bản bổ sung chứng minh lưu trạng thái cục bộ qua lifecycle với dữ liệu synthetic.

[Bundle rà soát độc lập F23-01](review-bundle/README.md) cung cấp receipt đã lọc, helper, manifest/hash và verifier. Raw receipts và helper nằm trong `artifacts/ad-dev01-native-audit-live-r2`, `artifacts/ad-dev01-native-audit-stop-resume` và `artifacts/ad-dev01-backend-pin-parity`. Receipt đã lọc ghi hash để đối chiếu. Kiểm chứng native chỉ áp dụng các ca đã chạy trên laptop. B NOT_REQUESTED.
