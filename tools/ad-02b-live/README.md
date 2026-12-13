# AD-02B — Probe HTTPS cho durable recovery

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Dùng Host Development đúng commit trong [backend pin](../../backend-contract.lock.json) và cơ sở SQL tổng hợp schema13. Dùng chứng thư localhost được hệ điều hành tin cậy, principal runtime giới hạn và user SQL chỉ đọc để đối chiếu. Probe chỉ chấp nhận HTTPS localhost có cổng riêng, marker fixture và đường dẫn journal thử. Dùng thư mục journal mới cho mỗi cặp lệnh. Cả hai tiến trình cần cùng đường dẫn. Probe giữ lại journal của ca 404. Ca riêng `blocked` cần một thư mục mới khác, tạo một tệp thử hỏng bằng CreateNew và kiểm tra zero POST.

| Biến | Giá trị |
| --- | --- |
| AD02B_LIVE_FIXTURE | isolated-development-sql |
| AD02B_LIVE_ORIGIN | HTTPS origin của fixture, ví dụ https://localhost:50443 |
| AD02B_LIVE_JOURNAL | Thư mục tuyệt đối dành riêng cho journal thử |
| VPS04A_LIVE_PASSWORD / VPS04A_LIVE_DENIED_PASSWORD | Mật khẩu riêng cho hai actor tổng hợp do bootstrap sinh |
| VPS04A_LIVE_CUSTOMER_ID / VPS04A_LIVE_WAREHOUSE_ID / VPS04A_LIVE_EMPLOYEE_ID / VPS04A_LIVE_PRODUCT_ID | ID seed từ bootstrap |

```powershell
dotnet restore tools/ad-02b-live --locked-mode --configfile NuGet.config
dotnet build tools/ad-02b-live -c Release --no-restore
dotnet run --project tools/ad-02b-live -c Release --no-build --no-restore -- dispatch
dotnet run --project tools/ad-02b-live -c Release --no-build --no-restore -- recover
```

Probe thực sự gửi một Sales.Create đến Host. Handler thử nhận thành công qua HTTPS rồi bỏ ACK trước khi adapter đọc được. Tiến trình kế tiếp thử actor khác, đọc kết quả exact với actor gốc rồi kiểm tra một intent chưa thấy trên server. Dùng oracle SQL độc lập so số lượng SalesReceipts, SalesReceiptLines, WebOperationJournal và StockLedger trước và sau. Chênh đích cho một cặp là +1, +2, +1, 0. Để kiểm tra dừng tiến trình sau ACK, thay `dispatch` bằng `abort` trên một journal mới. Kiểm tra exit code 42 và chạy tiếp `recover` trên cùng journal. Ghi kết quả tổng hợp, tránh in credentials, nội dung hồ sơ hoặc nhật ký thô.

## WEB4 xuyên nâng cấp

Dùng cùng fixture localhost và biến môi trường ở trên. Kiểm SHA256 của Host từ backend pin, xác nhận database Development tổng hợp và principal SQL chỉ đọc, rồi chạy `dotnet dev-certs https --check --trust`. Pha WEB4 cần Host có WEB4 status và Desktop API, ví dụ cấu hình Development WEB5 với WEB6 tắt. Đặt `AD02B_LIVE_JOURNAL` thành thư mục tuyệt đối mới và dùng cùng đường dẫn cho hai tiến trình.

```powershell
dotnet run --project tools/ad-02b-live -c Release --no-build --no-restore -- web4-dispatch
dotnet run --project tools/ad-02b-live -c Release --no-build --no-restore -- web4-recover
```

`web4-dispatch` là writer riêng của harness. Writer dùng v1 context có xác thực, ghi journal schema 1 rồi gửi đúng một Sales.Create qua HTTPS. Writer xác nhận HTTP 200 và chủ động bỏ body trước khi xử lý kết quả để giữ identity unresolved. `web4-recover` chạy resolver của client trên journal đó. Resolver phải giữ fence với actor khác và fingerprint sai. Với identity chính xác, resolver đọc v1 context và v1 status rồi settle mà không gửi yêu cầu ghi nghiệp vụ. Ca master-write xác minh việc giữ chỗ trên cùng journal bằng protocol mới trước và sau settlement.

Dùng [oracle SQL chỉ đọc](upgrade-oracle.sql) trước dispatch với UUID 0, sau dispatch và sau recover với UUID của journal schema 1. Lấy UUID từ journal bằng lượt đọc SQLite chỉ đọc trước recover. Dùng `SQLCMDPASSWORD` cho principal oracle. Oracle trả số đếm bốn bảng và dòng exact identity của thao tác đã commit để đối chiếu actor, epoch, fingerprint, kind, disposition và kết quả. Hai lần đọc sau dispatch và recover phải giống nhau. [Hồ sơ WEB4 và WEB5 của AD-07A](../../docs/evidence/ad-07a/README.md#https-và-sql).

[Hồ sơ kiểm chứng](../../docs/evidence/ad-02b/README.md)
