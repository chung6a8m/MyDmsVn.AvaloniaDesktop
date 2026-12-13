# AD-05B — Probe Inventory qua HTTPS và SQL

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Các ví dụ oracle dưới dùng `sqlcmd` ODBC với `-N`, endpoint/database/login lấy từ fixture receipt đã xác minh; đọc [quy tắc SQL TLS](../../docs/development/laptop-native.md#4-sql-native-và-vòng-đời-dữ-liệu), không thêm `-C` hoặc truyền mật khẩu trên command line.

Dùng Kestrel Development đúng [backend pin](../../backend-contract.lock.json), HTTPS localhost có chứng thư được hệ điều hành tin cậy, WEB5 và Desktop API bật, WEB6 tắt. Dùng riêng fixture SQL tổng hợp schema13 từ bootstrap của pin. Cần một sản phẩm có số dư ở ít nhất hai kho, có ít nhất hai dòng thẻ kho cho kho được chọn và tổng số dòng theo mỗi truy vấn dưới 200. Có thể tạo số dư thử qua [probe Goods Receipt AD-05A](../ad-05a-live/README.md) tại kho thứ hai trước baseline. Dùng timestamp thật từ ledger để kiểm biên đến một tick.

| Biến | Giá trị |
| --- | --- |
| `AD05B_LIVE_FIXTURE` | `isolated-development-sql` |
| `AD05B_LIVE_ORIGIN` | HTTPS localhost, cổng riêng |
| `AD05B_LIVE_WRITER_PASSWORD` | Mật khẩu thử của `vps04a_ci_writer` từ bootstrap |
| `AD05B_LIVE_READER_PASSWORD` | Mật khẩu thử của `vps04a_ci_denied` từ bootstrap |
| `VPS04A_LIVE_WAREHOUSE_ID`, `VPS04A_LIVE_PRODUCT_ID` | ID tổng hợp dương từ bootstrap |
| `AD05B_LIVE_ORACLE` | Đường dẫn tuyệt đối đến kết quả SELECT mới nhất |
| `AD05B_LIVE_BASELINE_ORACLE` | Đường dẫn tuyệt đối đến kết quả SELECT trước Post, dùng cho `after-post` |

```powershell
dotnet restore tools/ad-05b-live --locked-mode --configfile NuGet.config
dotnet build tools/ad-05b-live -c Release --no-restore
dotnet run --project tools/ad-05b-live -c Release --no-build --no-restore -- baseline
```

Tạo kết quả sổ kho từ [oracle SQL](oracle.sql) với principal chỉ có SELECT, dùng mật khẩu qua biến môi trường `SQLCMDPASSWORD`. Hai lần chạy dùng cùng một kho/sản phẩm và lưu hai tệp UTF-8 riêng. Oracle tính bình quân đối chiếu với Q/V tổng hợp trong miền decimal(18,4) của fixture.

```powershell
sqlcmd -S "tcp:<configured-host>,<configured-port>" -d "<owned-integration-db>" -U "<fixture-oracle-login>" -N -b -h -1 -W -w 3000 -f 65001 -i tools/ad-05b-live/oracle.sql -v WarehouseId="<id>" ProductId="<id>" -o "<oracle-file>"
```

1. Chạy `baseline` khi actor thử `vps04a_ci_denied` chưa được cấp quyền Inventory. Đối chiếu bộ lọc ID/tìm kiếm, thứ tự, số lượng, chi phí, hai trang liền nhau, trang rỗng ngoài biên và kích thước tối đa 200 cho cả hai API. Đổi actor cùng origin để xác nhận HTTP 403 từ server.
2. Chạy `dispatch` rồi `recover` theo hướng dẫn AD-05A trên đúng kho/sản phẩm tổng hợp, dùng tag và journal mới. Chụp SQL lần hai, chỉ định cả hai kết quả oracle và chạy probe Inventory với đối số `after-post`. Probe đối chiếu chênh lệch `3.0001` đơn vị, `7.5003` giá trị và một biến động ở thời điểm Post.
3. Trong fixture riêng, dùng principal quản trị để thêm duy nhất quyền trực tiếp `Inventory.StockCard.Read` cho `vps04a_ci_denied`. Chạy probe với đối số `card-only`. Xóa quyền vừa thêm trong khối cleanup, sau đó chạy `revoked` bằng cùng actor. Dùng Host Development với permission cache tắt hoặc khởi động lại Host thử sau mỗi thay đổi quyền trực tiếp. Grant này thuộc riêng fixture SQL, ngoài probe đọc Inventory.

Probe dùng cùng `SessionClient` và codec với desktop. Kết quả UI về thay đổi bộ lọc, đổi phiên, và refresh sau Post thuộc Headless. Lưu riêng log Inventory, log chuẩn bị chứng từ, hai kết quả oracle, commit SHA và hash artifact. Log chỉ chứa dữ liệu tổng hợp và mã lỗi đã chọn.
