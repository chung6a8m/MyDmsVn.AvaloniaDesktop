# Roadmap và trạng thái thực thi

Đây là **nguồn duy nhất của trạng thái thực thi hiện hành**. [OWN-AD-01](../decisions/OWN-AD-01.md) đã phê duyệt thiết kế và thứ tự triển khai; phê duyệt không chứng nhận code, tests hoặc native GUI đã chạy. Các blueprint và checklist là yêu cầu tương lai.

AD-00A đã có corpus và harness offline. Việc đóng increment còn phụ thuộc capture từ backend Development có build identity.

## Danh mục increment

| Increment | Kết quả cần đạt | Phụ thuộc | Trạng thái | Chứng cứ hoàn tất |
| --- | --- | --- | --- | --- |
| AD-00A | Contract corpus và toolchain có thể tái lập | — | BLOCKED | [Corpus](../contracts/import-provenance.md), [contract gate](../../.github/workflows/contracts.yml), [nhánh review](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/tree/codex/ad-00a-contract-foundation). Còn thiếu live OpenAPI và đối chiếu 57 cặp trên instance Development. |
| AD-00B | Chọn grid/lookup/dock bằng thử nghiệm | AD-00A | NOT_STARTED | — |
| AD-01A | Nền tảng runtime, DI và shell Dock | AD-00A, AD-00B | NOT_STARTED | — |
| AD-01B | Document workspace và vòng đời editor | AD-01A | NOT_STARTED | — |
| AD-02A | Session, capability và API đọc | AD-01A | NOT_STARTED | — |
| AD-02B | Nháp bền vững và write/recovery coordinator | AD-01B, AD-02A | NOT_STARTED | — |
| AD-03A | Product Catalog hoàn chỉnh | AD-02B | NOT_STARTED | — |
| AD-03B | Customer, Warehouse, Employee | AD-03A | NOT_STARTED | — |
| AD-04A | Sales editor và server draft | AD-03A, AD-03B | NOT_STARTED | — |
| AD-04B | Sales posting và phục hồi mất ACK | AD-04A | NOT_STARTED | — |
| AD-05A | Goods Receipt | AD-04B | NOT_STARTED | — |
| AD-05B | Inventory đọc theo quyền | AD-05A | NOT_STARTED | — |
| AD-06 | In và xuất tài liệu | AD-04B, AD-05A | NOT_STARTED | — |
| AD-07A | Đóng gói và nâng cấp an toàn | AD-04B, AD-05A | NOT_STARTED | — |
| AD-07B | Xác nhận các nền tảng được công bố | AD-05B, AD-06, AD-07A | NOT_STARTED | — |
| AD-08 | Security administration | AD-03B, AD-04B | NOT_STARTED | — |
| AD-09 | Cải tiến có số đo | AD-07B | NOT_STARTED | — |

[Blueprint triển khai](implementation-roadmap.md) định nghĩa scope, đường dẫn dự kiến và điều kiện ra khỏi từng increment. [Kế hoạch AD-00A/AD-00B](../superpowers/plans/2026-12-01-ad-00-foundation.md) là kế hoạch chi tiết cho bước mở đầu. [Acceptance matrix](../testing/acceptance-matrix.md) ánh xạ các tình huống cần chứng minh.

## Các mốc sản phẩm

1. **Sau AD-00B:** chốt cách nhập liệu, lookup và docking trước khi nhân rộng màn hình.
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

Mô hình vận hành: A thực hiện thường xuyên; B hiện **NOT REQUESTED**, chỉ chuyển khi Owner yêu cầu thử. C/D dùng binary và tài liệu trong phạm vi đã bàn giao. Không tạo điều kiện chờ laptop hoặc người thử thứ hai cho mọi PR.

## Bước tiếp theo

Để đóng AD-00A, thu capture từ đúng build Development theo [hướng dẫn](../contracts/openapi-capture.md), đối chiếu route và xác minh CI ở commit cuối. AD-00B phụ thuộc AD-00A. AD-01A cần cả hai increment.
