# AD-02B — Probe HTTPS cho durable recovery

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

[Hồ sơ kiểm chứng](../../docs/evidence/ad-02b/README.md)
