# AD-03A — Probe HTTPS/SQL cho Product Catalog

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Probe chạy API, Core và SQLite pending store của client. Dùng Host Development từ [backend pin](../../backend-contract.lock.json), HTTPS localhost có chứng thư được hệ điều hành tin cậy và SQL fixture tổng hợp riêng. Host cần schema18 đã được kiểm fingerprint, WEB5, Desktop API, Master Write bắt buộc và `catalog-rowversion-v1`. Chuẩn bị dữ liệu thử bằng công cụ dành cho fixture của backend. Dùng principal SQL runtime giới hạn và một principal oracle riêng chỉ đọc. Các điều kiện này áp dụng cho tiến trình Host thử nghiệm trên localhost.

| Biến | Giá trị |
| --- | --- |
| `AD03A_LIVE_FIXTURE` | `isolated-development-sql` |
| `AD03A_LIVE_ORIGIN` | HTTPS localhost với cổng riêng, ví dụ `https://localhost:51443` |
| `AD03A_LIVE_PRODUCT_CODE` | Mã thử mới `AD03A-` + 10 ký tự hex viết hoa |
| `AD03A_LIVE_JOURNAL` | Thư mục tuyệt đối mới dành riêng cho probe |
| `VPS04A_LIVE_PASSWORD` | Mật khẩu fixture của `vps04a_ci_writer` |
| `VPS04A_LIVE_DENIED_PASSWORD` | Mật khẩu fixture của `vps106a_ci_read` và `vps106a_ci_write` |

`vps106a_ci_read` cần `Catalog.Products.Read`. `vps106a_ci_write` dành cho ca thu hồi quyền, cần được cấp cả `Catalog.Products.Read` và `Catalog.Products.Write` trước khi chạy. Giữ credentials trong môi trường thử được bảo vệ.

```powershell
dotnet restore tools/ad-03a-live --locked-mode --configfile NuGet.config
dotnet build tools/ad-03a-live -c Release --no-restore
dotnet run --project tools/ad-03a-live -c Release --no-build --no-restore -- dispatch
dotnet run --project tools/ad-03a-live -c Release --no-build --no-restore -- recover
```

Giữ cùng origin, mã sản phẩm và journal cho hai tiến trình. `dispatch` tạo và tìm sản phẩm, cập nhật từ rowversion gốc, thử rowversion cũ và tạo race sau bước kiểm tra client bằng một client mô phỏng máy khác. Server trả 409, probe đọc exact terminal rồi xác nhận theo fresh baseline. Handler thử bỏ ACK của SetActive sau khi HTTPS đã trả 2xx. `recover` mở journal từ tiến trình mới, thử actor khác, đọc exact COMMITTED và kiểm tra lại danh sách/chi tiết với actor gốc. Hai lần gửi SetActive trong probe đi qua cùng fence và chỉ lần đầu ra HTTP.

Ca thu hồi quyền dùng mã mới và thư mục journal mới. Chạy lệnh sau và đợi dòng `READY`. Dùng kết nối quản trị **của fixture** thu hồi duy nhất grant `Catalog.Products.Write` của `vps106a_ci_write`, giữ quyền Read. Tạo tệp rỗng `permission.revoked` trong thư mục journal thử để probe tiếp tục dưới cùng session. Probe yêu cầu kết quả `AdmissionRejected` vì thiếu quyền, zero mutation và journal rỗng.

```powershell
dotnet run --project tools/ad-03a-live -c Release --no-build --no-restore -- permission
```

## Chuẩn bị fixture từ backend pin

Trên laptop, dùng fixture `schema18-catalog` từ native provider VPS-DEV-01 theo [spec](../../docs/development/laptop-native.md), Host publish LaptopWinX64 từ exact product pin và tools SHA ghi riêng. Preflight phải xác nhận schema/fingerprint, actors/grants và TLS thật. Provider chưa có thì gate chưa chạy; không sửa bootstrap để bỏ guard.

### Tham chiếu CI hiện hữu — không chạy chuỗi này trên laptop

Chuỗi dưới giữ nguồn của CI/hồ sơ lịch sử; container bootstrap và flags của nó chỉ thuộc môi trường CI được admission chấp nhận. Native provider phải xây đường preparation riêng có kiểm soát, không copy chuỗi này rồi giả CI hoặc thay endpoint.

1. Trong checkout kiểm chứng riêng của backend, dùng SDK `10.0.405`. Build `MyDmsVn.Server.AspNetCoreHost.csproj` Release với `-p:Vps04Server=true -p:Vps06bMediator=true` theo workflow của pin. Ghi SHA-256 Host DLL và xác nhận endpoint Development trên TLS localhost. [Host build](https://github.com/chung6a8m/MyDmsVn-Vps/blob/69a50c73468fc4536fc203503412c89548d4a14b/.github/workflows/vps-04a-ci-sql.yml).
2. Chuẩn bị SQL fixture riêng và seed tài khoản bằng `MyDmsVn.Vps04a.SqlBootstrap` với lệnh `provision-isolated-ci` trên môi trường container được workflow chấp nhận. Bước này áp dụng DbUp 001–013 và xuất cấu hình thử vào file môi trường được bảo vệ. [Bootstrap và điều kiện chạy](https://github.com/chung6a8m/MyDmsVn-Vps/blob/69a50c73468fc4536fc203503412c89548d4a14b/.github/workflows/vps-04a-ci-sql.yml).
3. Với SQL TLS đã xác minh, đưa database fixture về `RESTRICTED_USER` khi Host đã dừng. Dùng migration principal riêng và lệnh của backend pin bên dưới. Đối chiếu `RV02_SCHEMA18_FULL_SHA256` và hai journal migration. Trả fixture về `MULTI_USER` rồi áp dụng lại `Provision-MyDmsVnWebPrincipals.sql`, `Provision-MyDmsVnDesktopApiGrants.sql`, sau cùng `Provision-MyDmsVnWebPrincipals.sql` với `WebRuntimeUser` và `MigrationUser` của fixture. [Migration](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/docs/runbooks/vps-07b-sql-migration.md) · [Kiểm schema18 và grant trong CI backend](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/.github/workflows/vps-07b-real-sql.yml).
4. Trong fixture này, oracle cần thêm SELECT trên `dbo.MasterWriteJournal` và `dbo.MasterWriteTerminalAudit` bên cạnh quyền đọc bảng Product và StockLedger có sẵn. Cho tiến trình Host riêng dùng runtime principal, cấu hình HTTPS Development và đặt `MYDMSVN_WEB_OPERATION_MODE=web5`, `MYDMSVN_WEB_DESKTOP_API=enabled`, `MYDMSVN_MASTER_WRITE_REQUIRED=enabled`, `MYDMSVN_CATALOG_ROWVERSION=enabled`. Dùng JWT key và Master Write HMAC key chỉ dành cho tiến trình thử. Giữ permission-generation/schema19 ở mặc định khi xác minh schema18.

```powershell
# Chạy trong src/MyDmsVn.Server.FluentMigrator.Cli của backend pin.
dotnet restore MyDmsVn.Server.FluentMigrator.Cli.csproj -p:Vps04Server=true --locked-mode
dotnet build MyDmsVn.Server.FluentMigrator.Cli.csproj -c Release -f net10.0 -p:Vps04Server=true --no-restore
# Cung cấp VPS07B_SQL_CONNECTION_STRING và approval theo runbook của migration fixture.
dotnet bin/Release/net10.0/MyDmsVn.Server.FluentMigrator.Cli.dll migrate schema18
```

## Đối chiếu với oracle SQL độc lập

Dùng principal chỉ đọc. Ghi bốn scalar theo đúng thứ tự trước ca `dispatch`, sau `dispatch`, sau `recover` và trước/sau ca `permission`.

```sql
SET NOCOUNT ON;
SELECT COUNT(*) FROM dbo.Products;
SELECT COUNT(*) FROM dbo.MasterWriteJournal;
SELECT COUNT(*) FROM dbo.MasterWriteTerminalAudit;
SELECT COUNT(*) FROM dbo.StockLedger;
```

Chênh sau `dispatch` là `(+1, +4, +1, 0)`. `recover` và ca thu hồi quyền giữ nguyên các số đếm. Đối chiếu mã thử trong `Products` có tên `AD-03A race winner`, đơn vị `box`, `IsActive=0` và rowversion 8 byte. Dùng `ProductId` của dòng đó để kiểm tra các bản ghi nhắm đúng sản phẩm. `MasterWriteJournal` có 1 Create với target null, 2 Update và 1 SetActive có target bằng ProductId. `MasterWriteTerminalAudit` có 1 Update của target với `ReasonCode=CatalogConcurrencyConflict`. Chỉ lưu số đếm, tên ca và kết quả tổng hợp trong hồ sơ.

[Hồ sơ kiểm chứng AD-03A](../../docs/evidence/ad-03a/README.md).
