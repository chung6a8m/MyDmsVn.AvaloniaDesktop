# AD-00C — Chứng cứ qualification của grid

Các số đo dưới đây thuộc đợt đầu. [Đợt qualification tập trung](focused-qualification/README.md) lưu baseline laptop, các ca tái hiện lại và so sánh hai renderer trên cột Sales.

Phạm vi là spike synthetic, dữ liệu 10.000 dòng × 40 cột. [Quyết định và phần cần Owner chốt](../../decisions/ad-00c-grid-qualification.md) · [Prompt kiểm tra Windows](../../development/prompts/ad-00c-laptop-verification.vi.md) · [Lệnh build và launch](../../../spikes/ad-00b/README.md).

## Đối chứng và kết quả headless

AD-00B dùng NuGet ProDataGrid 12.2.0. Nested giữ 920 cell có content cho 23 row controls; tiêu chí virtualization ngang FAIL, quyết định editor INCONCLUSIVE. Ở main sau merge PR #2, `67a1fd6f07914829e5640ad792877e090ed402f9`, ba runner chạy 50/50 tests và mở package của từng RID. Đây là lịch sử của package cũ. [AD-00B](../ad-00b/README.md) · [Spike CI main, attempt 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46648974794/attempts/2).

Patch giữ quan hệ cha/con của editor khi layout ngang vẫn dùng đúng cell. Test trước patch nhập `-`, cuộn ngang rồi gõ `7` mất focus và không nhận ký tự tiếp. Cùng test sau patch giữ nguyên editor và LineId, raw `-7`, caret 2, focus true và 0 commit. Negative control Flat có 41 attached cells ở cạnh row trong visual tree; phép đếm chỉ dưới row cho 0. Probe mới phát hiện retained fallback của column/binding không tương thích. Không gọi GetCellContent hoặc đăng ký CellPrepared/CellClearing khi đo. [Probe](../../../spikes/ad-00b/GridLookupDock.Spike/Diagnostics/GridProbe.cs) · [Tests](../../../spikes/ad-00b/GridLookupDock.Spike.Tests/VirtualizationHeadlessTests.cs).

Đo tại `2f3f416742d13a1be3ecf1c989cc989384fa7994`, Linux x64, SDK 10.0.404/runtime 10.0.15, headless window 1280 × 800 DIP, row 32 DIP. Full spike 63/63, contracts 75/75 và tooling 28/28. Mỗi pha idle có ba lượt đi/về. Số liệu là khoảng min–max của 6 endpoint mỗi pha. Thời gian và allocation trên UI thread gồm dispatcher/layout và một render tick. Snapshot, assert và ghi log nằm ngoài phần đo.

| Pha | Virtualized, ms / bytes cấp phát | Nested, ms / bytes cấp phát |
| --- | --- | --- |
| Dựng fixture và view | 16,19 / 4.230.928 | 35,65 / 4.201.992 |
| Show + layout/render đầu | 74,49 / 9.925.680 | 561,32 / 82.980.144 |
| Ngang | 0,98–1,85 / 29.456–100.176 | 7,95–286,04 / 101.976–34.362.912 |
| Dọc | 0,75–2,02 / 23.568–116.200 | 73,69–93,60 / 6.186.872–7.370.512 |
| Kết hợp | 1,15–1,32 / 35.096–60.704 | 46,67–88,24 / 3.915.448–5.929.264 |

Ở đầu, cả hai hiện slot 0–22 và cột 0–10; góc cuối hiện slot 9977–9999 và cột 29–39. Candidate có 1 surface, 11 kế hoạch vẽ cột, 23 logical rows, 0 row/cell controls và 0 populated cells trong các mẫu idle này. Nested giữ 920 owned/populated/attached cells. Khi sửa, candidate tạo một compatibility row gồm 40 populated cells, một cell editor gắn vào visual tree. Kết thúc row edit giải phóng các cell đó. Các số đo thời gian là quan sát của môi trường này.

**Cuộn ngang và dọc có kết quả khác nhau.** Editor giữ focus khi cuộn ngang và nhận phím tiếp theo. Khi cuộn dọc hoặc kết hợp đưa dòng đang sửa ra khỏi vùng hiển thị rồi quay lại, editor gắn trở lại, đúng LineId/raw/caret nhưng focus=false. Kiểm tra laptop phải gõ tiếp trước mọi thao tác lấy lại focus.

## Nguồn và lockfile theo revision

Ở candidate `c70c12d40738c7ee687372efb082cef94b579554`, grid là project reference `Avalonia.Controls.DataGrid/12.2.0-mydmsvn.1`, upstream `8ea600f0659664a1ec572716a261f6c349a02de4`, public key token `c8d484a7012f9a8b`. Aggregate SHA-256 của 387 file source/theme sau patch là `2ed64c6f19b0350b8cab95263b074d026f46964d454acdfa7639c6e583f9dcf1`. Hai bản MIT notices đi trong package; FormulaEngine và FormulaEngine.Excel vẫn dùng package 12.2.0. [Manifest](../../../spikes/ad-00b/ProDataGrid.Patched/upstream.json) · [Giấy phép và public signing](../../../spikes/ad-00b/ProDataGrid.Patched/README.md) · [Inventory NuGet lịch sử AD-00B](../ad-00b/dependencies.md).

| Lock của candidate `12.2.0-mydmsvn.1` | SHA-256 |
| --- | --- |
| [App](../../../spikes/ad-00b/GridLookupDock.Spike/packages.lock.json) | `2fab67131f6eb814ea1ddb01d6cd0662e4f8dfb6c977a8e89ad7d7b6bda9214f` |
| [Tests](../../../spikes/ad-00b/GridLookupDock.Spike.Tests/packages.lock.json) | `e1ceeb0baffb06a1903075c7591b00c978ea0df86b18a29fa00ed9399f157fe0` |
| [Patched grid](../../../spikes/ad-00b/ProDataGrid.Patched/packages.lock.json) | `9d58a885fb7dde145f36a311984a6e62c43a00eede4061ef0e156acfbe90b33d` |

## Kiểm chứng package và native

Trên Linux x64 của môi trường triển khai, bản có CLI/receipt chạy được 78/78 spike, 75/75 contracts, 35/35 tooling ở commit ban đầu a1f57be; không skip. Source verifier kiểm 387 file, corpus 187 file, inventory 57/57 route. Bộ headless mở Dock document thật, lấy receipt ở cả hai chế độ và kiểm seed/lookup-added culture. Trong cửa sổ Dock 1280 × 800 DIP của lần chạy này, cells viewport 1278 × 612 DIP, 20 logical rows; candidate 0 cell controls, Nested 800 populated cells. Linux publish self-contained thu notices cho 32 dependency, gồm runtime. SHA và hash thực tế của từng build nằm trong artifact/PR; số liệu startup headless này chưa xác nhận native launch.

[Workflow](../../../.github/workflows/ad-00b-spike.yml) checkout PR head, chạy xUnit với XML nonzero và không skip, kiểm source hash, publish self-contained, thu notices rồi đóng archive cho win-x64, linux-x64 và osx-arm64. Mỗi renderer chạy trong process mới, working directory tạm bên ngoài package. Job Linux giữ thêm X11 clipboard/undo/lookup. Artifact `spike-<RID>-<full SHA>` gồm archive, XML, commit, SDK/platform và thư mục evidence. Dùng link/check đúng SHA từ PR để đọc kết quả thực thi.

Bộ kiểm sau review chạy 80/80 spike, 75/75 contracts và 45/45 tooling, gồm hai culture cho cả hai renderer và hồi quy coverage/gzip. Harness đối chiếu mọi file và thư mục trong archive với publish, gồm toàn bộ runtime, dependencies và notices; kiểm SHA-256 từng file và đầy đủ bit quyền POSIX (đọc, ghi, thực thi và các bit đặc biệt). Harness đọc gzip tới cuối để xác minh CRC và độ dài stream. Extent của cả hai trục phải hữu hạn, lớn hơn viewport và offset khởi động bằng 0. Ở gốc, dãy header phải liên tục, khớp tổng độ rộng cột cố định tại mép cells viewport (chừa 1 DIP làm tròn); logical rows 32 DIP phải phủ chiều cao thực, được dư tối đa hai slot. Surface có thể thêm một render plan ở mép cột.

Mỗi `launch-<renderer>-<culture>.json` là snapshot UI gốc. File `.result.json` kiểm hash DLL thực sự load với output publish và archive, so sánh FullName, InformationalVersion gồm patch + full client SHA, ghi hash nguồn/locks/SDK pin/package và SHA-256 của receipt. Cửa sổ phải có vùng cells thực, slot/LineId/cột hiển thị; requested Virtualized chạy retained fallback, surface chưa có render plans, hoặc zero cells do display trống đều không đạt. OS accessibility có thể tạo row controls trong khi surface vẫn vẽ. Receipt startup giới hạn cả union owned rows (gồm recycle pools) theo chiều cao client / 32 DIP làm tròn lên + 2 dòng biên; dùng toàn bộ client để chừa layout ban đầu của Dock. Ghi row backend riêng và chỉ xác nhận rowless khi có số đo thực. Receipt `PENDING` hoặc `ERROR` cùng stderr thể hiện quan sát cuối/điểm lỗi.

Windows laptop native interaction, active IME, mixed-DPI và UIA của candidate đang chờ: **NOT_RUN trong môi trường triển khai Linux không có display server**. Headless preedit, startup receipt và gõ Telex đã sinh ký tự là ba bằng chứng khác với native composition đang hoạt động. CI không đóng thay các ca laptop. Ghi khả năng nhập tiếp, Dock, IME, DPI và những counter thật sự quan sát được theo [prompt](../../development/prompts/ad-00c-laptop-verification.vi.md).

## Lần kiểm laptop Windows ở PR #3 trước khi sửa

Tại `c70c12d40738c7ee687372efb082cef94b579554`, Windows 11 x64 build 26300.9974, một màn hình 1920 × 1080 ở 100%, SDK 10.0.404, tooling đạt 45/45, contracts 75/75, spike 80/80, không skip. Bốn process startup (hai renderer × hai culture) đều đạt. Tại client 1280 × 800 DIP, Virtualized có 19 logical rows, 1 surface, 11 render plans và 0 owned/attached cells. Nested có 19 row controls và 760 populated cells. Archive win-x64 có SHA-256 `1a2bc2b64197f61308f61dc2d8db5cda33875d4237002b57c4a13c342205b1c9`, DLL grid đã load có SHA-256 `74364152a6cc11475dc4b1e3405ee452103ca4f7dd88aa718ea0a0ca98f2ed85`.

Thử bằng chuột và bàn phím Windows sau khi mở process interactive mới ghi nhận hai lỗi mà startup receipt không phát hiện.

- Trong giao diện tối, Virtualized có tiêu đề nhưng phần thân nhìn trống. Chọn một hàng làm chữ đen hiện trên nền xanh của hàng được chọn. Nested hiển thị được nội dung và Gift cả trên các hàng chưa chọn.
- Với cả hai renderer, mở Số lượng, chọn hết rồi gõ `-`. Kéo thumb ngang tới “Cột thử 40” rồi trở về. Gõ ngay `7` vẫn chỉ thấy `-`. Trong process Virtualized độc lập, cùng phép thử bằng bánh xe ngang cho kết quả `-7`. Không click lại editor giữa lúc trở về và gõ phím.

Lần chạy dùng một màn hình. Mixed-DPI chưa được kiểm. Các kết quả trên gắn với package và SHA trước khi sửa.

Bản `12.2.0-mydmsvn.2` dùng foreground của grid khi vẽ và vẽ lại surface khi foreground đổi. Ở phía spike, TextBox đang sửa giữ focus khi chuột kéo thanh cuộn ngang của chính grid đó. Bộ test có phép kéo thumb bằng chuột ở cả hai renderer và kiểm tra pixel cho giao diện sáng/tối trước và sau khi đổi theme. [Manifest của revision đang build](../../../spikes/ad-00b/ProDataGrid.Patched/upstream.json) · [Test hiển thị](../../../spikes/ad-00b/GridLookupDock.Spike.Tests/GridThemeContrastTests.cs).
