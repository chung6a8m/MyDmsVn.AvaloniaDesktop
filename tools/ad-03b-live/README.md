# AD-03B — Kiểm chứng Catalog qua HTTPS và SQL

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Probe gọi client Core, API và SQLite pending store cho Customers, Warehouses và Employees. Dùng [backend pin](../../backend-contract.lock.json) chạy Development, HTTPS localhost với chứng thư tin cậy và SQL fixture tổng hợp riêng. Các bước provision, schema18 và cấu hình Host theo [probe AD-03A](../ad-03a-live/README.md#chuẩn-bị-fixture-từ-backend-pin). Cấp oracle riêng chỉ đọc trên Customers, Warehouses, Employees, MasterWriteJournal, MasterWriteTerminalAudit và StockLedger.

| Biến | Giá trị |
| --- | --- |
| `AD03B_LIVE_FIXTURE` | `isolated-development-sql` |
| `AD03B_LIVE_ORIGIN` | HTTPS localhost với cổng riêng |
| `AD03B_LIVE_CODE` | Mã thử mới, tiền tố `AD03B-` và 10 ký tự hex viết hoa |
| `AD03B_LIVE_JOURNAL` | Thư mục tuyệt đối mới dành riêng cho cặp lượt thử |
| `VPS04A_LIVE_PASSWORD` | Mật khẩu fixture của `vps04a_ci_writer` |
| `VPS04A_LIVE_DENIED_PASSWORD` | Mật khẩu fixture của `vps106a_ci_read` và `vps106a_ci_write` |

Writer cần quyền đọc và ghi cả ba danh mục và chưa liên kết với Employee. Reader chỉ có quyền đọc cả ba danh mục. Actor dùng cho lượt `permission` có quyền đọc và ghi cả ba danh mục ở thời điểm bắt đầu. Giữ thông tin xác thực trong môi trường thử được bảo vệ.

```powershell
dotnet restore tools/ad-03b-live --locked-mode --configfile NuGet.config
dotnet build tools/ad-03b-live -c Release --no-restore
dotnet run --project tools/ad-03b-live -c Release --no-build --no-restore -- customers dispatch
dotnet run --project tools/ad-03b-live -c Release --no-build --no-restore -- customers recover
```

Lặp lại cho `warehouses` và `employees`. Tạo mã và journal mới khi chuyển loại. Dùng cùng origin, mã và journal cho hai tiến trình `dispatch` và `recover` của từng loại. Trong fixture dùng lại, Employee từ lần chạy trước có thể đã liên kết với writer. Dùng fixture mới cho lượt chạy đầy đủ tiếp theo.

Mỗi loại kiểm tra POST Create, PUT Update với rowversion gốc, lỗi stale trước dispatch, stale race qua HTTPS 409 và xác nhận exact NOT_EXECUTED. Lần SetActive đầu tiên nhận HTTP 2xx rồi probe giả lập mất ACK tại client. Journal qua tiến trình mới, giữ fence với actor khác và danh mục khác, rồi actor gốc đọc exact COMMITTED và đọc lại cùng ID. Sau khi inactive, ID vẫn đọc được từ detail và danh sách gồm inactive. Lookup tìm kiếm chỉ trả bản ghi active. Dịch vụ lookup theo ID đã lưu báo inactive hoặc missing và giữ đúng loại danh mục, ID đã lưu.

Với từng loại, cấp lại quyền ghi cho actor tổng hợp, đặt mã và journal mới, rồi chạy pha `permission`. Ví dụ cho Customer:

```powershell
dotnet run --project tools/ad-03b-live -c Release --no-build --no-restore -- customers permission
```

Khi probe in `READY`, dùng principal quản trị chỉ của fixture để thu hồi grant `Catalog.Customers.Write` của `vps106a_ci_write`. Giữ quyền đọc và các grant danh mục khác. Tạo tệp rỗng `permission.revoked` trong journal thử để probe tiếp tục. Probe yêu cầu từ chối dưới cùng session, quyền ghi danh mục khác còn hiệu lực, không có HTTP mutation và journal vẫn trống. Khôi phục grant thử sau ca này.

## Oracle SQL

Dùng principal chỉ đọc để lấy các số đếm ở năm mốc của từng loại. Lấy trước dispatch, sau dispatch, sau recover và trước/sau permission.

```sql
SELECT COUNT(*) FROM dbo.Customers;
SELECT COUNT(*) FROM dbo.Warehouses;
SELECT COUNT(*) FROM dbo.Employees;
SELECT COUNT(*) FROM dbo.MasterWriteJournal;
SELECT COUNT(*) FROM dbo.MasterWriteTerminalAudit;
SELECT COUNT(*) FROM dbo.StockLedger;
```

Dispatch tăng một hàng trong đúng bảng danh mục, bốn journal và một terminal audit. Các bảng danh mục còn lại và StockLedger giữ nguyên. Recover và permission giữ nguyên cả sáu số đếm. Theo đúng mã thử, kiểm rowversion dài 8 byte, inactive và tên `AD-03B Thắng xung đột`. Oracle kiểm trường riêng của từng loại đã được ghi qua update:

| Loại | Giá trị sau recovery |
| --- | --- |
| Customer | Address null, Phone `5550101`, TaxCode `0123456789` |
| Warehouse | Address `Địa chỉ kho thử` |
| Employee | Phone null, UserId bằng ActorUserId của journal Create |

Theo kind chính xác của từng loại, đối chiếu một Create có RequestTargetId null và ResultId bằng ID bản ghi mới, hai Update và một SetActive có RequestTargetId và ResultId cùng bằng ID bản ghi đó. Terminal audit có một Update cùng RequestTargetId và ReasonCode `CatalogConcurrencyConflict`. Lưu kết quả tổng hợp, hash và tên ca. Không đưa thông tin xác thực vào hồ sơ.
