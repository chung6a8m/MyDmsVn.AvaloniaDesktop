# Hồ sơ kiểm chứng AD-00B

Base `436ff030cc98309a1e55e725ee490c4a4e53cd3e`, backend `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, .NET SDK `10.0.404`. [Cách chạy](../../../spikes/ad-00b/README.md) và [package/license](dependencies.md) đi cùng [quyết định control](../../decisions/ad-00b-grid-lookup-dock.md).

## Lưới và vòng đời

Headless dựng AXAML, focus TextBox trong cell, phát phím qua Window và chạy Dock thật. Các test dùng hai dòng trùng ProductId, snapshot theo LineId, vi-VN/en-US, response lookup đảo thứ tự, hai tài liệu, đóng phiếu và layout chỉ chứa ID. Preedit của TextPresenter có test riêng khi thay selection, tháo view và mở lại. Các trường trong xUnit XML giữ cả thời gian và số byte cấp phát trên UI thread cho tạo fixture/layout, nhập và cuộn.

| Tiêu chí | Kết quả đã quan sát |
| --- | --- |
| Dòng ảo hóa, 10.000 × 40, cửa sổ headless 1280 × 800 | 24–25 dòng được dựng trong lần chạy Windows x64. |
| Cell theo cột nằm trong viewport | FAIL. Đầu bảng, cuối bảng và sau khi quay lại có 11 cột nhìn thấy, lần lượt giữ 960, 1.000 và 1.000 cell. |
| Raw text sau cuộn hai chiều và float/redock | Bản nháp `-`, caret, Gift và LineId còn trên đúng dòng. Đã sửa callback của editor cũ từng ghi đè bản nháp khi Dock tháo view. |
| Giải phóng tài liệu | Đóng hai lần chỉ hủy lookup một lần. Khôi phục layout nhiều lần rồi Enter chỉ commit một lần. |

## Native

Workflow [AD-00B spike](../../../.github/workflows/ad-00b-spike.yml) lưu XML, SDK, HEAD và SHA-256 của hai lockfile và gói self-contained theo RID. Native launch mở chính executable đã publish ngoài checkout và chỉ trả thành công khi cửa sổ Sales có cell hiển thị. Linux dùng X11 trên Xvfb. Các Linux desktop vật lý, Wayland/XWayland, IME macOS và nhiều màn hình khác DPI là NOT_RUN. Trial B là NOT_REQUESTED.
