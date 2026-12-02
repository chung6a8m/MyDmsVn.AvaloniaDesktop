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

## Candidate AD-00C

Từ repository root, bật telemetry opt-outs cho dotnet và dùng SDK 10.0.404. Chạy interactive mặc định dùng Virtualized và vi-VN. Chọn baseline hoặc culture khác, áp dụng cả hai document và dòng thêm qua lookup:

```sh
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet run --project spikes/ad-00b/GridLookupDock.Spike -c Release -- --renderer nested --editor-culture en-US
```

`--native-probe <report.json>` mở cửa sổ, ghi snapshot startup rồi thoát. Snapshot ghi actual backend, row backend, cells viewport, logical rows, visible columns, counts và identity assembly. Dưới đây là ví dụ Linux trên máy có X11. Tạo thư mục output mới cho mỗi lần publish.

```sh
export AVALONIA_TELEMETRY_OPTOUT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
rid=linux-x64
dest=artifacts/ad-00c/qualification
python tools/verify-prodatagrid-source.py
dotnet restore spikes/ad-00b/GridLookupDock.Spike --locked-mode -p:SelfContained=true --configfile NuGet.config
dotnet publish spikes/ad-00b/GridLookupDock.Spike --no-restore -c Release -r "$rid" --self-contained true -o "$dest/package"
python spikes/ad-00b/package-notices.py "$dest/package"
tar -czf "$dest/spike-$rid.tar.gz" -C "$dest/package" .
for renderer in virtualized nested; do
  python spikes/ad-00b/native-launch.py --package "$dest/package" --archive "$dest/spike-$rid.tar.gz" \
    --rid "$rid" --renderer "$renderer" --editor-culture vi-VN --report "$dest/evidence/launch-$renderer.json"
done
```

File `.result.json` ghi hash receipt, package/archive, source manifest, SDK, commit và lockfiles. Chỉ công nhận startup trên OS/RID đã chạy. Native follow-on typing, focus qua Dock, active IME và mixed-DPI cần phiên interactive riêng. [Kết quả và giới hạn](../../docs/evidence/ad-00c/README.md) · [Prompt Windows đầy đủ](../../docs/development/prompts/ad-00c-laptop-verification.vi.md).

### Chụp trạng thái trong phiên interactive

Để đo trên fixture synthetic, tạo một thư mục bằng chứng mới cho mỗi process và đặt biến môi trường `AD00C_SNAPSHOT_DIR` của riêng process đó thành đường dẫn tuyệt đối. Mở spike với renderer và culture cần kiểm. Sau mỗi thao tác, tạo một file rỗng, ví dụ `ngang-luot-1.request`, rồi chờ file `ngang-luot-1.json` xuất hiện trước khi thực hiện thao tác kế tiếp. Dùng một tên mới cho mỗi lần chụp.

Snapshot ghi HWND và scale, bố cục, document, LineId, trạng thái editor, selection, focus, số commit và các số đếm của GridProbe trên UI thread. Với các tab chính và từng chứng từ floating riêng, `layout` chứa bố cục có thể lưu và `layoutError` là null. Khi hai chứng từ được dock cạnh nhau theo dạng split, `layout` là null, `layoutError` ghi lý do và snapshot vẫn chứa cửa sổ, document và số đo của từng grid. `objectId` chỉ có nghĩa trong cùng process. Khoảng đo giữa hai snapshot bao gồm thời gian chờ người dùng, xử lý input, dispatcher và render tự nhiên. Allocation chỉ gồm managed bytes trên UI thread. Thời gian và allocation để chụp và ghi JSON nằm ngoài khoảng đo. Giữ snapshot trước và sau khi gắn UI Automation ở một process riêng để đối chiếu row controls.

## Qualification tập trung

Fixture mặc định giữ 10.000 × 40 cùng một chứng từ hai dòng. Thêm `--fixture sales` để mở hai chứng từ 10.000 dòng với tám cột, gồm mã/tên sản phẩm, Qty, UnitPrice, Gift và ID dòng đã lưu. Nút **Đổi sáng/tối** đổi theme ngay trong cửa sổ chính. [Ma trận và lệnh đo](../../docs/evidence/ad-00c/focused-qualification/columns-and-workload.md).
