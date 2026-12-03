# Kế hoạch xử lý review AD-07A

1. F18-01. Build startup hook dành riêng cho kiểm chứng từ dependency trong publish, chạy bằng apphost thật của baseline và candidate. Baseline ghi fixture qua interfaces trong runtime composition. Từng lượt xác nhận raw draft, actor/profile, exact pending identity, same-origin Master Write fence và đếm HTTP request. So sánh byte SQLite xuyên gói dở, chuyển version và gỡ candidate. Lưu raw receipt theo stage/RID, tách khỏi archive phân phối.
2. F18-02. Chạy resolver WEB4 theo backend contract trên journal để kiểm exact settlement, denial/mismatch giữ fence và không replay. Giữ lớp transport trong harness riêng. Lưu receipt đã lọc, SQL oracle trước/sau và ghi rõ các SHA từng lượt. Tách kết quả WEB4 khỏi lượt HTTPS/SQL WEB5 trước đó.
3. Chạy focused tests, package gate Windows và CI đủ ba RID. Kiểm whitespace, corpus, runtime gates và cập nhật hồ sơ/PR theo HEAD cuối.
