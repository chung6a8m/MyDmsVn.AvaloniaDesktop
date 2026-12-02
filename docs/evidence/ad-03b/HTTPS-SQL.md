# AD-03B — Kiểm chứng HTTPS và SQL

Cả hai probe chạy từ client commit sạch `0209526543c64ce0030265d202f492be7d386a57` ngày 02/12/2026. Locked restore với `NuGet.config` và Release build riêng cho mỗi probe, dùng `--artifacts-path` riêng, đạt 0 cảnh báo và 0 lỗi build. Hai fixture LocalDB riêng chạy cùng backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Lệnh AD-03B](../../../tools/ad-03b-live/README.md) · [Lệnh hồi quy Product](../../../tools/ad-03a-live/README.md).

## Môi trường

- Windows 11 x64 build 26300, SDK `10.0.404`, .NET và ASP.NET Core `10.0.15`, SQL Server 2019 Express LocalDB x64 `15.0.4382.1`. Client gọi Host Development qua chứng thư localhost được hệ điều hành tin cậy.
- Host DLL từ backend pin có SHA-256 `559fcb6c7a302ccb7fd889af40d7a10be662cf8c0751d9bb33dc3f47555aa2f9` và source archive SHA-256 `cdd9b9708a4974009eee8dfa9c107a4653fb4097595a0a3839e039cdc8da2269`. [Nguồn và đối chiếu artifact pin](../ad-03a/HTTPS-SQL.md).
- Từng fixture dùng DbUp 001–013, script pin 014–018 và checker pin xác nhận fingerprint schema18 `5f3d0b4a2cd9b904b8a48a1f6c3f2bbaefc2918d4e0af7d4b679e9716568451c`. Hai Host chạy WEB5, Desktop API, Master Write bắt buộc và `catalog-rowversion-v1`. SQL runtime và oracle dùng principal riêng, oracle chỉ đọc. Actor và dữ liệu đều tổng hợp.

## Customers, Warehouses và Employees

**33/33 ca**, 11 ca mỗi danh mục, 0 lỗi và 0 bỏ qua. Probe xác minh capability quảng bá đủ 12 Catalog kinds. Chín kind AD-03B thực thi qua HTTPS thật, với kết quả journal và rowversion của từng entity đối chiếu qua SQL. [Receipt](runs/0209526543c64ce0030265d202f492be7d386a57/https-sql.receipt.json) · [Danh sách ca](runs/0209526543c64ce0030265d202f492be7d386a57/https-sql.scenarios.json).

| Mốc | Customers | Warehouses | Employees | MasterWriteJournal | MasterWriteTerminalAudit | StockLedger |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Trước dispatch Customer | 1 | 3 | 1 | 0 | 0 | 0 |
| Sau dispatch, recover và thu hồi quyền Customer | 2 | 3 | 1 | 4 | 1 | 0 |
| Sau dispatch, recover và thu hồi quyền Warehouse | 2 | 4 | 1 | 8 | 2 | 0 |
| Sau dispatch, recover và thu hồi quyền Employee | 2 | 4 | 2 | 12 | 3 | 0 |

Mỗi bản ghi đúng mã thử ở phiên bản thắng xung đột, inactive và có rowversion 8 byte cùng trường riêng đúng contract. Oracle xác nhận một Create, hai Update, một SetActive và một terminal `CatalogConcurrencyConflict` cho mỗi loại. Stale editor bị từ chối trước khi gửi. Stale race trả HTTPS 409 và exact certified NOT_EXECUTED cho phép xác nhận trên baseline mới. Probe giả lập mất ACK tại client sau HTTPS 2xx. Qua tiến trình mới, actor khác và danh mục khác giữ nguyên pending; actor gốc settle exact COMMITTED và đọc lại cùng ID. Các lần phục hồi và thử thu hồi quyền giữ nguyên số đếm SQL.

Lookup theo ID đã lưu giữ loại và ID khi active, inactive hoặc thiếu bản ghi. Tìm kiếm lookup chỉ trả bản ghi active. Trong mỗi ca thu hồi quyền, actor tải danh mục rồi bị thu hồi riêng grant ghi ngay trong session đang mở. Client từ chối phát mutation mới và xác nhận grant ghi của danh mục khác còn hiệu lực. Lớp kiểm chứng này gồm API, Core, SQLite và backend SQL qua HTTPS.

## Hồi quy Product Catalog

**9/9 ca** trên cùng client SHA và một fixture sạch riêng, 0 lỗi và 0 bỏ qua. Ba kind Product thực thi qua HTTPS sau thay đổi phần codec và preflight dùng chung. Oracle xác nhận delta dispatch `(+1, +4, +1, 0)` theo thứ tự Products, MasterWriteJournal, MasterWriteTerminalAudit và StockLedger. Số đếm sau dispatch `(2, 4, 1, 0)` giữ nguyên qua recover và thu hồi quyền. [Receipt Product](runs/0209526543c64ce0030265d202f492be7d386a57/product-regression.receipt.json) · [Danh sách ca Product](runs/0209526543c64ce0030265d202f492be7d386a57/product-regression.scenarios.json).

## Đối chiếu trực tiếp theo mã thử và operation ID

Lượt chạy ngày 02/12/2026 để lại stdout và kết quả oracle dạng số đếm cùng cờ đối chiếu từng target. Sau review, oracle chỉ đọc được chạy lại lúc `12:16:43.1495769Z` trên fixture AD-03B gốc và `12:16:54.0005411Z` trên fixture Product gốc. Host đã dừng trong lần đọc bổ sung. Hai tệp kết quả dưới đây giữ kết quả SQL thực sự trả về ở lần đọc đó. Tệp stdout giữ các dòng `PASS` của probe lúc chạy HTTPS lúc 11:58 UTC. Các tệp đính kèm chuẩn hóa xuống dòng LF và manifest lưu SHA-256 trước và sau chuẩn hóa. [Manifest](runs/0209526543c64ce0030265d202f492be7d386a57/oracle-attachments.json).

| Fixture | Stdout probe gốc | Kết quả SQL đọc bổ sung |
| --- | --- | --- |
| AD-03B | [33 dòng](runs/0209526543c64ce0030265d202f492be7d386a57/https-sql.probe.stdout.txt) | [Mã thử, entity và operation rows](runs/0209526543c64ce0030265d202f492be7d386a57/https-sql.oracle-followup.txt) |
| Product regression | [9 dòng](runs/0209526543c64ce0030265d202f492be7d386a57/product-regression.probe.stdout.txt) | [Mã thử, entity và operation rows](runs/0209526543c64ce0030265d202f492be7d386a57/product-regression.oracle-followup.txt) |

| Danh mục | Mã thử tổng hợp | ID |
| --- | --- | ---: |
| Customer | `AD03B-CEE867B407` | 2 |
| Warehouse | `AD03B-8653E7DB05` | 4 |
| Employee | `AD03B-9916C8E12F` | 2 |
| Product | `AD03A-0695A3509C` | 2 |

Hàng `ENTITY` ghi loại, ID, mã, tên, cờ active, rowversion hex, số byte và cờ trường riêng khớp. Hàng `COMMITTED` ghi kind, operation ID, deployment epoch, actor ID tổng hợp, request target, result ID và expiry UTC. Hàng `TERMINAL` ghi kind, operation ID, epoch, actor, request target, reason code, decision ID và thời điểm quyết định UTC. Hàng `COUNTS` ghi số đếm Customers, Warehouses, Employees, Products, MasterWriteJournal, MasterWriteTerminalAudit và StockLedger.

Đối chiếu toàn bộ journal và terminal rows của hai fixture cho thấy mỗi loại có đúng một Create với request target null, hai Update và một SetActive cùng request target và result ID. Mỗi loại có một Update terminal riêng với reason `CatalogConcurrencyConflict` trên cùng target. Bốn entity đều inactive, rowversion dài 8 byte và cờ trường riêng khớp. Mốc hết hạn journal trừ 7 ngày theo [SQL của backend pin](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/src/MyDmsVn.Server.DbMigrator/Scripts/016_MasterWriteTerminal.sql#L29-L30) cùng các mốc quyết định terminal đều khớp khoảng chạy probe gốc. Phần API, Core, SQLite và hai probe giữ nguyên từ SHA đã chạy qua các commit sửa UI `cbd3205` và `9b8725c`.

Lệnh đọc chạy riêng trên hai LocalDB fixture gốc. `<isolated-instance>` và `<fixture-db>` trỏ về đúng fixture cần đọc. Nạp credential của principal oracle qua môi trường được bảo vệ. [Truy vấn chỉ đọc](runs/0209526543c64ce0030265d202f492be7d386a57/oracle-followup.sql).

```powershell
sqlcmd -S "(localdb)\<isolated-instance>" -d "<fixture-db>" -U vps04a_ci_oracle -C -b -h -1 -W -w 1200 -f 65001 -i oracle-followup.sql -o oracle-followup.txt
```
