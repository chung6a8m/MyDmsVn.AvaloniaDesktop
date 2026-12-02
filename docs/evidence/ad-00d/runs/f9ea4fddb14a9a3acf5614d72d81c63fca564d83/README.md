# AD-00D — Hồ sơ source `f9ea4fd`

[Source đã chạy](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/commit/f9ea4fddb14a9a3acf5614d72d81c63fca564d83) · [PR #5](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/5) · [Hồ sơ tổng](../../README.md).

| Lớp | Kết quả | Bằng chứng |
| --- | --- | --- |
| Local Debian 13 x64 | 142/142 spike, 75/75 contract, 42/42 tooling; repository/frozen/routes/whitespace PASS | [Commands, manifest, XML/log](linux-x64/README.md) |
| CI ubuntu-24.04, windows-2025, macos-15 | 7/7 checks trên PR PASS; 142/142 spike trên mỗi RID; 12/12 native startup PASS | [CI, artifact digest, raw receipts](ci/README.md) |
| Native X11/Xvfb | Inline paste/undo/highlight/commit đúng LineId và toolbar lookup PASS | [CI snapshot bundle](ci/evidence.zip) |
| Laptop Windows tương tác | **NOT_RUN** | [Prompt cho lượt laptop](../../../../development/prompts/ad-00d-laptop-verification.vi.md) |

Source này dùng gói ProDataGrid 12.2.0 chính thức và Nested. Commit gắn hồ sơ có SHA riêng; kết quả trên thuộc chính source đã ghi, và mọi thay đổi source tiếp theo phải có evidence mới. Checks của PR chạy lại trên HEAD có commit evidence; đọc SHA/check tương ứng. Bộ ZIP lịch sử PR #4 tiếp tục chỉ là nguồn reuse và đối chiếu.

Nhận dạng checkout CI: sáu job contract/editor dùng chính PR head SHA nêu trên. Workflow repository-foundation dùng checkout mặc định của GitHub tại PR merge ref. Local repository validator đã chạy PASS trên chính head SHA trong hồ sơ Linux; tổng 7/7 là số checks thành công của PR.
