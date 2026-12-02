# AD-04A — Kế hoạch thực thi Sales draft

Base `7c715c68a7963cd53af2ec7f764fd9a8cfdd5e58`. Dùng blueprint AD-04A và OWN-AD-01/02 đã duyệt. Làm trên branch `codex/ad-04a-sales-draft` trong checkout hiện tại.

1. Core Sales định nghĩa snapshot theo thứ tự và ID dòng ổn định, raw decimal theo culture; phân biệt nháp local, baseline server và pending. Dùng coordinator hiện tại, original rowversion và kết quả khớp operation. Test duplicate/Gift, reorder/delete, lỗi theo snapshot và mất ACK.
2. API Sales dùng GET detail/keyset đã có, codec typed create/update theo WEB2/4/5, fingerprint theo vector ghim. Test scalar, null/missing, concurrency và lưu pending trước khi gửi.
3. Desktop dùng Nested 12.2.0, port inline lookup AD-00D qua danh mục thật. Tích hợp tab Dock, lưu và mở lại nháp theo actor/profile, xử lý chuyển phiên và đóng tab. Kiểm tra Headless cho editor và lifecycle.
4. Chạy validator, contract, runtime và kiểm tra native/HTTPS + SQL trong môi trường Development có sẵn. Ghi SHA, counts, trạng thái CI và phần chưa chạy trong hồ sơ PR. Sales posting thuộc AD-04B.
