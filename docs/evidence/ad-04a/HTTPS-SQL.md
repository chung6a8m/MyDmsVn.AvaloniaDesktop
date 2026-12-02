# AD-04A — Kiểm chứng HTTPS và SQL

**7/7 ca đạt, 0 lỗi, 0 bỏ qua** trên commit client sạch `a112cf459445898ba71922302101b0d78c6f3658` ngày 02/12/2026 từ 13:37:59 đến 13:38:08 UTC. Locked restore và Release build dùng `--artifacts-path` riêng, 0 cảnh báo và 0 lỗi. Probe SHA-256 `4e472fd6d2886c8330ae7d46db1d6e5b9d2f3d5ef0fd81ee4ada1d9be20b5557`. [Receipt, lệnh và hash các tệp](runs/a112cf459445898ba71922302101b0d78c6f3658/receipt.json) · [Hướng dẫn probe](../../../tools/ad-04a-live/README.md).

## Môi trường

- Windows 11 x64 build 26300, SDK 10.0.404, .NET và ASP.NET Core 10.0.15, SQL Server 2019 Express LocalDB x64 15.0.4382.1.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Host DLL SHA-256 `559fcb6c7a302ccb7fd889af40d7a10be662cf8c0751d9bb33dc3f47555aa2f9`, source archive SHA-256 `cdd9b9708a4974009eee8dfa9c107a4653fb4097595a0a3839e039cdc8da2269`. [Nguồn và đối chiếu artifact pin](../ad-03a/HTTPS-SQL.md).
- Development HTTPS localhost với chứng thư được hệ điều hành tin cậy. Fixture LocalDB riêng, DbUp 001–013 và schema18, WEB5, SQL runtime riêng và principal oracle chỉ đọc. Lượt chạy dùng dữ liệu tổng hợp tag `AD04A-7CD8040A37` và thư mục SQLite client mới. SQL đếm nháp và journal theo tag và đếm tồn kho trên toàn fixture.

## Các pha

| Pha | Đạt | Bằng chứng |
| --- | ---: | --- |
| Dispatch | 4/4 | Hai nháp, chiều tới/lùi của keyset, duplicate/Gift cùng decimal chính xác, reorder/delete giữ ID, từ chối stale trước dispatch, mất ACK mô phỏng sau HTTPS 2xx và giữ pending trong SQLite. [Stdout](runs/a112cf459445898ba71922302101b0d78c6f3658/dispatch.txt) |
| Recover | 2/2 | Tiến trình mới giữ snapshot, actor khác bị fence, actor gốc đối soát đúng COMMITTED qua một readback, áp dụng baseline và không phát mutation. [Stdout](runs/a112cf459445898ba71922302101b0d78c6f3658/recover.txt) |
| Race | 1/1 | Client mô phỏng thiết bị khác cập nhật sau preflight. Server trả 409 cho lần thua, client giữ pending với đúng operation ID và không gửi lại. [Stdout](runs/a112cf459445898ba71922302101b0d78c6f3658/race.txt) |

## Oracle SQL chỉ đọc

| Mốc | Nháp | Dòng | Create COMMITTED | Update COMMITTED | StockLedger | Valuation |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| [Trước dispatch](runs/a112cf459445898ba71922302101b0d78c6f3658/oracle-before.txt) | 0 | 0 | 0 | 0 | 0 | 0 |
| [Sau dispatch](runs/a112cf459445898ba71922302101b0d78c6f3658/oracle-dispatch.txt) | 2 | 4 | 2 | 2 | 0 | 0 |
| [Sau recover](runs/a112cf459445898ba71922302101b0d78c6f3658/oracle-recover.txt) | 2 | 4 | 2 | 2 | 0 | 0 |
| [Sau race](runs/a112cf459445898ba71922302101b0d78c6f3658/oracle-race.txt) | 2 | 4 | 2 | 3 | 0 | 0 |

Oracle đối chiếu đúng operation mất ACK theo UUID, target và fingerprint. Các hàng SQL sau recover khớp nguyên với sau dispatch. Chứng từ ID 7 khớp với kết quả HTTPS ở thứ tự dòng 18, 16, 20 và rowversion 8 byte `0000000000021B11`. Gift đứng đầu giữ số lượng 2.0000, đơn giá 3.0000, thành tiền 0.0000. Sau race, rowversion thắng là `0000000000023A51`. Operation thua không có hàng journal và client vẫn giữ pending theo chính sách WEB5. [Truy vấn oracle](../../../tools/ad-04a-live/oracle.sql).

Lượt chạy kiểm chứng API, Core, SQLite và backend SQL qua TLS. Evidence native và Headless nằm trong [hồ sơ AD-04A](README.md).
