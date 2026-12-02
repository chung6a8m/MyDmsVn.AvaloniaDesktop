# Hồ sơ kiểm chứng AD-03B

AD-03B bổ sung Khách hàng, Kho và Nhân viên cho các luồng Sales và Goods Receipt sau này. Hồ sơ theo dõi [blueprint](../../roadmap/implementation-roadmap.md#ad-03b--customer-warehouse-và-employee) và [ma trận nghiệm thu](../../testing/acceptance-matrix.md#ad-03b--customer-warehouse-employee).

Bản thử sản phẩm B là **NOT REQUESTED**. Kiểm tra giao diện ở lớp Headless và smoke đóng gói được ghi riêng với probe tích hợp HTTPS/SQL.

## Gate local trên Windows

Commit triển khai `0209526543c64ce0030265d202f492be7d386a57` từ main `2bd01df6c185d5bffaa46ceab03979714ec2e6ad`. Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Windows 11 AMD64 build 26300, SDK 10.0.404, .NET 10.0.15, Python 3.14.1 và xUnit v3 runner 3.2.2. [Lệnh chạy và hướng dẫn sử dụng](../../development/build-and-release.md#ad-03b--khách-hàng-kho-và-nhân-viên).

| Gate | Kết quả |
| --- | --- |
| Repository validator và Git whitespace, gồm `git show --format= --check HEAD` | PASS |
| AD-00A tooling, corpus và route inventory | 45/45, 187 blobs đúng hash và 57 method/path pairs |
| AD-00A locked restore và xUnit contract | 75/75 |
| Runtime boundaries, restore solution locked và Release build | 5 project, 7 cạnh dependency, 0 cảnh báo và 0 lỗi build |
| API | 218/218, gồm 19 ca AD-03B |
| Core | 36/36, gồm 20 ca AD-03B |
| Platform | 25/25 |
| Avalonia Headless | 77/77, gồm 7 ca AD-03B |
| Package `win-x64` self-contained | Startup và shutdown ngoài checkout, exit 0, notices của 37 package |

Tổng 476 test được thực thi, 0 lỗi và 0 bỏ qua. Báo cáo xUnit dùng `tools/verify-test-results.py --require-nonzero --allow-skipped 0`. Các ca Headless kiểm tra binding ba tab, field riêng, permission, xung đột, tra ID inactive/missing, dữ liệu cách ly theo actor và liên kết kết quả đối soát.

Archive Windows SHA-256 `2dc54593b017260016950498ddd23636be6c00cc57b717608daa10ac6f9b9160`. Lockfile ứng dụng SHA-256 `4580ef2ccd1c17638cbbce16083ed9781b7847eaff8727be11aac22015350da2`. Raw startup receipt SHA-256 `e4bd30fba9a22ef389bb7af18c239072c0db04315433747852de80844970a54a`. Ca native local chỉ chạy startup/shutdown.

## HTTPS và SQL
-03B đạt 33/33 ca và hồi quy Product đạt 9/9 ca trên hai fixture Development riêng. SQL oracle đối chiếu từng danh mục, exact recovery và ca thu hồi quyền. [Hồ sơ và receipt](HTTPS-SQL.md).

## Review và CI

Review độc lập phát hiện dialog đổi tài khoản có thể xóa snapshot của editor sạch đang chờ đối soát ở danh mục khác. Shell giờ chỉ bỏ nội dung của editor đã xác nhận có thay đổi. Ca Headless chứng minh editor chờ đối soát trở lại đúng tài khoản và chỉ khép lại khi operation ID khớp.

CI theo branch chạy kiểm tra repository, contract, spike AD-00D, runtime Headless và package smoke trên ba RID. PR ghi trạng thái theo HEAD. [CI nhánh AD-03B](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions?query=branch%3Acodex%2Fad-03b-catalog).
