# AD-04B — Hồ sơ kiểm chứng Sales Post

- Base client `40f4bac8b550c762a880bcf1e8ef6ac89779ab3c`, trùng `origin/main` khi fetch. Triển khai trên nhánh `codex/ad-04b-sales-post` trong checkout hiện tại.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Contract lock](../../../backend-contract.lock.json).
- ProDataGrid chính thức `12.2.0`, renderer Nested. SHA-256 archive trong cache NuGet `c36c48b062e6b408cfecf041fa28fa2e8817d3ff5c9b2151e4e62332dcd7bb56`. [Package lock](../../../src/MyDmsVn.AvaloniaDesktop/packages.lock.json).
- [Blueprint](../../roadmap/implementation-roadmap.md#ad-04b--sales-posting-và-mất-ack) · [Kế hoạch](../../superpowers/plans/2026-12-02-ad-04b-sales-post.md) · [Gate và hướng dẫn vận hành](../../development/build-and-release.md#ad-04b--sales-post-và-recovery).

## Tình huống và lớp kiểm chứng

| Ca | Kiểm tra |
| --- | --- |
| G-AD-04B-01 | Core kiểm quyền, trạng thái và rowversion gốc. API kiểm wire fixture và luồng gửi một lần. Headless kiểm xác nhận, nhấp lặp, mở lại tab và thay đổi cục bộ. |
| G-AD-04B-02 | Core và API giữ pending khi thiếu bằng chứng terminal. Probe HTTPS/SQL với journal dùng lại giữa các tiến trình, xác nhận không phát lại yêu cầu và tác động stock/valuation chỉ một lần. |
| G-AD-04B-03 | Client hiển thị mã lỗi và giá trị đã đọc từ máy chủ. Probe kiểm quyền, rowversion cũ và luật tồn kho trên dữ liệu tổng hợp. |

## Ranh giới các lượt kiểm

- Các gate tự động theo hướng dẫn build chạy locked restore, Release, contract fixtures, SQLite, Avalonia Headless và smoke startup/shutdown của package. Các số đếm và SHA thực thi được ghi trong PR.
- Hai lượt HTTPS/SQL trước và sau review đều đạt **11/11**. Oracle giữ đúng một Sales.Post COMMITTED, hai dòng stock và hai dòng valuation sau restart/đối soát. [Hồ sơ HTTPS/SQL và receipt](HTTPS-SQL.md).
- [Probe HTTPS/SQL](../../../tools/ad-04b-live/README.md) chạy Kestrel Development từ backend pin trên SQL LocalDB tổng hợp riêng. SQL oracle chỉ đọc đối chiếu operation, Sales header/dòng, stock ledger và valuation. Phép thử timeout giữ valuation gate tạm thời trên fixture và ghi nhận SQL waiter.
- WEB5 RESULT_EXPIRED và chứng nhận NOT_EXECUTED có ca contract/Core. Lượt HTTPS/SQL giữ retention và cấu hình terminal của backend pin. Tương tác native Sales và IME có phạm vi riêng với smoke startup/shutdown. B là **NOT REQUESTED**.

## Các phát hiện review đã xử lý

1. Chọn một phiếu Posted từ danh sách vẫn đọc được bản Posted có thẩm quyền khi đã mở một tab nháp cũ. Nháp có yêu cầu chờ được mở theo đúng khóa lưu cục bộ.
2. Khi nhận COMMITTED, editor lập tức lưu trạng thái Posted và rowversion từ receipt trước khi đọc chi tiết. Nếu GET bị chặn, mở lại bản máy chủ khi quyền được khôi phục sẽ tải chi tiết.
3. Trước khi dùng kết quả hoặc chứng nhận, client tính lại fingerprint từ ID phiếu và rowversion gốc rồi so với yêu cầu đã lưu.
4. F13-01 ghép CAS nháp và giữ đúng slot origin trong một giao dịch SQLite. Nếu giao dịch bị hủy hoặc rollback, không có liên kết mồ côi và không gửi POST. Lượt tranh slot giữ nguyên yêu cầu thắng. [Finding F13-01](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/13#discussion_r4772612711).
5. F13-02 ghép CAS trạng thái Posted từ exact receipt và xóa bản ghi journal tương ứng trong cùng giao dịch dưới session guard. Khi mở lại sau commit, nháp đã giữ rowversion từ receipt ngay cả khi WEB5 không còn trả kết quả. [Finding F13-02](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/13#discussion_r4772612728).

Hai kho vẫn dùng tệp SQLite riêng. Giao dịch ghép dùng tệp journal làm cơ sở dữ liệu chính, chỉ lưu metadata thao tác ở journal và yêu cầu cả hai kho dùng rollback journal bền vững. Đường khôi phục cho bản ghi được tạo bởi triển khai trước review vẫn đòi bằng chứng WEB5 khớp. Journal vắng mặt hoặc kết quả hết hạn vẫn giữ nháp chưa xác định. [SQLite ATTACH](https://www.sqlite.org/lang_attach.html).
