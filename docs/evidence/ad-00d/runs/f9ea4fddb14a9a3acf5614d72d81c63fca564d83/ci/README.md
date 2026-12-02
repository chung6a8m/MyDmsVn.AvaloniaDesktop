# AD-00D — CI của `f9ea4fd`

[PR #5](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/5) · [Source đã chạy](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/commit/f9ea4fddb14a9a3acf5614d72d81c63fca564d83) · [Manifest](manifest.json) · [Report và raw snapshot](evidence.zip).

| Workflow | Kết quả |
| --- | --- |
| [Repository foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46802739128) | PASS tại GitHub PR merge ref |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46802739144) | PASS trên ubuntu-24.04, windows-2025 và macos-15 |
| [AD-00D Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46802739145) | PASS trên linux-x64, win-x64 và osx-arm64 |

Mỗi RID editor chạy 142/142 unit/Headless tests, publish self-contained kèm notices và kiểm bốn native startup: Sales/Stress × vi-VN/en-US, 10.000 dòng ở document chính. Cả 12 lượt đều PASS bằng DLL ProDataGrid chính thức; client informational revision trùng source đã chạy. Manifest ghi job, artifact digest, raw-receipt hash và số row/cell quan sát được. Native startup xác nhận layout, renderer và package; không phải toàn bộ thao tác nhập liệu Windows/macOS.

Linux/Xvfb chạy thêm input X11 thật. Nút Thêm dòng tạo draft thứ 101, editor nhận `TR`, paste `-03`, undo về `TR`, paste lại, popup giữ focus, Down highlight sản phẩm 319 trong khi ProductId vẫn 0, rồi Enter commit TR-03/Trà xanh/Túi trên cùng LineId. Số dòng giữ 101. Kiểm toolbar lookup kế tiếp thêm dòng thứ 102. Snapshot của từng mốc nằm trong ZIP; probe không đổi focus để chụp.

ZIP giữ nguyên bytes của các file evidence đã chọn từ artifact GitHub (bỏ executable archive và các file request rỗng). Hash archive gốc và các file chọn có trong manifest. Các gói self-contained vẫn ở artifact của workflow theo thời hạn lưu trữ. Report cần review đã được lưu bền trong PR.

**Laptop Windows tương tác: NOT_RUN.** Lượt này được ghi độc lập theo prompt; headless, native startup và X11 không thay cho toàn bộ workflow trên laptop.

Nhận dạng checkout CI: sáu job contract/editor dùng chính PR head SHA nêu trên. Workflow repository-foundation dùng checkout mặc định của GitHub tại PR merge ref. Local repository validator đã chạy PASS trên chính head SHA trong hồ sơ Linux; tổng 7/7 là số checks thành công của PR.
