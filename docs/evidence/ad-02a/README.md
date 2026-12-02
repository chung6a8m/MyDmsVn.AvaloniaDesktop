# AD-02A — Hồ sơ kiểm chứng

- Base `381fa8a53c9413499467ce274e8d31ec5e8d4207`.
- Backend source pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`.
- [Kế hoạch](../../superpowers/plans/2026-12-02-ad-02a-session-reads.md) · [Các ca chấp nhận](../../testing/acceptance-matrix.md#ad-02a--session-và-api-reads) · [Lệnh build](../../development/build-and-release.md#ad-02a--phiên-https-và-api-đọc).

| Ca | Bằng chứng client |
| --- | --- |
| G-AD-02A-01 | Cookie jar và HTTP handler theo phiên. Unit tests kiểm tra cách ly khi đổi tài khoản, origin và cổng. |
| G-AD-02A-02 | Contract và transport tests kiểm tra login JSON, body rỗng và header của refresh/logout. |
| G-AD-02A-03 | Unit tests điều khiển nhiều 401, lượt refresh dùng chung, hủy từng caller, đổi tài khoản, logout và vật liệu phiên đến muộn. |
| G-AD-02A-04 | Fixtures và tests cho feature capability, fixed document kinds, advertised master kinds, actor/epoch và Catalog rowversion mode. |
| G-AD-02A-05 | Tests strict scalar, invalid payload, search và pagination theo feature. Headless kiểm tra luồng Kết nối và giữ nháp mẫu khi phiên thay đổi. |

Màn hình Kết nối giữ hồ sơ trong RAM cho phiên hiện tại. Phép thăm dò operation context qua GET cung cấp dữ liệu chọn policy cho các increment tiếp theo. Các màn hình ghi thuộc những increment sau.

B — NOT REQUESTED.
