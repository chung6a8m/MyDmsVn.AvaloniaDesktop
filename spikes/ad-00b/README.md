# Spike AD-00B

Ứng dụng thử nghiệm nhập dòng bán hàng bằng dữ liệu tổng hợp. Mọi thay đổi trong chứng từ và bố cục chỉ tồn tại trong phiên. Mã spike có thể bỏ sau quyết định chọn control.

## Chạy từ repository root

```sh
dotnet restore spikes/ad-00b/GridLookupDock.Spike.Tests --locked-mode --configfile NuGet.config
dotnet run --no-restore --project spikes/ad-00b/GridLookupDock.Spike -c Release
```

Phiếu đầu có 10.000 dòng và 40 cột để thử cuộn. Phiếu thứ hai có hai dòng để kiểm tra đổi tab và cách ly trạng thái. Chọn **Tra sản phẩm**, nhập mã, tên hoặc đơn vị, dùng ↓ rồi Enter hoặc chọn kết quả và bấm **Thêm dòng**. Mỗi lần chọn thêm một dòng riêng, kể cả khi trùng sản phẩm.

Nhấp đúp ô số lượng hoặc đơn giá để sửa theo `vi-VN`, ví dụ `1,25`. Enter xuống dòng, Tab và Shift+Tab chuyển ô, Escape hủy. Ô đang chứa `-` hoặc `1,` cần được sửa hoặc hủy trước khi commit. Quà tặng là cờ riêng của từng dòng.

Dùng **Ghi nhớ bố cục** trước khi tách cửa sổ bằng Dock. **Khôi phục bố cục** khôi phục thứ tự tab, tab đang chọn và các tài liệu tách riêng trong cùng phiên. Đóng một tài liệu sẽ kết thúc lookup của tài liệu đó.

## Kiểm chứng

```sh
mkdir -p artifacts/tests
dotnet run --project spikes/ad-00b/GridLookupDock.Spike.Tests -c Release --no-restore -- -xml artifacts/tests/ad-00b.xml
python tools/verify-test-results.py artifacts/tests/ad-00b.xml --require-nonzero --allow-skipped 0
```

Workflow [AD-00B spike](../../.github/workflows/ad-00b-spike.yml) ghi HEAD, môi trường, xUnit XML và hash archive self-contained của từng RID. `native-launch.py` mở executable đã publish trong thư mục làm việc tạm, chờ cửa sổ thực có dòng và cột hiển thị rồi ghi số đo. Các thao tác IME và bàn phím native có kết quả riêng trong hồ sơ đánh giá.
