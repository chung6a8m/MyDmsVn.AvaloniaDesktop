# AD-03A — Hồ sơ kiểm chứng Product Catalog

Baseline client `7096a9c9ca6d13949e35b5c55879c14048563ae3`. Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Kế hoạch](../../superpowers/plans/2026-12-02-ad-03a-product-catalog.md) · [Lệnh chạy và hướng dẫn sử dụng](../../development/build-and-release.md#ad-03a--product-catalog).

## Phạm vi theo lớp

| Lớp | Tình huống |
| --- | --- |
| Contract và API | DTO đọc/ghi Product, fingerprint, kind, quyền, concurrency và transport. |
| Core và lưu trữ | Chốt intent, fence theo HTTPS origin, exact resolution, giữ pending nếu thiếu bằng chứng. |
| Avalonia Headless | Điều hướng shell, lookup có debounce, lỗi theo snapshot, đổi actor, re-auth và response đến muộn. |
| HTTPS và SQL | Probe trên Host pin với TLS localhost, fixture tổng hợp và oracle đọc từ SQL. |
| Native package | Startup/shutdown ngoài checkout, kiểm hash của artifact theo RID thực tế. |

## Gate local trên Windows

Implementation commit `ab769f65a53d9a9de4273e96dd37eaa10ae1598a`. Windows 11 x64 build 26300, Python 3.14.1, SDK 10.0.404, runtime .NET 10.0.15.

| Gate | Kết quả |
| --- | --- |
| Repository validator, `git show --format= --check HEAD`, `git diff --check`, `git diff --cached --check` | PASS |
| AD-00A tooling, importer offline, route inventory | 45/45, 187 blobs đúng hash và 57 cặp method/path |
| AD-00A locked restore và xUnit contract | 75/75 |
| Runtime boundaries, locked solution restore và Release build | 5 project, 7 cạnh dependency, 0 cảnh báo và 0 lỗi build |
| AD-02A và AD-03A API | 199/199 |
| AD-02B Core và Platform | 16/16 và 25/25 |
| Avalonia Headless | 61/61 |

Tổng 421 test local đã chạy, 0 lỗi và 0 bỏ qua. Chạy report XML của mỗi suite xUnit qua `verify-test-results.py --require-nonzero --allow-skipped 0`. [Các lệnh tái lập](../../development/build-and-release.md).

Package self-contained `win-x64` chạy startup/shutdown ngoài checkout, mã thoát 0, notices của 37 package. SHA-256 archive `343e502663b8dca0280e8036c77258e18b9b39bcc60d127567b7be16d97bc445`. SHA-256 lockfile ứng dụng `4580ef2ccd1c17638cbbce16083ed9781b7847eaff8727be11aac22015350da2`. Phần tương tác Product trong lượt này chạy Avalonia Headless.

## HTTPS và SQL

Bốn lượt chạy trên client `ab769f65`, `c7d756cd`, `d4d68521` và `aec8d9f2` với cùng backend pin đạt 9/9 ca mỗi lượt, 0 lỗi và 0 bỏ qua. Oracle xác nhận đúng một Product mới, bốn write journal, một terminal conflict và zero stock ledger. Lần phục hồi sau mất ACK và ca thu hồi quyền giữ nguyên số đếm. [Hồ sơ HTTPS/SQL và receipt](HTTPS-SQL.md).

## CI

Implementation commit đạt 10/10 jobs. Mỗi job runtime chạy API 199/199, Core 16/16, Platform 25/25 và Headless 61/61, rồi startup/shutdown ngoài checkout. [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46851322264) · [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46851322245) · [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46851322344) · [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46851322292).

| RID / runner | Artifact ID | SHA-256 ZIP từ upload log |
| --- | ---: | --- |
| `win-x64` / `windows-2025` | 15590375562 | `66f2c54da883e3c58c825a3c079e522f1101250082163512ae1204bb4ec750f4` |
| `linux-x64` / Ubuntu 24.04 X11/Xvfb | 15589116430 | `b51798ba94e956dde8b48744b5594e75dfa9fded0de816836807cf3eeb438c48` |
| `osx-arm64` / macOS 15 Apple Silicon | 15590200328 | `79bf4114b0cd6f237bbffb1ef2969eac36e137ca3859c71e00fb690a1e352828` |

Kết quả CI của HEAD PR hiện tại nằm tại [PR #10 checks](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/10/checks).

## Review

- Liên kết kết quả COMMITTED với operation ID của editor. Một thao tác khác giữ fence không thay nội dung editor hiện tại. Nếu chưa có kết quả exact cho yêu cầu đã giữ journal, editor tiếp tục giữ trạng thái cần đối soát.
- Giữ phần nhập chưa lưu khi phiên bị gián đoạn trong cùng tiến trình. Nội dung tách theo hồ sơ kết nối, origin và actor.
- Route đối soát Product vào màn hình **Sản phẩm**. Kiểm tra chung trong **Kết nối** giữ journal Product nguyên để editor đọc lại đúng kết quả.

### Findings trên PR #10

- **F10-01.** Editor giữ tương quan của đúng thao tác qua lần đăng nhập lại. Core ghi nhận mã đã chuẩn bị trước khi gọi journal và đánh dấu đã giữ chỗ sau khi journal xác nhận. Nếu journal đã commit nhưng lời gọi cũ chưa tiếp tục, chỉ kết quả cuối được đối soát từ đúng bản ghi mới có thể khớp mã đã chuẩn bị. Các ca Headless bao gồm Create COMMITTED sau đăng nhập lại, Update NOT_EXECUTED, xác nhận trong khoảng giữa commit journal và lúc bên gọi tiếp tục, và giữ khóa khi Clear không có chứng cứ.
- **F10-02.** Sau COMMITTED, nút đọc lại hiện ngay khi có ID đã xác nhận. Ca Headless dùng giao diện thật, cho lần đọc đầu bị từ chối hoặc phiên hết hạn rồi đọc lại cùng ID bằng đúng tài khoản. Chỉ có một lần kiểm journal và không có mutation mới.

- **F10-03.** Khi transaction xóa pending commit, Core giữ kết quả exact trong bộ nhớ theo hồ sơ và actor. Nếu phiên cũ kết thúc trước khi editor nhận kết quả, lần kiểm tra sau đăng nhập dùng endpoint được bảo vệ để kiểm lại đúng kết quả. Journal đang có thao tác mới được ưu tiên. Trường hợp đã xác nhận NOT_EXECUTED vẫn yêu cầu baseline có quyền hiện tại và thao tác lưu mới. Headless dừng bên gọi sau commit để kiểm tra Create, đối soát khi chưa mở editor, xác nhận NOT_EXECUTED và pending mới.
- **F10-04.** Biên nhận c7d756cd được giữ nguyên byte cạnh hồ sơ ab769f65. Mỗi biên nhận ghi đúng source, backend và kết quả oracle đã chạy. [Các lượt HTTPS/SQL](HTTPS-SQL.md).

- **F10-05.** Kết quả đã settle nhưng chưa đọc lại được có trạng thái riêng. Khi journal trống, trạng thái này vẫn giữ tương quan của editor đang chờ kết quả và cho phép thao tác độc lập qua admission và durable reservation thông thường. Headless kiểm lượt kiểm tra tiếp theo sau khi đối soát mục mới, một yêu cầu tạo độc lập mang ID mới và đối chứng khi journal vẫn unresolved.

Kết quả của commit sửa review nằm trong [PR #10](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/10). Hồ sơ HTTPS/SQL ở trên vẫn ghi riêng đúng SHA đã chạy trên backend.

B là **NOT REQUESTED**.

## Closeout 2026-12-02

**DONE — phạm vi A của AD-03A, Product Catalog.** [PR #10](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/10) đã merge tại final PR HEAD `7acfe8eb2704a21a8788eadbdd4cfe92c5dddf73`; main merge commit `0db9c12c44bcf674a61a85df7448249f49c139ca`. [Compare PR HEAD với merge HEAD](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/7acfe8eb2704a21a8788eadbdd4cfe92c5dddf73...0db9c12c44bcf674a61a85df7448249f49c139ca) không có file thay đổi. Review vòng 4 ghi MERGE READY, F10-01 đến F10-05 FIX VERIFIED. Năm inline thread còn chưa được đánh dấu resolved trên GitHub, không phải finding mới. [Checkpoint sau merge](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/10#issuecomment-7343162919).

### Main Full CI (push, exact merge SHA)

| Workflow | Kết quả |
| --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46865556772) | 1/1 job |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46865556719) | 3/3 jobs |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46865556716) | 3/3 jobs |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46865556730) | 3/3 jobs |

Tổng **10/10 jobs success**, không còn job pending, failed hoặc cancelled. Đã đọc log runtime cả ba RID: mỗi RID 199/199 API + 16/16 Core + 25/25 Platform + 70/70 Avalonia Headless = 310/310, zero errors/failed/skipped/not run; locked Release build 0 warning/0 error; package startup/shutdown ngoài checkout PASS. Đã đối chiếu log Contracts trên ba OS: 45/45 tooling, 75/75 contract, 187 corpus files, 57 cặp method/path, missing=0, extra=0, duplicates=0. Kestrel capture chỉ thuộc Ubuntu job. Nested spike đạt 142/142 Headless mỗi RID, zero errors/failed/skipped/not run; bốn native launch cho mỗi RID (Sales/stress 10.000 dòng, vi-VN/en-US) PASS, không suy ra Product native interactive PASS. Foundation validator và whitespace gate trên merge SHA PASS.

| RID / runner | Runtime job | Artifact ID — SHA-256 ZIP theo metadata và upload log |
| --- | --- | --- |
| win-x64 / windows-2025 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46865556730/job/143405865164) | 15594428529 — `add636394482af179fb4709eee79d17a57db30e94c75b1ad0f64063890559d28` |
| linux-x64 / Ubuntu 24.04 X11/Xvfb | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46865556730/job/143405865678) | 15596670084 — `cbe8b21be42702cc373fa334d1b64840c11193037fe1be33fe31b401633f7644` |
| osx-arm64 / macOS 15 Apple Silicon | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46865556730/job/143405865752) | 15594678828 — `9bb59ba93370a64381c976f7e8f2b42cae0fa848cc52cb41540f271a52f89dc3` |

Ba artifact mang đúng merge SHA trong tên, chưa hết hạn tại thời điểm kiểm tra; ID và digest khớp upload log. Chưa tải/giải nén hoặc tự tính hash byte ZIP của ba artifact trong closeout này. PR HEAD có 10/10 jobs, local Windows 430/430 (45 tooling, 75 contract, 199 API, 16 Core, 25 Platform, 70 Headless; trong đó Product Headless 23/23) theo hồ sơ PR; không chuyển kết quả local thành lượt chạy mới trên main.

### HTTPS/SQL — evidence đúng source

Giữ nguyên bốn receipt lịch sử trong [hồ sơ HTTPS/SQL](HTTPS-SQL.md). Lượt cuối client `aec8d9f2f48d4c90274a1704af2797159cf6aca3`, backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, Windows 11 x64 build 26300, SDK 10.0.404, .NET/ASP.NET Core 10.0.15, SQL Server 2019 Express LocalDB 15.0.4382.1 x64, schema18 tổng hợp, TLS localhost, WEB5, Desktop API, Master Write bắt buộc và catalog-rowversion-v1. Đọc trực tiếp và tính lại SHA-256 hai Git blob ở merge SHA; khớp [receipt](runs/aec8d9f2f48d4c90274a1704af2797159cf6aca3/https-sql.receipt.json) `9b79ef135b2305800c469829805f7d1faa071cb442c99338d64b225e0a29e582` và [scenarios](runs/aec8d9f2f48d4c90274a1704af2797159cf6aca3/https-sql.scenarios.json) `64ba9a34e4362693fdd5342baa9709ec9f9245172f3aaa61ac8e1a67b9e142ca`.

| Mốc | Products | MasterWriteJournal | MasterWriteTerminalAudit | StockLedger |
| --- | ---: | ---: | ---: | ---: |
| Before | 1 | 0 | 0 | 0 |
| After dispatch | 2 | 4 | 1 | 0 |
| After recovery | 2 | 4 | 1 | 0 |
| Before/after permission revocation | 2 | 4 | 1 | 0 |

Receipt 9/9, 0 fail/skip, targetInvariant PASS. Delta (+1,+4,+1,0); một Create, hai Update, một SetActive và một terminal conflict, zero stock posting. Probe kiểm exact certified NOT_EXECUTED ở stale race, fresh baseline và chỉ clear cho new intent; mất ACK giữ durable intent, khác actor giữ origin fence, actor gốc settle COMMITTED và đọc lại có quyền, zero resend. Thu hồi quyền trong cùng session không phát mutation. Các race F10-01–05 về editor/session và settlement handoff được kiểm riêng bằng Headless/controlled tests, không suy rộng toàn bộ ma trận fault injection sang SQL thật.

[Compare code SHA đến PR HEAD](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/aec8d9f2f48d4c90274a1704af2797159cf6aca3...7acfe8eb2704a21a8788eadbdd4cfe92c5dddf73) chỉ thay bốn file evidence/docs; PR HEAD và merge tree giống nhau. Evidence SQL áp dụng cho source unchanged, không có lượt SQL mới trên main và không ghi SQL PASS trên merge SHA. Closeout không tự chạy lại Host/LocalDB.

### Ranh giới closeout và handoff

- Product Catalog có list/search/detail, Create/Update/SetActive, quyền/kind/capability và original rowversion, conflict/readback, exact recovery. Giữ journal live fail-closed và phân biệt settled-but-unavailable với unresolved pending. Không tự replay, không đổi backend contract hay feature flags.
- Nội dung Product chưa lưu chỉ giữ trong RAM theo hồ sơ/origin/actor trong cùng tiến trình; journal pending bền vững qua restart. Không claim crash bảo toàn unsaved editor, mã hóa SQLite, hoặc durable handoff của kết quả đã settle trong RAM qua restart.
- Native Product interactive, active IME, accessibility, mixed DPI và qualification phát hành chưa được chứng minh bởi startup/shutdown hoặc spike. B NOT_REQUESTED; không mở rộng claim production readiness.
- AD-01B vẫn IN_PROGRESS vì mixed DPI/đổi màn hình vật lý; AD-03B NOT_STARTED, là increment tiếp theo (Customer, Warehouse, Employee), giữ DTO/quyền/validation/rowversion riêng từng feature và dùng lại exact write/recovery coordinator, không tạo generic bypass. AD-04A/04B sở hữu Sales editor/server draft/posting.
- Closeout chỉ cập nhật tài liệu và [ma trận nghiệm thu](../../testing/acceptance-matrix.md#ad-03a--product-catalog); không sửa runtime, backend pin, package, contract corpus hoặc dependency roadmap.
