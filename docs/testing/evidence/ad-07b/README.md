# AD-07B — Hồ sơ qualification đa nền tảng

**Trạng thái IN_PROGRESS.** Phạm vi A gồm kiểm chứng candidate nội bộ và tài liệu bàn giao. B **NOT_REQUESTED**. AD-05B và AD-07A đã DONE. AD-06 còn IN_PROGRESS với HTTPS/SQL, viewer Linux/macOS và driver/giấy thật chưa chạy. [Roadmap](../../../roadmap/README.md) · [Blueprint](../../../roadmap/implementation-roadmap.md#ad-07b--qualification-đa-nền-tảng) · [Hồ sơ AD-06](../../../evidence/ad-06/README.md).

- Client candidate lấy từ HEAD mới nhất của `main` quan sát khi bắt đầu, `2de9661833d596cef5687d84bc4e4f77cb40c12b`. PR qualification chỉ đổi tài liệu. SHA của PR được kiểm riêng bằng CI.
- Backend contract pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. Candidate package gate dùng fixture cục bộ, không có backend artifact được chạy trong gate này.
- Candidate `1.1.0-ad07a.1`, SDK `10.0.404`, unsigned portable archive. Baseline side-by-side `13dfb93b9a31f6c512b6b18d17980010ff0fdb49`, version `1.0.0`. Định danh tải theo full SHA và checksum vì version cũng đã dùng trong AD-07A.
- [Workflow đóng gói và lệnh](../../../../.github/workflows/ad-07a-packaging.yml) · [Lượt candidate theo SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47053341369) · [Kế hoạch](../../../superpowers/plans/2026-12-03-ad-07b-qualification.md).

## Các gate

| Gate | Trạng thái hiện hành |
| --- | --- |
| G-AD-07B-01 | PASS cho package/upgrade tự động trên ba runner đã ghi và launch tương tác Windows. Phạm vi hỗ trợ desktop đầy đủ vẫn mở. |
| G-AD-07B-02 | PASS một phần Windows cho tab mẫu và hiển thị Unicode. IME composition, lookup nghiệp vụ, mixed DPI, accessibility và các ca dialog/in còn mở. |
| G-AD-07B-03 | PASS phần fixture cục bộ của package. Offline → reconnect → chủ động gửi → đối soát qua HTTPS/SQL trên cùng candidate là NOT_RUN. |

[Support matrix và checklist](support-matrix.md) · [Hướng dẫn sử dụng và xử lý sự cố](usage-and-troubleshooting.md).


## Candidate và kiểm tra độc lập archive

| RID | Môi trường runner | SHA-256 archive .tar.gz | Tệp đối chiếu |
| --- | --- | --- | ---: |
| [win-x64](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47053341369/artifacts/15694665004) | Windows Server 2025 build 26100 AMD64, tiến trình CI | `42edfa1b31c3c48f3bf51a81c34f7d7660078b8560e431ba13eb2248ddce9bee` | 294 |
| [linux-x64](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47053341369/artifacts/15694445882) | Ubuntu 24.04 x86_64, glibc 2.39, X11 bằng Xvfb | `5c3612655b7655300878bc2bc68b6cd6069da7ca36045583958ca8dc3439243a` | 292 |
| [osx-arm64](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47053341369/artifacts/15694320530) | macOS 15.8.2 arm64, tiến trình CI | `5afe5f0b47f29a72ff743337cd48308ca8dfd613e8cd882f58d502cd2911193b` | 292 |

**3/3 jobs**, self-contained .NET 10.0.15. Bắt đầu bằng `gh workflow run ad-07a-packaging.yml --ref main`, kiểm lại head SHA của run, rồi tải bằng `gh run download 47053341369 --pattern 'ad-07a-*-2de9661833d596cef5687d84bc4e4f77cb40c12b'`. Trên Windows, Python 3.14.1 tính lại SHA-256 của ba archive và 878 tệp bên trong, đối chiếu manifest, checksum, hash lockfiles và 30 raw receipts. [Record lưu cùng PR](package-evidence.json) giữ hash của manifest, các receipt, danh tính package và kết quả storage. Digest của ZIP bao ngoài lấy từ metadata GitHub. GitHub giữ artifact 14 ngày.

Mỗi RID chạy 5 lượt apphost thành công với fixture tổng hợp và **0 HTTP RequestStart**. Bốn lượt dùng bản trước, một lượt chạy candidate sau nâng cấp. Receipt kiểm raw draft, layout, pending identity và fence cùng origin. Hai database giữ nguyên hash qua cài dở, nâng cấp, gỡ và quay lại bản trước. Ca máy sạch, signing/notarization và hiệu năng desktop **NOT_RUN**.

## Windows 11 tương tác

2026-12-03 từ 06:56:16 đến 06:59:37 UTC theo log startup/shutdown. Windows 11 Home Single Language 26H2 x64 build 26300.9974 trên laptop, desktop Win32 tương tác, một màn hình 1920 × 1080, DPI hệ thống 96 (100%), input en-US. Chạy `MyDmsVn.AvaloniaDesktop.exe` từ thư mục tạm ngoài checkout sau khi giải nén và xác minh toàn bộ 294 tệp từ archive `win-x64` trong bảng. Các đường dẫn settings/drafts/pending/logs của ứng dụng desktop chưa có trước lượt chạy. Khởi chạy bằng PowerShell Start-Process từ thư mục cài, thao tác chuột/phím qua Computer Use và đọc focus/value qua UI Automation. Backend **N/A** cho lượt này. SHA-256 record vòng đời là `8349febe87e6699bcba98e52f366aa5f6aa3c959c1d1e960795128609c2de430`. [Record startup/shutdown](windows-lifecycle.json).

| Ca | Quan sát |
| --- | --- |
| G-AD-07B-01 · launch | Cửa sổ MyDmsVn mở và hiện Không gian làm việc cùng trạng thái Sẵn sàng. Sau khi trả ô mẫu về rỗng, Alt+F4 đóng cửa sổ và log ghi shutdown. Lượt mở lại 07:00:50–07:01:54 UTC phục hồi tab mẫu đang active với ô nhập rỗng. |
| G-AD-07B-02 · workspace | Ctrl+3 mở Chứng từ mẫu A. **Tách cửa sổ** mở một cửa sổ riêng. Tab từ ô nhập chuyển focus đến **Đưa về thanh tab**. Enter ghép lại, tab active và giữ nguyên nội dung. |
| G-AD-07B-02 · text/UIA | Chèn chuỗi literal `Tiếng Việt có dấu – AD-07B` vào ô ghi chú mẫu. Chữ hiển thị đủ dấu, giá trị và focus đọc được qua UI Automation. Native IME composition, TextPattern selection và screen reader vẫn NOT_RUN. |
| G-AD-07B-02 · hủy thoát | Alt+F4 hiện hộp thoại xác nhận cho nội dung chưa lưu. Lần thử gửi Escape tới cửa sổ shell khi hộp thoại đang mở không xác nhận được hành vi Escape khi focus ở hộp thoại. Công cụ chỉ liệt kê cửa sổ shell là đích độc lập, vì vậy ca Escape tại modal vẫn chưa xác minh. Nút **Tiếp tục nhập** đóng hộp thoại và giữ nguyên ghi chú. |

Scope đã đăng xuất. Nút lưu nháp bị khóa theo yêu cầu đăng nhập. Máy có LocalDB và chứng thư localhost Development. Lượt này chạy khi chưa có deployment Development đã xác minh với fixture phù hợp, nên HTTPS/SQL end-to-end là NOT_RUN. Linux chỉ có Xvfb ở lượt package, macOS chỉ có job CI. X11 tương tác, XWayland, native Wayland và macOS desktop đều còn mở. Các probe HTTPS/SQL, lookup và PDF trên SHA trước được dẫn trong [support matrix](support-matrix.md).

## Gate repository và runtime

Windows x64 build 26300, Python 3.14.1, SDK 10.0.404. Lệnh AD-00A theo [build/release](../../../development/build-and-release.md): validator, whitespace, tooling 48/48, verify 187 tệp frozen, 57 route pairs với 0 thiếu/thừa/trùng, locked restore và contract 75/75. Runtime boundaries đạt 5 project, 7 edges. Tooling/contract có 0 lỗi và 0 skip.

Candidate source đã qua [foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47052686291), [contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47052686305), [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47052686410) và [runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47052686340). Mỗi RID có 142/142 Nested, API 317/317, Core 95/95, Platform 57/57, Desktop Headless 125/125. Release build 0 warning/0 error. Các suite trên 0 fail/skip. Runtime startup/shutdown của workflow AD-01A là lượt riêng với artifact riêng.

## Main CI verification 2026-12-03

**SOURCE_MERGED / MAIN_CI_VERIFIED** cho phạm vi tài liệu và evidence candidate của [PR #19](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/19). AD-07B vẫn **IN_PROGRESS**, B **NOT_REQUESTED**. Merge lúc 07:51:35 UTC ngày 2026-12-03. Final PR HEAD `155ae51f807d811a9613c2bf39ee4f6daf76c063`; main merge `4d425b132e45e53d28a2dcfba0f23f6969432a5e`. Compare hai SHA không có file thay đổi. [Review vòng 3](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/19#pullrequestreview-6165605027): F19-01..04 VERIFIED FIXED, không finding mới, MERGE READY trong phạm vi tài liệu/evidence. Final PR CI 10/10; Main CI được xác nhận riêng theo push tại merge SHA.

### Main Full CI

| Workflow | Kết quả |
| --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426391) | 1/1 |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426275) | 3/3 |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426304) | 3/3 |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426328) | 3/3 |

**10/10 jobs success** trên đúng merge SHA. Đã đọc log cả 10 job: repository validator và whitespace PASS; mỗi OS tooling 48/48, contract 75/75, API 317/317, Core 95/95, Platform 57/57, Desktop Headless 125/125, Nested spike 142/142. Tổng 859/859 mỗi OS, 2577/2577 lượt test trên ba OS, 0 lỗi/failed/skipped/not-run trong các suite .NET, Python tooling OK. Corpus 187 tệp, 57 method/path pairs, 0 missing/extra/duplicates; Release build 0 warning/error, runtime boundaries 5 projects/7 edges. Ubuntu tái lập HTTPS OpenAPI capture khớp bytes. Runtime startup/shutdown smoke PASS 3/3 RID; không coi đây là qualification desktop tương tác.

| RID | Main runtime job | Runtime artifact (ZIP SHA-256 từ metadata GitHub) |
| --- | --- | --- |
| win-x64 | [Log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426328/job/144097609410) | [15696393948](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426328/artifacts/15696393948) — `b34dd05b2ce08a08effd2f2ccbf6fac8dad61c57cf3eccf25dc5d32acc7af41b` |
| linux-x64 | [Log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426328/job/144097608836) | [15696848397](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426328/artifacts/15696848397) — `e2716692005fd7f07f2538a783f84e1df2cd37f602624da71ad3e608788bb08d` |
| osx-arm64 | [Log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426328/job/144097609393) | [15695979051](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47061426328/artifacts/15695979051) — `7270a9c59296e34c22834bc6e64e6ca2b6c38cb7b460ac5a60a8adf828c3292a` |

### Candidate và phạm vi còn mở

- Candidate qualification vẫn là source `2de9661833d596cef5687d84bc4e4f77cb40c12b`, backend contract `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, [package run 47053341369](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/47053341369) 3/3 RID. Kiểm lại metadata 3/3 artifact ID, ZIP digest và source SHA khớp [package-evidence.json](package-evidence.json), artifact chưa expired tại thời điểm kiểm tra. Hồ sơ giữ 878 file count và 30 raw receipt hashes của lượt candidate. Lượt xác nhận main này không tải lại archive để tái hash raw bytes, không chạy lại native/HTTPS-SQL; không chuyển các số liệu package sang merge SHA. Runtime artifacts trong bảng trên là lượt khác.
- G-AD-07B-01: package/upgrade fixture và launch Windows trong phạm vi hồ sơ candidate. G-AD-07B-02: native IME composition, lookup nghiệp vụ, mixed DPI, accessibility, picker/viewer/printing và Linux/macOS desktop tương tác vẫn còn mở. G-AD-07B-03: offline/reconnect/manual send/recovery xuyên suốt trên cùng candidate với HTTPS/SQL vẫn NOT_RUN. Checklist a1/a2 đã được review đúng session lifecycle, không phải bằng chứng native PASS.
- Giữ archive và receipts ở nơi lưu trữ được phép trước khi hết hạn retention 14 ngày, hoặc tạo lượt candidate mới với provenance riêng; metadata/hashes không thay thế raw bytes. Signing/notarization, clean-machine và performance qualification chưa chạy.
- [AD-06](../../../evidence/ad-06/README.md) qualification và AD-01B mixed DPI vẫn IN_PROGRESS. AD-09 vẫn NOT_STARTED. Không tuyên bố hỗ trợ desktop/production, không publish release, không kích hoạt B. Tiếp tục theo [support matrix](support-matrix.md) với exact artifact và fixture Development có kiểm soát.
