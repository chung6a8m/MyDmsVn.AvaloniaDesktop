# AD-04A — Probe HTTPS và SQL cho nháp bán hàng

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Các ví dụ oracle dưới dùng `sqlcmd` ODBC với `-N`, endpoint/database/login lấy từ fixture receipt đã xác minh; đọc [quy tắc SQL TLS](../../docs/development/laptop-native.md#4-sql-native-và-vòng-đời-dữ-liệu), không thêm `-C` hoặc truyền mật khẩu trên command line.

Dùng Development Host từ [backend pin](../../backend-contract.lock.json), schema18, WEB5 và một SQL fixture tổng hợp riêng theo [hướng dẫn provisioning](../ad-03a-live/README.md#chuẩn-bị-fixture-từ-backend-pin). Probe chỉ nhận HTTPS localhost cổng riêng với TLS được hệ điều hành tin cậy. Principal SQL oracle chỉ cần SELECT trên `SalesReceipts`, `SalesReceiptLines`, `WebOperationJournal`, `StockLedger` và `StockValuationEntries`.

| Biến | Giá trị |
| --- | --- |
| `AD04A_LIVE_FIXTURE` | `isolated-development-sql` |
| `AD04A_LIVE_ORIGIN` | HTTPS localhost cổng riêng |
| `AD04A_LIVE_TAG` | `AD04A-` và 10 chữ số hex viết hoa |
| `AD04A_LIVE_JOURNAL` | Thư mục tuyệt đối mới cho SQLite của lần chạy |
| `VPS04A_LIVE_PASSWORD` | Mật khẩu thử của `vps04a_ci_writer` |
| `VPS04A_LIVE_DENIED_PASSWORD` | Mật khẩu thử của `vps106a_ci_read` |
| `VPS04A_LIVE_CUSTOMER_ID`, `VPS04A_LIVE_WAREHOUSE_ID`, `VPS04A_LIVE_EMPLOYEE_ID`, `VPS04A_LIVE_PRODUCT_ID` | Các ID danh mục active được seed |

Nạp credentials từ cấu hình được bảo vệ. Giữ nguyên origin, tag và thư mục SQLite cho ba tiến trình.

```powershell
dotnet restore tools/ad-04a-live --locked-mode --configfile NuGet.config
dotnet build tools/ad-04a-live -c Release --no-restore
dotnet run --project tools/ad-04a-live -c Release --no-build --no-restore -- dispatch
dotnet run --project tools/ad-04a-live -c Release --no-build --no-restore -- recover
dotnet run --project tools/ad-04a-live -c Release --no-build --no-restore -- race
```

`dispatch` tạo hai nháp, đi tới/lùi qua cursor, giữ Gift và các ID còn lại khi đổi thứ tự và xóa dòng. Probe xác nhận rowversion cũ bị chặn trước khi gửi rồi mô phỏng mất ACK sau khi đã nhận HTTPS 2xx cho một cập nhật. `recover` mở lại SQLite, kiểm cách ly actor và đối soát đúng commit bằng readback bảo vệ. `race` dùng client với journal riêng mô phỏng thiết bị khác thắng sau preflight. Probe yêu cầu 409 và giữ pending khi thiếu chứng cứ terminal. Các ca không có lệnh post nghiệp vụ.

Chạy [truy vấn oracle](oracle.sql) trước và sau từng tiến trình với principal chỉ đọc. Truyền tag và UUID tương ứng từ các dòng `IDENTITY` và `RACE_IDENTITY`; dùng UUID 0 cho ca chưa có. Giữ mật khẩu SQL trong biến môi trường `SQLCMDPASSWORD` được bảo vệ.

```powershell
sqlcmd -S "tcp:<configured-host>,<configured-port>" -d "<owned-integration-db>" -U "<fixture-oracle-login>" -N -b -h -1 -W -w 1200 -f 65001 -i tools/ad-04a-live/oracle.sql -v RunTag="<tag>" LostOperation="<uuid>" RaceOperation="<uuid>"
```

Đối chiếu fingerprint, ID chứng từ, các ID dòng theo thứ tự, rowversion và số đếm journal. Chạy lại oracle sau recover phải giữ nguyên kết quả nghiệp vụ. Hàng `EXACT` chỉ ghi hàng journal của đúng hai operation được chỉ định.
