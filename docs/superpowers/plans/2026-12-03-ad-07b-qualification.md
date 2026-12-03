# Kế hoạch kiểm chứng AD-07B

**Mục tiêu.** Xác định phạm vi kiểm chứng của candidate nội bộ từ HEAD mới nhất của main và mở PR có hồ sơ để tiếp tục những ca còn thiếu. [Blueprint](../../roadmap/implementation-roadmap.md#ad-07b--qualification-đa-nền-tảng).

**Phạm vi.** Phần bàn giao gồm hồ sơ candidate, support matrix và hướng dẫn người dùng/quản trị. Checkout hiện tại dùng nhánh riêng từ main, theo yêu cầu Owner. Backend contract giữ nguyên pin; các lượt nghiệp vụ chỉ dùng deployment Development và fixture tổng hợp khi môi trường đó khả dụng. AD-06 còn IN_PROGRESS.

- [x] Khóa SHA candidate, chạy workflow đóng gói hiện có cho ba RID, tải và đối chiếu manifest, archive, receipts và checksum.
- [x] Chạy validator, whitespace, AD-00A và CI runtime/editor. Đối chiếu report theo SHA và đọc số ca thực.
- [x] Thử những ca tương tác an toàn bằng archive đúng SHA. Ghi OS/CPU/desktop session và giới hạn thiết bị hoặc backend. Giữ các ca chưa chạy mở.
- [x] Đối chiếu support matrix, hướng dẫn và roadmap với evidence; review độc lập và mở [PR #19](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/19). Kiểm tra gate trên HEAD cuối ở trang Checks của PR.
