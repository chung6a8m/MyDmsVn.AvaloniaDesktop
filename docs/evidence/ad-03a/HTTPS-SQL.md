# AD-03A — Kiểm chứng HTTPS và SQL

Đã chạy từ implementation commit `ab769f65a53d9a9de4273e96dd37eaa10ae1598a` với locked restore và Release build riêng của [probe](../../../tools/ad-03a-live/README.md). Locked restore và Release build dùng thư mục output riêng qua tham số `--artifacts-path`. Kết quả **9/9** ca, 0 lỗi và 0 bỏ qua. [Receipt máy đọc](https-sql.receipt.json) · [Danh sách ca](https-sql.scenarios.json).

## Môi trường và nguồn

- Windows x64 build 26300, SDK `10.0.404`, .NET và ASP.NET Core `10.0.15`, SQL Server 2019 Express LocalDB x64 `15.0.4382.1`. Host chạy Development qua chứng thư localhost được hệ điều hành tin cậy. Kết nối từ Host tới LocalDB fixture dùng `Encrypt=True;TrustServerCertificate=True`.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, Host DLL SHA-256 `1091e9a81e2b43d13f1c9bb5737c1c4fc6574d7e98b01f2a9550b45ff36de87f`. Source archive SHA-256 `cdd9b9708a4974009eee8dfa9c107a4653fb4097595a0a3839e039cdc8da2269`, PAX metadata ghi đúng pin. Đối chiếu byte nguyên bản của 22/22 file trích xuất gồm migration 001–018, hai script grant và hai file composition của Host. Manifest SHA-256 `68eec510b78a47e90a0a0ad55921e0584b40fdcdca78632b2481cc728d3bbe1b`.
- LocalDB instance mới dùng bản sao bootstrap bên ngoài workspace. Guard chỉ nhận đúng instance riêng với Windows integrated auth cho bước provisioning. DbUp dùng nguyên engine/script 001–013. Bootstrap thử áp dụng 014–018 theo từng transaction từ các SQL gốc, cập nhật journal `SchemaVersions` và xác minh nguyên checker của pin. Fingerprint schema18 `5F3D0B4A2CD9B904B8A48A1F6C3F2BBAEFC2918D4E0AF7D4B679E9716568451C`. Host source và SQL migration giữ nguyên.
- Host localhost dùng WEB5, Desktop API, Master Write và `catalog-rowversion-v1`. Kiểm principal runtime giới hạn và oracle chỉ đọc 19 bảng. Ca thu hồi quyền thay grant của đúng một actor tổng hợp trong fixture. Không dùng cấu hình hoặc dữ liệu của deployment khác.

## Kết quả oracle

| Mốc | Products | MasterWriteJournal | MasterWriteTerminalAudit | StockLedger |
| --- | ---: | ---: | ---: | ---: |
| Trước khi gửi | 2 | 4 | 1 | 0 |
| Sau khi gửi | 3 | 8 | 2 | 0 |
| Sau khi mở lại và đối soát | 3 | 8 | 2 | 0 |
| Trước và sau thu hồi quyền | 3 | 8 | 2 | 0 |

Oracle kiểm sản phẩm ở đúng phiên bản của editor thắng và đã chuyển trạng thái inactive. Journal chứa đúng một Create, hai Update và một SetActive cho ID đó. Server giữ một terminal CatalogConcurrencyConflict cho Update thua. Lần bấm tiếp sau lost ACK giữ nguyên identity và không phát mutation mới. Tiến trình mới giữ fence với actor khác, đọc exact COMMITTED với actor gốc rồi đọc lại sản phẩm. Thu hồi grant sau khi actor đã đọc và được xác nhận có quyền ghi dẫn đến từ chối dưới cùng session, với zero mutation và journal rỗng.

Lượt này kiểm client Core/API và SQLite qua HTTPS cùng oracle SQL. UI native và package dùng hồ sơ riêng. Ca mất ACK mô phỏng tại client sau khi nhận HTTPS 2xx; backend commit và SQL được đối chiếu độc lập.

## Lượt chạy lại trên commit sửa review vòng 1

Client HEAD sạch `c7d756cdb8bfd46ea2fc33c5877e944200f50bb7` chạy lại bằng locked restore và Release build của probe ở thư mục output riêng. Kết quả **9/9** ca, 0 lỗi và 0 bỏ qua. [Receipt](runs/c7d756cdb8bfd46ea2fc33c5877e944200f50bb7/https-sql.receipt.json) · [Danh sách ca](runs/c7d756cdb8bfd46ea2fc33c5877e944200f50bb7/https-sql.scenarios.json).

| Mốc | Products | MasterWriteJournal | MasterWriteTerminalAudit | StockLedger |
| --- | ---: | ---: | ---: | ---: |
| Trước khi gửi | 1 | 0 | 0 | 0 |
| Sau khi gửi | 2 | 4 | 1 | 0 |
| Sau khi mở lại và đối soát | 2 | 4 | 1 | 0 |
| Trước và sau thu hồi quyền | 2 | 4 | 1 | 0 |

Lượt này dùng fixture LocalDB mới và build lại Host từ cùng backend pin. Host DLL SHA-256 `559fcb6c7a302ccb7fd889af40d7a10be662cf8c0751d9bb33dc3f47555aa2f9`, probe SHA-256 `5489a9cbf2b35ffde52d54237cf4ae1c2564ab7ebe813ea6d65f217213992910`. Oracle kiểm cùng schema18 fingerprint và các bất biến trên đúng sản phẩm thử. Tệp receipt được sao chép nguyên byte, SHA-256 `8789ef2b63dfdd805efd455bb9e37c88bbccef211064c05e0d5655eb01cdeb91`. Danh sách ca SHA-256 `64ba9a34e4362693fdd5342baa9709ec9f9245172f3aaa61ac8e1a67b9e142ca`.

## Lượt chạy lại trên commit sửa review vòng 2

Client HEAD sạch `d4d685211f66ebe71a2869aa77b6445d5e98582a` chạy lại locked restore và Release build của probe ở thư mục output riêng, 0 cảnh báo và 0 lỗi build. Kết quả **9/9** ca, 0 lỗi và 0 bỏ qua. [Receipt](runs/d4d685211f66ebe71a2869aa77b6445d5e98582a/https-sql.receipt.json) · [Danh sách ca](runs/d4d685211f66ebe71a2869aa77b6445d5e98582a/https-sql.scenarios.json).

| Mốc | Products | MasterWriteJournal | MasterWriteTerminalAudit | StockLedger |
| --- | ---: | ---: | ---: | ---: |
| Trước khi gửi | 1 | 0 | 0 | 0 |
| Sau khi gửi | 2 | 4 | 1 | 0 |
| Sau khi mở lại và đối soát | 2 | 4 | 1 | 0 |
| Trước và sau thu hồi quyền | 2 | 4 | 1 | 0 |

Lượt này dùng database tổng hợp mới và cùng Host từ backend pin. Host DLL SHA-256 `559fcb6c7a302ccb7fd889af40d7a10be662cf8c0751d9bb33dc3f47555aa2f9`, probe SHA-256 `1b4245a71619f24ec1fcb5886a95032b55cfd0a4c0915a581c5485a8338c4bdf`. Oracle đối chiếu đúng schema18 fingerprint và bất biến của sản phẩm thử. Receipt SHA-256 `6038975a00ff278217ea69ba4f2a1b0bf5b2fdaf7c119eb87a8ec4771d78f204`. Danh sách ca SHA-256 `64ba9a34e4362693fdd5342baa9709ec9f9245172f3aaa61ac8e1a67b9e142ca`. Các race của UI khi SQLite đã settle và phiên bị thu hồi nằm trong suite Avalonia Headless.

## Lượt chạy lại trên commit sửa review vòng 3

Client HEAD sạch `aec8d9f2f48d4c90274a1704af2797159cf6aca3` chạy lại locked restore và Release build của probe ở thư mục output riêng, 0 cảnh báo và 0 lỗi build. Kết quả **9/9** ca, 0 lỗi và 0 bỏ qua. [Receipt](runs/aec8d9f2f48d4c90274a1704af2797159cf6aca3/https-sql.receipt.json) · [Danh sách ca](runs/aec8d9f2f48d4c90274a1704af2797159cf6aca3/https-sql.scenarios.json).

| Mốc | Products | MasterWriteJournal | MasterWriteTerminalAudit | StockLedger |
| --- | ---: | ---: | ---: | ---: |
| Trước khi gửi | 1 | 0 | 0 | 0 |
| Sau khi gửi | 2 | 4 | 1 | 0 |
| Sau khi mở lại và đối soát | 2 | 4 | 1 | 0 |
| Trước và sau thu hồi quyền | 2 | 4 | 1 | 0 |

Lượt này dùng database tổng hợp mới và cùng Host từ backend pin. Host DLL SHA-256 `559fcb6c7a302ccb7fd889af40d7a10be662cf8c0751d9bb33dc3f47555aa2f9`, probe SHA-256 `6fd6bfd432bf8c2d29cfb8a354fa34b9f0a94c4156e6a354de43828696321cf4`. Oracle đối chiếu schema18 fingerprint và bất biến của sản phẩm thử. Receipt SHA-256 `9b79ef135b2305800c469829805f7d1faa071cb442c99338d64b225e0a29e582`. Danh sách ca SHA-256 `64ba9a34e4362693fdd5342baa9709ec9f9245172f3aaa61ac8e1a67b9e142ca`. Các ca F10-05 về làm mới quyền và trạng thái nút ghi nằm trong suite Avalonia Headless.
