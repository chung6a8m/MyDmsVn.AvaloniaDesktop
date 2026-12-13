# AD-05A — Probe HTTPS và SQL cho phiếu nhập

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Các ví dụ oracle dưới dùng `sqlcmd` ODBC với `-N`, endpoint/database/login lấy từ fixture receipt đã xác minh; đọc [quy tắc SQL TLS](../../docs/development/laptop-native.md#4-sql-native-và-vòng-đời-dữ-liệu), không thêm `-C` hoặc truyền mật khẩu trên command line.

Dùng Kestrel Development từ [backend pin](../../backend-contract.lock.json), HTTPS localhost với chứng thư đã được OS tin cậy, WEB5 và Desktop API bật, WEB6 tắt. Dùng database tổng hợp dành riêng cho kiểm thử, tài khoản writer từ bootstrap của pin và kết nối oracle chỉ có SELECT. Ghi môi trường, hash artifact và provenance của fixture trong hồ sơ mỗi lượt.

| Biến | Giá trị |
| --- | --- |
| `AD05A_LIVE_FIXTURE` | `isolated-development-sql` |
| `AD05A_LIVE_ORIGIN` | HTTPS localhost, cổng riêng |
| `AD05A_LIVE_TAG` | `AD05A-` và 10 chữ số hex viết hoa |
| `AD05A_LIVE_JOURNAL` | Thư mục SQLite tuyệt đối mới, dùng chung cho hai tiến trình |
| `AD05A_LIVE_PASSWORD`, `AD05A_LIVE_DENIED_PASSWORD` | Mật khẩu fixture của `vps04a_ci_writer` và `vps106a_ci_read` |
| `VPS04A_LIVE_WAREHOUSE_ID`, `VPS04A_LIVE_EMPLOYEE_ID`, `VPS04A_LIVE_PRODUCT_ID` | ID tổng hợp từ bootstrap |

```powershell
dotnet restore tools/ad-05a-live --locked-mode --configfile NuGet.config
dotnet build tools/ad-05a-live -c Release --no-restore
dotnet run --project tools/ad-05a-live -c Release --no-build --no-restore -- dispatch
dotnet run --project tools/ad-05a-live -c Release --no-build --no-restore -- recover
```

Chạy [oracle SQL](oracle.sql) trước `dispatch`, sau `dispatch` và sau `recover`. Dùng SQLCMDPASSWORD cho principal SELECT riêng.

```powershell
sqlcmd -S "tcp:<configured-host>,<configured-port>" -d "<owned-integration-db>" -U "<fixture-oracle-login>" -N -b -h -1 -W -w 1000 -f 65001 -i tools/ad-05a-live/oracle.sql -v RunTag="<tag>" WarehouseId="<id>" ProductId="<id>"
```

Pha `dispatch` chặn sản phẩm trùng trước khi gửi, tạo và cập nhật nháp thật, kiểm rowversion cũ, kiểm phân trang offset và bỏ ACK sau một HTTPS POST đã thành công. Handler đối chiếu journal và nháp trên đĩa ngay trước mỗi mutation. Pha `recover` khởi động tiến trình mới với cùng dữ liệu cục bộ, kiểm exact WEB5 và đọc lại chứng từ cùng thẻ kho qua quyền hiện tại.

Oracle phải thấy một operation COMMITTED cho mỗi loại Receipt.Create, Receipt.Update, Receipt.Post, cùng UUID và fingerprint trong probe. Stock và valuation tăng đúng một lần với `3.0001` đơn vị và `7.5003` giá trị. Sau recovery, các hàng SQL phải giống sau dispatch. Nhãn Posted và rowversion đã đổi được đối chiếu từ GET chi tiết và SQL.
