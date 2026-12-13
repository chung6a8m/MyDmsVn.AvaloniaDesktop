# AD-04B — Probe HTTPS và SQL cho ghi sổ bán hàng

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Các ví dụ oracle dưới dùng `sqlcmd` ODBC với `-N`, endpoint/database/login lấy từ fixture receipt đã xác minh; đọc [quy tắc SQL TLS](../../docs/development/laptop-native.md#4-sql-native-và-vòng-đời-dữ-liệu), không thêm `-C` hoặc truyền mật khẩu trên command line.

Dùng Host Development theo [backend pin](../../backend-contract.lock.json), WEB5, Desktop API và SQL fixture tổng hợp riêng. Pha thông thường dùng tài khoản `vps04a_ci_writer` và `vps106a_ci_read` từ bootstrap của pin. SQL oracle chỉ cần SELECT trên `SalesReceipts`, `SalesReceiptLines`, `WebOperationJournal`, `StockLedger`, `StockValuationEntries` và `StockBalances`. Host bắt buộc dùng TLS localhost được hệ điều hành tin cậy.

Trước khi chạy, nhập và ghi sổ một Goods Receipt thật của fixture với số lượng **20.0000**, đơn giá vốn **2.5000**, cho đúng warehouse/product dùng trong probe. Kiểm bằng oracle thấy quantity/value **20.0000 / 50.0000**. Probe tạo Sales Draft gồm hai dòng trùng sản phẩm. Số lượng 2 giá bán 7 và dòng Gift số lượng 1 giá bán đã nhập 123. Posting đúng một lần cho doanh thu 14, giá vốn 7.5, lợi nhuận 6.5 và pool còn **17.0000 / 42.5000**. Mỗi lượt cần tag và thư mục SQLite thử mới.

| Biến | Giá trị |
| --- | --- |
| `AD04B_LIVE_FIXTURE` | `isolated-development-sql` |
| `AD04B_LIVE_ORIGIN` | HTTPS localhost, cổng riêng |
| `AD04B_LIVE_TAG` | `AD04B-` và 10 chữ số hex viết hoa |
| `AD04B_LIVE_JOURNAL` | Thư mục tuyệt đối riêng cho SQLite của lượt này |
| `AD04B_LIVE_PASSWORD`, `AD04B_LIVE_DENIED_PASSWORD` | Mật khẩu fixture của writer và reader |
| `VPS04A_LIVE_CUSTOMER_ID`, `VPS04A_LIVE_WAREHOUSE_ID`, `VPS04A_LIVE_EMPLOYEE_ID`, `VPS04A_LIVE_PRODUCT_ID` | ID tổng hợp xuất từ bootstrap |

Nạp credentials từ cấu hình được bảo vệ. Các pha dùng cùng origin, tag và thư mục SQLite.

```powershell
dotnet restore tools/ad-04b-live --locked-mode --configfile NuGet.config
dotnet build tools/ad-04b-live -c Release --no-restore
dotnet run --project tools/ad-04b-live -c Release --no-build --no-restore -- dispatch
dotnet run --project tools/ad-04b-live -c Release --no-build --no-restore -- recover
dotnet run --project tools/ad-04b-live -c Release --no-build --no-restore -- faults
```

- `dispatch` từ chối rowversion cũ, kiểm giao dịch SQLite đã giữ chỗ journal và lưu liên kết trong nháp trước HTTP, bỏ một ACK sau khi HTTPS trả 2xx và kiểm origin fence chặn lần gửi tiếp.
- `recover` dùng tiến trình mới. Actor khác không đọc được kết quả hoặc post, epoch sai nhận HTTP 409, actor và epoch đúng đọc COMMITTED. Probe kiểm tra cùng giao dịch lưu trạng thái Posted và rowversion vào nháp, xóa liên kết pending và giải phóng journal. Sales detail xác nhận giá vốn từ server. Đọc lại bằng exact identity cũ chỉ chạy GET recovery.
- `faults` dùng trigger SQLite trên fixture để gây lỗi khi ghi nháp. Probe xác nhận giao dịch rollback cả hai thay đổi trước dispatch, rồi kiểm ngắt trước khi chuyển request ra HTTPS. Ca thiếu tồn kho nhận 400 `ValidationError` / `SalesReceipt.InsufficientStock`. Ca cố ý bỏ bearer trên dây nhận 401, chỉ GET recovery được refresh, journal giữ đúng các yêu cầu chưa có kết quả terminal.

## Deadline trong lúc request chạy

Chạy thêm chế độ `timeout` với lock thật trên fixture riêng. Dùng kết nối quản trị của fixture để chạy [script giữ valuation gate](hold-valuation-gate.sql) trong một cửa sổ. Kết nối cần quyền xem waiter trong `sys.dm_tran_locks`. Sau khi bắt đầu script, dùng kết nối quản trị thứ hai kiểm `SELECT APPLOCK_TEST('public','MyDmsVn.InventoryValuation.v1','Shared','Session');`. Khi trả 0, chạy lệnh dưới đây ngay với bản probe đã build. Script chờ waiter SQL tối đa năm giây và báo `GATE_WAITER` khi bắt được. Timeout chỉ được xác nhận cho lượt có cả marker đó và PASS từ probe.

```powershell
dotnet run --project tools/ad-04b-live -c Release --no-build --no-restore -- timeout
```

Request timeout là hai giây và kết thúc trong khi SQL còn giữ gate. Script rollback transaction quản trị sau khi quan sát waiter. Probe kiểm origin vẫn có pending và lần đối soát không phát POST. Oracle sau khi script kết thúc phải thấy draft cùng stock và giá trị không đổi so với sau pha `faults`.

## Oracle chỉ đọc

Chạy [oracle](oracle.sql) trước dispatch và sau mỗi pha, với principal SELECT riêng. Dùng UUID của dòng `POST` cho đối chiếu dương tính, UUID 0 trước dispatch hoặc UUID từ các marker lỗi để tìm chính xác operation âm tính. Mật khẩu SQL nằm trong biến môi trường `SQLCMDPASSWORD`.

```powershell
sqlcmd -S "tcp:<configured-host>,<configured-port>" -d "<owned-integration-db>" -U "<fixture-oracle-login>" -N -b -h -1 -W -w 1000 -f 65001 -i tools/ad-04b-live/oracle.sql -v RunTag="<tag>" PostOperation="<uuid>" WarehouseId="<id>" ProductId="<id>"
```

`COUNT` có thứ tự Draft / Posted / Sales.Post COMMITTED / dòng stock ledger / dòng valuation. `EXACT` của pha dispatch phải khớp UUID, target, fingerprint và rowversion qua chứng từ; SQL đầu ra sau recover phải giống sau dispatch. Kết quả hết hạn WEB5 và terminal `NOT_EXECUTED` dùng vector contract. Fixture live giữ retention nguyên bản.
