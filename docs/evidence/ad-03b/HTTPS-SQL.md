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
