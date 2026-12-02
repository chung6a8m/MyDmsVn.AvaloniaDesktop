# Spike editor chứng từ — AD-00B và AD-00D

Ứng dụng thử nghiệm nhập dòng bán hàng bằng dữ liệu tổng hợp. Editor dùng Nested từ NuGet `ProDataGrid [12.2.0]`. Mọi thay đổi trong chứng từ và bố cục chỉ tồn tại trong phiên. [Quyết định renderer](../../docs/decisions/OWN-AD-02.md).

## Chạy từ repository root

```sh
dotnet restore spikes/ad-00b/GridLookupDock.Spike.Tests --locked-mode --configfile NuGet.config
dotnet run --no-restore --project spikes/ad-00b/GridLookupDock.Spike -c Release
```

Mặc định mở hai chứng từ Sales, mỗi chứng từ 100 dòng × 8 cột. Có thể truyền `--rows` từ 1 đến 10.000. Ví dụ `-- --fixture stress --rows 10000` sau lệnh `dotnet run` mở chứng từ đầu 10.000 dòng × 40 cột và chứng từ thứ hai hai dòng để thử cuộn và đổi tab.

- Sửa sản phẩm của dòng có sẵn bằng cách chọn ô **Sản phẩm** rồi gõ mã/tên hoặc nhấn F2. Cũng có thể nhấp đúp vào ô. Khi popup hiện, dùng ↑/↓ rồi Enter hoặc chọn một kết quả bằng chuột. Escape đầu đóng popup và khôi phục text ban đầu trong ô còn đang sửa. Escape tiếp theo hủy edit.
- **Thêm dòng** tạo một dòng nháp trống và mở ô **Sản phẩm** của chính dòng mới. Chọn sản phẩm trong editor inline để điền mã, tên, đơn vị và ID. Có thể chọn sản phẩm đã xuất hiện ở dòng khác.
- **Tra sản phẩm** mở lookup ở toolbar. Chọn một kết quả tại đây thêm ngay một dòng mới đã có sản phẩm. [Thiết kế lookup](../../docs/architecture/inline-product-lookup.md).

Nhấp đúp ô số lượng hoặc đơn giá để sửa theo `vi-VN`, ví dụ `1,25`. Enter xuống dòng, Tab và Shift+Tab chuyển ô, Escape hủy. Ô đang chứa `-` hoặc `1,` cần được sửa hoặc hủy trước khi commit. Quà tặng là cờ riêng của từng dòng.

Dùng **Ghi nhớ bố cục** trước khi tách cửa sổ bằng Dock. **Khôi phục bố cục** khôi phục thứ tự tab, tab đang chọn và các tài liệu tách riêng trong cùng phiên. Đóng một tài liệu sẽ kết thúc lookup của tài liệu đó.

## Kiểm chứng

```sh
mkdir -p artifacts/tests
dotnet run --project spikes/ad-00b/GridLookupDock.Spike.Tests -c Release --no-restore -- -xml artifacts/tests/ad-00b.xml
python tools/verify-test-results.py artifacts/tests/ad-00b.xml --require-nonzero --allow-skipped 0
```

Workflow **AD-00D Nested editor** ghi HEAD, môi trường, xUnit XML và hash archive self-contained của từng RID. `native-launch.py` mở executable đã publish trong thư mục tạm rồi xác nhận hàng/cell đã dựng và danh tính DLL chính thức. Lượt laptop Windows ghi thao tác inline và focus theo commit thật. [Workflow](../../.github/workflows/ad-00b-spike.yml) · [Hướng dẫn build và capture](../../docs/development/build-and-release.md#ad-00d--chạy-editor-nested-và-lookup-inline) · [Hồ sơ AD-00D](../../docs/evidence/ad-00d/README.md).
