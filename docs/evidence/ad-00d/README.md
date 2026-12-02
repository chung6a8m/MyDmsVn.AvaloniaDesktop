# AD-00D — Hồ sơ Nested và lookup inline

[Quyết định Owner](../../decisions/OWN-AD-02.md) · [Thiết kế editor](../../architecture/inline-product-lookup.md) · [Ca kiểm chứng](cases.json) · [Prompt laptop Windows](../../development/prompts/ad-00d-laptop-verification.vi.md).

## Nhận dạng và kết quả của AD-00D

[PR #5](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/5) mở từ `main`, tại baseline AvaloniaDesktop `67a1fd6f07914829e5640ad792877e090ed402f9`. Branch nhận dạng là `codex/ad-00d-nested-inline-lookup`. Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Tham chiếu hành vi WinFormsKit dùng pin `5056704527c3ac19d7dc0518e8f75e482177ad0f`. SDK ghim `10.0.404`, Avalonia `12.2.0`, NuGet `ProDataGrid [12.2.0]`, renderer bắt buộc Nested.

| Lớp | Trạng thái và nơi xem |
| --- | --- |
| A — repository, locked restore, build, Headless và publish theo scope | **PASS** tại source `f9ea4fd`: [local và CI](runs/f9ea4fddb14a9a3acf5614d72d81c63fca564d83/README.md). 142 spike + 75 contract + 42 tooling local; CI ba RID và X11 đạt. Checks của HEAD hiện hành xem [PR #5](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/5/checks). |
| Laptop Windows x64 — workflow inline thực | **PASS** tại `bb0405e856bd388bfde87fc60f671adaaabcb659`, Windows 11 26H2 build 26300.9974, scale 100%. Nhận dạng gói/renderer 1/1, workflow native 10/10, spike Unit/Headless 142/142, contract 75/75, tooling 42/42. Packaged laptop launch và Stress native NOT_RUN. [Hồ sơ laptop](runs/bb0405e856bd388bfde87fc60f671adaaabcb659/win-x64/README.md). |
| UIA TextPattern selection, phát âm screen reader, native IME đang composition, mixed DPI và độ rõ nhãn tab LightDock theme Light | Backlog Workspace/qualification theo [OWN-AD-02](../../decisions/OWN-AD-02.md). |

Mỗi lần chạy laptop ghi tại `docs/evidence/ad-00d/runs/<tested-sha>/win-x64/` với full lowercase Git SHA thực tế. Bổ sung UTC timestamp, OS/build, RID, physical/VM, desktop scale và input method, .NET SDK/runtime, package version/hash và tham chiếu source. Giữ output `README.md`, `manifest.json`, `commands.json`, `results.json`. Đính kèm report, snapshots và ảnh chọn lọc qua đường dẫn tương đối. Nếu chạy lại cùng SHA, lưu lượt tiếp theo trong thư mục con mang UTC timestamp và liên kết từ run index để bảo toàn lượt trước. Các file JSON dùng UTF-8 LF. [Quy tắc trạng thái](../../testing/test-policy.md#evidence-đủ-để-review).

- `manifest.json` ghi repository, PR, tested SHA, pin, môi trường, package identity, chế độ chạy và SHA-256 cho các file evidence liên quan.
- `commands.json` ghi argv hoặc chuỗi lệnh, cwd đã rút gọn, cấu hình, exit code và report. Dùng thông tin runner thật để ghi discovered hoặc total, passed, failed, skipped, errors và not-run. Field chưa quan sát ghi `null` kèm lý do.
- `results.json` ghi từng case ID, lớp, status, hành động thực tế, kết quả quan sát, và tham chiếu command/snapshot/ảnh. Dùng `PASS`, `FAIL`, `BLOCKED`, `NOT_RUN` hoặc `SKIPPED` theo test policy. Snapshot phải đọc được dòng đích bằng LineId và giá trị sản phẩm/số/Gift trước và sau nếu ca kiểm trạng thái. Dùng `grid.inlineLookup` cho LineId, pending text, highlight, candidate, kết quả, popup, lỗi và trạng thái tải. Ở các mốc cần giữ focus, snapshot ghi `isActive=true` ở cửa sổ spike và `editor.focused=true` tại editor đang kiểm.
- `README.md` ghi tóm tắt có thể review độc lập, link source/checks chính xác, tổng counts, ca chưa chạy và lý do, và phạm vi kết luận. Lược bỏ thông tin máy hoặc đường dẫn cá nhân khỏi file đính kèm.

Commit evidence sau khi chạy có SHA riêng. Giữ `tested-sha` của source đã chạy. Nếu code hoặc workflow thay đổi sau mốc đó, ghi rõ tình trạng và kiểm lại HEAD trước khi gắn kết quả cho nó.

## Nguồn lịch sử PR #3 và PR #4

- Nguồn đối chiếu là [PR #3](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/3) tại [`5b905e4`](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/commit/5b905e4daebc1ae231f248bc8d0dc921ca16b199) và [PR #4](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/4) tại [`5abca92`](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/commit/5abca92cf2929891b2248bd4f5fd7631c00424ab). AD-00D bắt đầu từ `main` và dùng lại phần source phù hợp với Nested.
- [Bundle headless bổ sung PR #4](historical/pr4/PR4_InlineLookup_Evidence_2026-12-02.zip) ghi đúng source `5abca92cf2929891b2248bd4f5fd7631c00424ab`, Linux x64 Headless và package chính thức `12.2.0`. Kết quả là 22 case Nested được chọn và ba probe inline PASS. Bundle chứa cả đối chứng âm Virtualized stock, đối chứng patched, XML/report và giới hạn của từng lượt. SHA-256 của ZIP là `5b5acac7802c0e26e899792f51015b583a9e66fb5ff6386cf972770b760bcb8b`.
- [Evidence native PR #4](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/tree/5abca92cf2929891b2248bd4f5fd7631c00424ab/docs/evidence/ad-00c/focused-qualification) đi cùng candidate fork và các SHA lịch sử trong hồ sơ đó. Qualification AD-00C còn fail/not-run ở chính các SHA đó. Kết luận AD-00D dùng kết quả của build stock Nested ở PR mới.
