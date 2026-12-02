# Kế hoạch AD-03A — Product Catalog

- Base `7096a9c9ca6d13949e35b5c55879c14048563ae3`, nhánh `codex/ad-03a-product-catalog` trong checkout hiện tại. Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Phạm vi theo [blueprint](../../roadmap/implementation-roadmap.md#ad-03a--product-catalog) và [quyết định Owner](../../decisions/README.md).
- API/Core Products dùng contract đã ghim để chốt snapshot, fingerprint và original rowversion cho Create, Update, SetActive. Dùng AD-02B để giữ fence, dispatch một lần và xử lý exact recovery. Kiểm tra wire, capability/kind, validation và các outcome.
- Desktop Products mở từ shell, thực hiện list/search/page/detail và lookup có hủy. Kiểm tra actor đổi, stale responses, duplicate click, submitted validation và conflict compare/re-edit bằng Headless. Giữ editor trong phiên khi chuyển trang.
- Chạy validator, AD-00A, runtime AD-01A, AD-02A/B và kiểm thử Catalog trên release build, rồi để CI tạo evidence trên ba RID. Chạy HTTPS/SQL bằng probe riêng trên Dev Host đúng pin, SQL tổng hợp và oracle độc lập. Ghi lớp đã chạy, counts và giới hạn vào hồ sơ kiểm chứng.
- Review diff độc lập, xử lý phát hiện, chạy lại trên HEAD cuối, mở PR và theo dõi checks. Roadmap chỉ ghi DONE khi các điều kiện của increment được đáp ứng.
