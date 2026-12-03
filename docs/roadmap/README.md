# Roadmap và trạng thái thực thi

Đây là **nguồn duy nhất của trạng thái thực thi hiện hành**. [Các quyết định Owner](../decisions/README.md) ghi kiến trúc và lộ trình đã duyệt. Các blueprint và checklist định nghĩa yêu cầu. Bằng chứng chạy nằm tại từng PR.

AD-00A có corpus, harness contract và capture HTTPS từ build pin. Kết quả kiểm tra cuối của increment được ghi trong PR.

## Danh mục increment

| Increment | Kết quả cần đạt | Phụ thuộc | Trạng thái | Chứng cứ hoàn tất |
| --- | --- | --- | --- | --- |
| AD-00A | Contract corpus và toolchain có thể tái lập | — | DONE | [Corpus](../contracts/import-provenance.md), [capture HTTPS và đối chiếu 57 cặp](../contracts/openapi-capture.md), [review và CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/1/checks). |
| AD-00B | Chọn grid/lookup/dock bằng thử nghiệm | AD-00A | DONE | [Quyết định](../decisions/ad-00b-grid-lookup-dock.md), [số đo và native](../evidence/ad-00b/README.md), [CI theo HEAD](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/2/checks). ProDataGrid INCONCLUSIVE. |
| AD-00D | Nền tảng editor chứng từ Nested và lookup inline | AD-00B | DONE | [PR #5 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/5). [Kiểm chứng laptop Windows x64](../evidence/ad-00d/runs/bb0405e856bd388bfde87fc60f671adaaabcb659/win-x64/README.md) đạt 11/11 ca trên spike Sales tổng hợp. [Hồ sơ AD-00D](../evidence/ad-00d/README.md) · [CI editor trên main](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46808143835) · [CI contract trên main](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46808143842). |
| AD-01A | Nền tảng runtime, DI và shell Dock | AD-00A, AD-00B | DONE | [PR #6 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/6). [Hồ sơ AD-01A](../evidence/ad-01a/README.md) · [Kiểm chứng laptop Windows x64](../evidence/ad-01a/runs/b12a54ac5be739aab61629c6d3d56d96b8949c47/win-x64/README.md) · [CI runtime trên main](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46815161496). Package smoke startup/shutdown qua trên ba RID. |
| AD-01B | Document workspace và vòng đời editor | AD-01A | IN_PROGRESS | [PR #7](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/7) · [Hồ sơ AD-01B](../evidence/ad-01b/README.md). Kiểm chứng mixed DPI và đổi màn hình vật lý còn mở. |
| AD-02A | Session, capability và API đọc | AD-01A | DONE | [PR #8](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/8) · [Hồ sơ](../evidence/ad-02a/README.md). |
| AD-02B | Nháp bền vững và write/recovery coordinator | AD-01B, AD-02A | DONE | [PR #9 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/9) · [Closeout](../evidence/ad-02b/README.md#closeout-2026-12-02) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46843477210). Foundation A; HTTPS/SQL theo SHA đã chạy, native smoke startup/shutdown. |
| AD-03A | Product Catalog hoàn chỉnh | AD-02B | DONE | [PR #10 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/10) · [Closeout](../evidence/ad-03a/README.md#closeout-2026-12-02) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46865556730). A; main 10/10 jobs, HTTPS/SQL 9/9 theo SHA đã chạy, package startup/shutdown. |
| AD-03B | Customer, Warehouse, Employee | AD-03A | DONE | [PR #11 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/11) · [Closeout](../evidence/ad-03b/README.md#closeout-2026-12-02) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46884836169). A; main 10/10 jobs, HTTPS/SQL 33/33 + Product regression 9/9 theo SHA đã chạy, oracle evidence verified, package startup/shutdown. |
| AD-04A | Sales editor và server draft | AD-03A, AD-03B | DONE | [PR #12 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/12) · [Closeout](../evidence/ad-04a/README.md#closeout-2026-12-02) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46905187541). A; main 10/10 jobs, HTTPS/SQL Sales 7/7 và AD-02B 10 PASS markers theo SHA đã chạy, package startup/shutdown; native IME NOT_RUN. |
| AD-04B | Sales posting và phục hồi mất ACK | AD-04A | DONE | [PR #13 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/13) · [Closeout](../evidence/ad-04b/README.md#closeout-2026-12-03) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46993796470). A; main 10/10 jobs, HTTPS/SQL 11/11 theo SHA đã chạy, 11/11 raw log hashes verified, package startup/shutdown; native Sales/IME NOT_RUN. |
| AD-05A | Goods Receipt | AD-04B | DONE | [PR #14 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/14) · [Closeout](../evidence/ad-05a/README.md#closeout-2026-12-03) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47006706850). A; main 10/10 jobs, HTTPS/SQL 10/10 theo SHA đã chạy, 5/5 raw log hashes verified, package startup/shutdown; native Receipt/IME NOT_RUN. |
| AD-05B | Inventory đọc theo quyền | AD-05A | DONE | [PR #15 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/15) · [Closeout](../evidence/ad-05b/README.md#closeout-2026-12-03) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47015827623). A; main 10/10 jobs, HTTPS/SQL 11/11 theo SHA đã chạy, 8/8 raw log hashes verified, package startup/shutdown; native Inventory/IME NOT_RUN. |
| AD-06 | In và xuất tài liệu | AD-04B, AD-05A | IN_PROGRESS | [PR #17 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/17) · [Source closeout](../evidence/ad-06/README.md#source-closeout-2026-12-03) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47041767917). SOURCE_MERGED / MAIN_CI_VERIFIED; main 10/10 jobs, 6/6 PDF hash và 39 trang verified; HTTPS/SQL AD-06, native Linux/macOS viewer và driver/giấy thật NOT_RUN. |
| AD-07A | Đóng gói và nâng cấp an toàn | AD-04B, AD-05A | IN_PROGRESS | [PR #18](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/18) · [Hồ sơ AD-07A](../evidence/ad-07a/README.md). |
| AD-07B | Xác nhận các nền tảng được công bố | AD-05B, AD-06, AD-07A | NOT_STARTED | — |
| AD-08 | Security administration | AD-03B, AD-04B | DONE | [PR #16 đã merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/16) · [Closeout](../evidence/ad-08/README.md#closeout-2026-12-03) · [Main runtime CI](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47029704709). A; main 10/10 jobs, HTTPS/SQL 20/20 theo SHA đã chạy, 10/10 raw log hashes verified, package startup/shutdown; native Security GUI NOT_RUN. |
| AD-09 | Cải tiến có số đo | AD-07B | NOT_STARTED | — |

[Blueprint triển khai](implementation-roadmap.md) định nghĩa scope, đường dẫn dự kiến và điều kiện ra khỏi từng increment. [Kế hoạch AD-00A/AD-00B](../superpowers/plans/2026-12-01-ad-00-foundation.md) là kế hoạch chi tiết cho bước mở đầu. [Acceptance matrix](../testing/acceptance-matrix.md) ánh xạ các tình huống cần chứng minh.

## Các mốc sản phẩm

1. **AD-00D:** dùng renderer đã được duyệt để kiểm chứng lookup inline trước khi đưa hành vi vào các editor chứng từ sản phẩm.
2. **Sau AD-03A:** có vertical slice đầu tiên chứng minh login → đọc → sửa danh mục → pending/recovery.
3. **Sau AD-04B:** có phiên bản Sales đầu tiên đủ luồng nghiệp vụ để Owner yêu cầu thử sản phẩm B nếu cần; chưa mặc nhiên là bản phát hành rộng.
4. **Sau AD-07B:** có cơ sở công bố đúng OS/CPU và tính năng đã chạy, khi các điều kiện phát hành tương ứng được đáp ứng.
5. **AD-08:** có thể xếp sau MVP; không chặn Sales chỉ để làm UI quản trị toàn bộ quyền. AD-09 chỉ nhận việc khi có baseline đo.

Build ba OS bắt đầu sớm. Package smoke, kiểm tra IME/bàn phím và những tích hợp native quan trọng được đưa vào increment sử dụng chúng; AD-07B tổng hợp chứng cứ, không phải lần đầu thử Linux/macOS. Chưa gán ngày hoặc thời lượng vì chưa có số đo từ AD-00A/00B và năng lực thực thi thực tế.

## Quy tắc cập nhật trạng thái

- `NOT_STARTED`: chưa thực thi increment; tài liệu hoặc bộ khung rỗng không tính là hoàn tất.
- `IN_PROGRESS`: đã có công việc thực thi thuộc scope được giao; liên kết branch/PR và ghi phần còn lại.
- `BLOCKED`: ghi phụ thuộc cụ thể, bằng chứng và việc cần giải quyết. Thiếu một skill tùy chọn không tự tạo blocker.
- `DONE`: đáp ứng điều kiện của increment, review findings quan trọng đã xử lý, các gate áp dụng đã chạy ở HEAD cuối và có link chứng cứ. Trường hợp native chưa chạy phải thu hẹp support claim hoặc giữ phần qualification chưa hoàn tất.

Cập nhật bảng trong cùng PR hoàn tất increment, chỉ ghi `DONE` khi đã có chứng cứ tương ứng. PR description giữ kết quả theo commit được kiểm tra; sau merge, bổ sung link main CI vào hồ sơ nếu phạm vi cần. Không dùng một trạng thái DONE để che khuất test bị skip hoặc backend dependency chưa có.

Mô hình vận hành: A thực hiện thường xuyên. B được kích hoạt theo yêu cầu cụ thể. Owner đã yêu cầu lần thử laptop Windows của AD-00D. Hồ sơ ghi trạng thái của lần chạy. C/D dùng binary và tài liệu trong phạm vi đã bàn giao. Không tạo điều kiện chờ laptop hoặc người thử thứ hai cho mọi PR.

## Bước tiếp theo

AD-00B đã hoàn tất đánh giá ban đầu. Qualification AD-00C ở PR #3/#4 chưa hoàn tất tại các SHA lịch sử. [OWN-AD-02](../decisions/OWN-AD-02.md) chốt renderer và chuyển trọng tâm sang lookup inline AD-00D. AD-00D đã hoàn tất nền tảng editor trên spike với dữ liệu tổng hợp. AD-04A sở hữu tích hợp editor Sales với dữ liệu thật, API và lưu nháp. UIA TextPattern selection, phát âm screen reader, native IME đang composition, mixed DPI và độ rõ nhãn tab LightDock theme Light theo các increment Workspace/nền tảng tương ứng.

**AD-06 — source đã hoàn tất (SOURCE_MERGED / MAIN_CI_VERIFIED), qualification còn IN_PROGRESS.** [PR #17](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/17), main merge `97defcb12e502d841ba4721d436b652226e29f77`, Main Full CI 10/10; [source closeout AD-06](../evidence/ad-06/README.md#source-closeout-2026-12-03). AD-07A — Đóng gói và nâng cấp an toàn đang IN_PROGRESS; AD-07B vẫn phụ thuộc qualification AD-06 và AD-07A. AD-08 cũng đã đóng phạm vi A; [PR #16](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/16), main merge `a60aef0b95b0398cf378e99d8e1e4f617be4976c`, 10/10 jobs, 20/20 HTTPS/SQL theo SHA đã chạy; [closeout AD-08](../evidence/ad-08/README.md#closeout-2026-12-03). AD-05B đã đóng phạm vi A; [PR #15](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/15), main merge `65222b8c0cb92ddfdeb95d56151ee6e0d7d599a4`, 10/10 jobs; [closeout AD-05B](../evidence/ad-05b/README.md#closeout-2026-12-03). Inventory balance/stock-card đọc theo quyền độc lập, filter/offset, UTC+07 calendar, response fencing, refresh và server-authoritative stock/cost có evidence A. AD-06 đã chọn PDF xem trước cục bộ từ detail máy chủ và ghim engine/font. PDF canonical cần hợp đồng backend riêng. [Hồ sơ AD-06](../evidence/ad-06/README.md). AD-01B giữ IN_PROGRESS cho mixed DPI/đổi màn hình vật lý; native Security GUI và Sales/Goods Receipt/Inventory interaction/IME NOT_RUN, B NOT_REQUESTED; không mở rộng claim native hoặc production.
