# AD-02A — Probe HTTPS với backend Development

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Chạy probe từ repository root với SDK ghim. Chuẩn bị Host đúng backend pin trong `backend-contract.lock.json`, bind HTTPS loopback bằng certificate localhost đã được máy tin cậy và kết nối database SQL tổng hợp schema13 qua principal runtime giới hạn. Host bật WEB5 và Desktop API cho instance thử riêng. Dùng hai tài khoản đã seed gồm superuser thử nghiệm và tài khoản chỉ có quyền đọc Catalog Products. Seed một sản phẩm có mã riêng để bộ lọc trả đúng một dòng. Quyền và local profile được kiểm tra từ kết quả Host.

Truyền các biến môi trường qua tiến trình thử riêng.

| Biến | Giá trị |
| --- | --- |
| `AD02A_LIVE_ORIGIN` | Canonical HTTPS loopback origin của Host Development |
| `AD02A_LIVE_ADMIN_USERNAME` | Superuser tổng hợp có quyền đọc, ghi và post Sales |
| `AD02A_LIVE_ADMIN_PASSWORD` | Mật khẩu tổng hợp cho lần thử |
| `AD02A_LIVE_CATALOG_USERNAME` | Tài khoản tổng hợp có quyền đọc Catalog Products, thiếu quyền Sales |
| `AD02A_LIVE_CATALOG_PASSWORD` | Mật khẩu tổng hợp cho lần thử |
| `AD02A_LIVE_PRODUCT_CODE` | Mã sản phẩm đã seed |

```powershell
dotnet restore tools/ad-02a-live/Probe.csproj --locked-mode --configfile NuGet.config
dotnet run --project tools/ad-02a-live/Probe.csproj -c Release --no-restore
```

Để chạy thêm ca refresh, đặt `MYDMSVN_WEB_ACCESS_LIFETIME_MINUTES=1` trên Host trước khi chạy và thêm `-- --exercise-refresh` vào cuối lệnh `dotnet run`. Probe chờ 95 giây để bearer và khoảng dung sai 30 giây của Host hết hạn, sau đó mở đồng thời hai lượt đọc bằng adapter sản phẩm. Kết quả của cả hai lượt phải khớp bản ghi, snapshot quyền phải tải lại trong cùng session generation. Probe in tên ca, số ca và mã trạng thái HTTP khi thất bại. Ghi SHA của client/backend, SHA-256 DLL, engine, TLS và receipts vào hồ sơ kiểm chứng.

[Hồ sơ AD-02A](../../docs/evidence/ad-02a/README.md)
