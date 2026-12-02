# OWN-AD-02 — Nested và lookup sản phẩm trong ô chứng từ

**APPROVED** ngày 02/12/2026 (Asia/Bangkok).

Owner chọn Nested + ProDataGrid chính thức, yêu cầu triển khai lookup trong ô chứng từ trong một PR mới từ `main`, và yêu cầu kiểm chứng tiếp trên laptop rồi gắn kết quả vào chính PR đó. Editor dùng dữ liệu tổng hợp trong spike hiện có để đặt nền cho editor sản phẩm. [Thiết kế AD-00D](../architecture/inline-product-lookup.md).

## Quyết định

| Mục | Quyết định |
| --- | --- |
| Grid | Dùng gói NuGet chính thức `ProDataGrid` phiên bản chính xác `[12.2.0]`. Nested là renderer mặc định và bắt buộc cho editor chứng từ trong phạm vi này. |
| Dependency | Dùng lockfile và feed đã khai báo. Giữ phần sửa dành cho renderer tùy biến của PR #3/#4 trong lịch sử. AD-00D vận hành bằng package chính thức. |
| Lookup | Sửa trong ô sản phẩm qua text editor tái sử dụng được, với danh sách kết quả neo cạnh ô. Trạng thái sản phẩm đã commit, query đang nhập, kết quả đang highlight và lựa chọn chờ commit có vòng đời riêng. |
| Dòng chứng từ | Dùng `LineId` ổn định và cho phép trùng sản phẩm. Chọn sản phẩm ghi đồng thời ProductId, mã, tên và đơn vị trên đúng dòng, đồng thời giữ nguyên số lượng, đơn giá và Gift. |
| Phạm vi nghiệm thu | Chứng minh focus, gõ ký tự đầu, chọn bằng bàn phím/chuột, commit/cancel, validation và phản hồi tìm kiếm đến muộn trong workflow inline thực. [Ma trận AD-00D](../testing/acceptance-matrix.md#ad-00d--nested-và-lookup-inline). |

## Căn cứ và giới hạn

AD-00B đo được chi phí dựng đủ cell theo chiều ngang trên các dòng đang được hiện thực hóa. Owner chọn Nested với chi phí retained cells đã biết. Footprint theo workload được ghi từ phép đo. PR #4 cung cấp source và thử nghiệm so sánh. Trên Linux Headless, 22 case Nested được chọn và ba probe inline qua package chính thức đã chạy thành công. Trong phép đo Windows của candidate PR #4, Nested giữ 152 cell lúc idle với fixture Sales 8 cột và 760 cell với fixture Stress 40 cột. Hai phép đo dùng viewport 1280 × 800 tại scale 1, cùng source `80a82747`. Chúng mô tả footprint của workload đó. AD-00D ghi số đo của gói chính thức theo đúng build được chạy. [Kết quả AD-00B](ad-00b-grid-lookup-dock.md) · [Số đo Windows lịch sử](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/blob/5abca92cf2929891b2248bd4f5fd7631c00424ab/docs/evidence/ad-00c/focused-qualification/decision-and-risks.vi.md#L12-L25) · [Hồ sơ AD-00D](../evidence/ad-00d/README.md).

Owner hạ ưu tiên UIA TextPattern selection, phát âm qua screen reader, native IME đang composition, mixed DPI và độ rõ của nhãn tab LightDock trong theme Light khi chốt renderer. Workspace AD-01B theo dõi nhãn tab. AD-07B theo dõi qualification theo nền tảng công bố. Focus và keyboard của editor thuộc AD-00D. Chạy laptop Windows cho workflow inline là phần việc Owner đã yêu cầu riêng, ghi theo commit và ca thực tế trong hồ sơ AD-00D. [Backlog](../roadmap/implementation-roadmap.md) · [Checklist và hướng dẫn laptop](../development/prompts/ad-00d-laptop-verification.vi.md).

Quyết định này cập nhật lựa chọn grid trong [OWN-AD-01](OWN-AD-01.md). AD-04A vẫn sở hữu Sales editor với dữ liệu thật, local/server draft và tích hợp API. AD-04B vẫn sở hữu posting và phục hồi. [Roadmap](../roadmap/README.md).
