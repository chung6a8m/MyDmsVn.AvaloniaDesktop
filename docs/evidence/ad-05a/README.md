# AD-05A — Hồ sơ kiểm chứng Goods Receipt

- Base client `e59406410f22dbf435d0fd7ca23cc0e7046aea2a`, `origin/main` tại lúc fetch. Nhánh `codex/ad-05a` trong checkout hiện tại.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Contract lock](../../../backend-contract.lock.json).
- ProDataGrid chính thức `12.2.0`, Nested. SHA-256 NuGet archive `c36c48b062e6b408cfecf041fa28fa2e8817d3ff5c9b2151e4e62332dcd7bb56`. [Package lock](../../../src/MyDmsVn.AvaloniaDesktop/packages.lock.json).
- [Blueprint](../../roadmap/implementation-roadmap.md#ad-05a--goods-receipt) · [Kế hoạch](../../superpowers/plans/2026-12-03-ad-05a-goods-receipt.md) · [Probe](../../../tools/ad-05a-live/README.md).

## Tình huống

| Ca | Lớp và nội dung |
| --- | --- |
| G-AD-05A-01 | Core/API giữ `quantity`, `unitCost`, scale, preview làm tròn và sản phẩm duy nhất. Headless kiểm editor Nested. |
| G-AD-05A-02 | API và probe kiểm phân trang offset cùng rowversion gốc. Core ánh xạ lỗi lên LineId của snapshot đã gửi. |
| G-AD-05A-03 | Core/Platform kiểm giao dịch nháp và journal, exact recovery, quyền và capability. Probe đọc lại trạng thái và tác động tồn kho/giá trị từ HTTPS/SQL. |

Tương tác Goods Receipt với IME, bàn phím/chuột và DPI trên UI native có phạm vi riêng với startup/shutdown của package. B là **NOT REQUESTED**.
