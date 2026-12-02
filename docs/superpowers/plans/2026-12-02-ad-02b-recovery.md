# AD-02B — Kế hoạch triển khai

- Baseline client: 3e5541a42dee486dace64cda8b658b2458a05924. Backend pin: 4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125; giữ nguyên corpus.
- Core: định nghĩa draft/operation ports, khóa theo origin, admission trước dispatch, settlement theo bằng chứng và các ca lỗi. AD-03A/04A sẽ cung cấp intent builder và baseline nghiệp vụ riêng.
- SQLite: hai kho riêng, giao dịch bền vững, schema và validation fail closed, test tranh chấp/process/reopen và dữ liệu cũ.
- API: đọc kết quả theo protocol và generation; sender dùng transport HTTPS một lần sau admission. Dùng corpus và transport tests để kiểm tra các trạng thái.
- UI: tích hợp lưu/khôi phục raw draft và recovery vào shell hiện có; dùng test Headless phù hợp. Không đưa nghiệp vụ Catalog/Sales mới vào AD-02B.
- Gate: validator/whitespace, AD-00A, runtime/Headless và package smoke, các bài fault/recovery, HTTPS/SQL Development khi có fixture thích hợp. Review diff, chạy lại trên HEAD cuối, mở PR và ghi receipt cho phạm vi đã chạy.
