# AD-04B — Kiểm chứng HTTPS và SQL

**11/11 ca đạt, 0 lỗi, 0 bỏ qua** trên source client sạch `c93268455a1636d3bec687003ccdd2dc80c341b1`. Locked restore và Release build của probe trong output riêng đạt 0 cảnh báo, 0 lỗi. SHA-256 DLL probe `fd751b90c10e0b7f4d115ed1e979f6c25903141e96dc3190bc23182eddb61b54`. [Receipt, lệnh và hash tệp](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/receipt.json) · [Hướng dẫn tái hiện](../../../tools/ad-04b-live/README.md).

## Môi trường

- Windows 11 Home Single Language x64 build 26300, SDK 10.0.404, .NET và ASP.NET Core 10.0.15. Lượt thử dùng tag `AD04B-C6063A3803` ngày 02/12/2026 theo giờ Asia/Bangkok.
- Host Development build Release từ backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125` với `-p:Vps04Server=true -p:Vps06bMediator=true` và locked restore. SHA-256 DLL Host `e40e161c856f127c44b9dc43314947b23b6fbc9c16d5d7e847c47aff8e9372af`. SHA-256 source archive `c7f92b18f43f8ab30766173924074c4f4b5bb968f16ed7d370e0611e62f11158`. PAX comment của archive khớp đầy đủ backend pin. [Khóa backend](../../../backend-contract.lock.json).
- HTTPS localhost với chứng thư Development được hệ điều hành tin cậy. SQL Server 2019 Express LocalDB x64 15.0.4382.1 trong instance thử riêng. Fixture bootstrap của pin, chạy ngoài checkout client, dùng guard giới hạn đúng instance LocalDB thay vì guard CI container. DbUp 001–013, checker schema13, runtime principal giới hạn và oracle SELECT độc lập đều qua. WEB5 và Desktop API được bật cho Host thử, WEB6 giữ mặc định tắt.
- Số dư ban đầu của sản phẩm và kho thử là 20.0000 đơn vị, giá trị 50.0000. Stock ban đầu được tạo qua luồng Goods Receipt thật của backend. SQL fault giữ transaction lock trên valuation gate của fixture và dùng DMV để xác nhận waiter.

## Kết quả từng pha

| Pha | Đạt | Kết quả |
| --- | ---: | --- |
| Dispatch | 3/3 | Rowversion cũ bị chặn trước POST. SQLite có exact identity trước khi request được gửi. Handler bỏ ACK sau HTTPS 2xx và fence chặn lần bấm tiếp. [Stdout](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/dispatch.txt) |
| Recover | 3/3 | Tiến trình mới giữ correlation. Actor khác không thể đối soát hoặc ghi sổ, epoch sai nhận 409. Actor và epoch gốc đọc được exact COMMITTED và chi tiết Posted, kể cả đọc lại theo correlation cũ. Không phát POST. [Stdout](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/recover.txt) |
| Faults | 4/4 | Persistence lỗi chặn dispatch. Ngắt trước khi ra HTTPS giữ pending. Thiếu tồn kho trả HTTP 400 với `ValidationError` và `SalesReceipt.InsufficientStock`. Ca bỏ bearer nhận 401. GET recovery dùng refresh một lần và không gửi lại POST. [Stdout](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/faults.txt) |
| Timeout | 1/1 | Request qua HTTPS đã chờ lock trong SQL khi deadline client hết. SQLite giữ pending, chỉ thực hiện recovery và phiếu vẫn Draft. [Stdout](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/timeout.txt) · [Marker quan sát waiter SQL](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/fixture-gate.txt) |

## Oracle độc lập

| Mốc | Draft | Posted | Sales.Post COMMITTED | Ledger | Valuation | Số lượng / Giá trị |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| [Trước dispatch](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/oracle-before.txt) | 0 | 0 | 0 | 0 | 0 | 20.0000 / 50.0000 |
| [Sau dispatch](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/oracle-dispatch.txt) | 0 | 1 | 1 | 2 | 2 | 17.0000 / 42.5000 |
| [Sau recover](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/oracle-recover.txt) | 0 | 1 | 1 | 2 | 2 | 17.0000 / 42.5000 |
| [Sau faults](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/oracle-faults.txt) | 3 | 1 | 1 | 2 | 2 | 17.0000 / 42.5000 |
| [Sau timeout](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/oracle-timeout.txt) | 4 | 1 | 1 | 2 | 2 | 17.0000 / 42.5000 |

Kết quả SQL sau recover giống từng byte với sau dispatch. SQL đối chiếu operation ID, target, fingerprint và rowversion với kết quả HTTPS. Hai dòng của cùng sản phẩm giữ ID và thứ tự. Dòng thường và Gift xuất lần lượt 2.0000 và 1.0000 đơn vị, giảm giá trị tồn tương ứng 5.0000 và 2.5000. Dòng Gift có doanh thu 0.0000. Backend trả tổng doanh thu 14.0000, giá vốn 7.5000 và lợi nhuận 6.5000. Bốn tra cứu âm tính theo UUID riêng không có operation row. [Kết quả exact lookup](runs/c93268455a1636d3bec687003ccdd2dc80c341b1/negative-exact.txt) · [Truy vấn oracle](../../../tools/ad-04b-live/oracle.sql).

`RESULT_EXPIRED` và certified `NOT_EXECUTED` có bằng chứng Core/API từ fixture contract. Lượt HTTPS/SQL giữ nguyên retention của pin và không tạo cutoff nhân tạo. Bằng chứng native/Headless và CI ghi ở [hồ sơ tổng](README.md).

## Lượt chạy lại sau review F13-01 và F13-02

Source sạch 3470d208c34ca2886350adc46588d09a4778d993 đạt **11/11**, 0 lỗi và 0 bỏ qua. Probe và client cùng dùng giao dịch ghép của nháp và journal. Khi trigger SQLite cố ý báo lỗi tại lúc ghi nháp, transaction rollback cả nháp lẫn phần giữ slot, số POST bằng 0. Lượt phục hồi bằng tiến trình mới lưu được bản Posted và rowversion của receipt trong cùng commit với xóa đúng slot. [Receipt, lệnh và hash log](runs/3470d208c34ca2886350adc46588d09a4778d993/receipt.json).

Backend pin, Kestrel Development, Windows 11 x64 build 26300, SDK 10.0.404 và SQL LocalDB x64 schema13 giữ như mục môi trường. Lượt dùng seed thử AD04B-70B4100C42. Oracle đo tồn 20.0000 / 50.0000 trước khi gửi và 17.0000 / 42.5000 sau đúng một lần ghi sổ, với hai dòng ledger và hai dòng valuation. Log oracle sau dispatch và recover giống từng byte. [Sau dispatch](runs/3470d208c34ca2886350adc46588d09a4778d993/oracle-dispatch.txt) · [Sau recover](runs/3470d208c34ca2886350adc46588d09a4778d993/oracle-recover.txt) · [Sau timeout](runs/3470d208c34ca2886350adc46588d09a4778d993/oracle-timeout.txt).
