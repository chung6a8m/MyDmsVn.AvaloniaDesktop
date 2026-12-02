# AD-02A — Kiểm chứng HTTPS và SQL Development

- Source client của adapter `7037958779e36c8aa74501959aaf5e2d81a33aef`.
- Source backend `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Native Host chạy từ build Release với dependency lock của backend tại pin.
- Windows 11 Home Single Language x64, build 26300. .NET SDK 10.0.404, runtime .NET và ASP.NET Core 10.0.15. SQL Server 2019 Express LocalDB x64, engine 15.0.4382.1.
- Development Host bind HTTPS loopback, dùng chứng thư `localhost` đã được máy tin cậy. Adapter chạy với kiểm tra chứng thư mặc định. Kết nối nội bộ Host–SQL của fixture dùng LocalDB riêng và `Encrypt=True;TrustServerCertificate=True`. SQL TLS với CA riêng hoặc logon vào môi trường triển khai nằm ngoài lượt này.

## Chuẩn bị backend và fixture

1. Từ `src/MyDmsVn.Server.AspNetCoreHost` trong checkout backend tại pin, dùng các tham số graph mà workflow upstream yêu cầu.

   ```powershell
   dotnet restore MyDmsVn.Server.AspNetCoreHost.csproj --locked-mode --configfile ../../NuGet.config -p:Vps04Server=true -p:Vps06bMediator=true
   dotnet build MyDmsVn.Server.AspNetCoreHost.csproj -c Release --no-restore -p:Vps04Server=true -p:Vps06bMediator=true
   dotnet dev-certs https --check --trust
   ```

2. Tạo một LocalDB instance tên riêng `Ad02aVerify_<10 hex>` từ SQL Server 2019. Dùng bản sao bootstrap upstream `tests/MyDmsVn.Vps04a.SqlBootstrap` trong thư mục tạm, giữ nguyên DbUp engine, 13 scripts, SQL grants và seed. Bản sao dùng guard cho đúng LocalDB instance riêng với Windows integrated auth ở kết nối chuẩn bị `master`. Fixture database đổi tên thành `Ad02a_ReadOnlySynthetic`. Kết nối runtime và oracle của fixture tắt Integrated Security để dùng hai SQL logins giới hạn mà bootstrap tạo. Chuẩn bị và đối chiếu đều nằm trên instance mới đó, không dùng cài đặt SQL chung. [Bootstrap tại backend pin](https://github.com/chung6a8m/MyDmsVn-Vps/tree/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/tests/MyDmsVn.Vps04a.SqlBootstrap).
3. Chạy `dotnet restore <bootstrap-project> -p:Vps04Server=true --force-evaluate --configfile ../../NuGet.config` và `dotnet build <bootstrap-project> -p:Vps04Server=true -c Release -f net10.0 --no-restore -warnaserror`. Lệnh `dotnet run --project <bootstrap-project> -p:Vps04Server=true -c Release -f net10.0 --no-build --no-restore -- provision-isolated-ci` trả PASS với **13/13** migration, exact schema13, runtime principal và oracle chỉ đọc 17 bảng. Mật khẩu và khóa chống đụng độ sinh cho phiên thử, lưu ngoài source và không đưa vào report. Native Host giữ nguyên code tại pin.
4. Chạy DLL Host trong môi trường Development với `MYDMSVN_WEB_OPERATION_MODE=web5`, `MYDMSVN_WEB_DESKTOP_API=enabled`, `MYDMSVN_WEB_ACCESS_LIFETIME_MINUTES=1`, các tham số JWT của fixture và connection của principal runtime giới hạn. Giữ Master Write và WEB6 ở mặc định của fixture schema13. Dùng `MYDMSVN_WEB_ORIGIN` cùng HTTPS origin với `ASPNETCORE_URLS`. Startup Native Host tự kiểm tra schema, principal runtime và binding superuser trước khi bắt đầu lắng nghe.

## Chạy adapter client

Cấp sáu biến probe bằng giá trị từ fixture tổng hợp. Chạy từ root của client.

```powershell
dotnet restore tools/ad-02a-live/Probe.csproj --locked-mode --configfile NuGet.config
dotnet build tools/ad-02a-live/Probe.csproj -c Release --no-restore
dotnet run --project tools/ad-02a-live/Probe.csproj -c Release --no-build --no-restore -- --exercise-refresh
```

[Biến đầu vào và ca probe](../../../tools/ad-02a-live/README.md).


## Kết quả

Lượt lúc 13:15:25, ngày 02/12/2026 giờ Asia/Bangkok, đạt **11/11 ca**, 0 lỗi, 0 bỏ qua. Hai lượt đọc sau khi bearer hết hạn đều nhận đúng sản phẩm và snapshot capability được nạp lại cùng generation. Đối chiếu chỉ đọc trên fixture SQL ghi nhận số refresh token đã dùng tăng đúng một (1 → 2), hai phiên phát sinh đã revoke (tổng 4 → 6, số phiên active 0 → 0). Đối chiếu chỉ xuất số đếm tổng hợp.

Phạm vi chạy trực tiếp gồm adapter trong CLI và Host SQL tổng hợp trên Windows. Ca race/logout đến muộn và lỗi codec có bằng chứng bổ sung trong suite client. Lượt này đối chiếu schema13 với WEB5 và trường hợp Master Write vắng mặt. Các trường hợp Master Write và Catalog concurrency được kiểm trong suite chính sách/codec.

[Tên ca thực tế](https-sql.scenarios.txt) · [Receipt với SHA-256](https-sql.receipt.json).
