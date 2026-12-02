# AD-04B — Kế hoạch triển khai Sales Post

Base `40f4bac8b550c762a880bcf1e8ef6ac89779ab3c`. Phạm vi theo [blueprint](../../roadmap/implementation-roadmap.md#ad-04b--sales-posting-và-mất-ack), OWN-AD-01/02 và backend pin hiện hành. Làm trên nhánh riêng trong checkout hiện tại.

1. Core Sales kiểm tra CanRead, CanPost, WEB5, trạng thái Draft và rowversion gốc. Dùng lại admission, origin fence, durable journal và terminal recovery. Lưu liên kết exact identity riêng trong nháp để tra cứu lại sau restart.
2. API mã hóa Sales.Post theo fixture (target Int64 dạng chuỗi, expectedVersion), gửi một lần qua transport có sẵn và giải mã kết quả Posted có rowversion theo contract.
3. Editor chỉ cho ghi sổ bản nháp máy chủ đã lưu, qua thao tác tường minh. Khóa thao tác trùng trong editor, giữ luồng đọc và lưu nháp khác. Đối soát theo đúng phiếu và yêu cầu, đọc lại chi tiết máy chủ và hiển thị lỗi theo contract.
4. Chạy kiểm thử Core, API, Headless và các gate từ lệnh repository. Dùng HTTPS Development + SQL tổng hợp và fault injector phía probe để kiểm commit mất ACK, restart và tác động stock/cost một lần. Ghi rõ ca đã chạy và ca thiếu môi trường.
5. Review độc lập, chạy lại kiểm chứng sau sửa, mở PR với SHA, kết quả, hướng dẫn vận hành và phần chưa kiểm chứng. B là NOT REQUESTED.
