# AD-00D — Linux Headless tại `f9ea4fd`

Source: [f9ea4fddb14a9a3acf5614d72d81c63fca564d83](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/commit/f9ea4fddb14a9a3acf5614d72d81c63fca564d83) · [PR #5](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/5). Checkout sạch trước khi chạy. Bộ report ở [reports.zip](reports.zip), [commands](commands.json), [results](results.json) và [manifest](manifest.json).

| Gate | Kết quả |
| --- | --- |
| Spike — unit/Headless | 142/142 PASS; 0 fail/error/skipped/not-run |
| Contract | 75/75 PASS; 0 fail/error/skipped/not-run |
| Python tooling | 42/42 PASS |
| Repository, whitespace | PASS |
| Frozen backend / route inventory | 187 file nguyên vẹn; 57 route, không missing/extra/duplicate |

SDK 10.0.404, runtime 10.0.15, Debian 13 x64, Release, NuGet chính thức ProDataGrid 12.2.0. Restore dùng locked mode và NuGet.config đã commit. Fontconfig giới hạn DejaVu/Noto TTF cho Skia trong môi trường container. Mỗi build hoàn tất với 0 warning/error.

27 case inline trong suite kiểm ký tự đầu, lựa chọn và commit nguyên tử, giữ LineId/SaleLineId/Qty/Price/Gift, Tab hai hướng, validation, Escape, kết quả đến muộn, pointer đã lỗi thời, đóng popup có kết quả, F4/Alt+Down và Enter có modifier. Kiểm snapshot phân biệt query pending với tuple đã commit, giữ focus/editor và hash đúng client đã load. Phần numeric/Dock/culture/scroll từ PR #4 được port chọn lọc và chạy bằng package chính thức.

Review độc lập đã đóng các lỗi popup khi clear container, gesture cũ theo query, nhầm nút chuột và Enter bypass validation; hợp đồng phím được cập nhật. Review tài liệu đã chốt capture nền giữ focus, nhận dạng renderer thực, hash client và phạm vi laptop chỉ ghi evidence. Đây là kết quả của các lớp local kể trên. Native CI và laptop Windows có hồ sơ riêng.

**Laptop Windows tương tác: NOT_RUN.** Thực hiện [prompt laptop](../../../../../development/prompts/ad-00d-laptop-verification.vi.md) và ghi tại thư mục win-x64 của SHA thật đã chạy.
