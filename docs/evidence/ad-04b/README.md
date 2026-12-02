# AD-04B — Hồ sơ kiểm chứng Sales Post

- Base client `40f4bac8b550c762a880bcf1e8ef6ac89779ab3c`, trùng `origin/main` khi fetch. Triển khai trên nhánh `codex/ad-04b-sales-post` trong checkout hiện tại.
- Backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Contract lock](../../../backend-contract.lock.json).
- ProDataGrid chính thức `12.2.0`, renderer Nested. SHA-256 archive trong cache NuGet `c36c48b062e6b408cfecf041fa28fa2e8817d3ff5c9b2151e4e62332dcd7bb56`. [Package lock](../../../src/MyDmsVn.AvaloniaDesktop/packages.lock.json).
- [Blueprint](../../roadmap/implementation-roadmap.md#ad-04b--sales-posting-và-mất-ack) · [Kế hoạch](../../superpowers/plans/2026-12-02-ad-04b-sales-post.md) · [Gate và hướng dẫn vận hành](../../development/build-and-release.md#ad-04b--sales-post-và-recovery).

## Tình huống và lớp kiểm chứng

| Ca | Kiểm tra |
| --- | --- |
| G-AD-04B-01 | Core kiểm quyền, trạng thái và rowversion gốc. API kiểm wire fixture và luồng gửi một lần. Headless kiểm xác nhận, nhấp lặp, mở lại tab và thay đổi cục bộ. |
| G-AD-04B-02 | Core và API giữ pending khi thiếu bằng chứng terminal. Probe HTTPS/SQL với journal dùng lại giữa các tiến trình, xác nhận không phát lại yêu cầu và tác động stock/valuation chỉ một lần. |
| G-AD-04B-03 | Client hiển thị mã lỗi và giá trị đã đọc từ máy chủ. Probe kiểm quyền, rowversion cũ và luật tồn kho trên dữ liệu tổng hợp. |

## Ranh giới các lượt kiểm

- Các gate tự động theo hướng dẫn build chạy locked restore, Release, contract fixtures, SQLite, Avalonia Headless và smoke startup/shutdown của package. Các số đếm và SHA thực thi được ghi trong PR.
- Hai lượt HTTPS/SQL trước và sau review đều đạt **11/11**. Oracle giữ đúng một Sales.Post COMMITTED, hai dòng stock và hai dòng valuation sau restart/đối soát. [Hồ sơ HTTPS/SQL và receipt](HTTPS-SQL.md).
- [Probe HTTPS/SQL](../../../tools/ad-04b-live/README.md) chạy Kestrel Development từ backend pin trên SQL LocalDB tổng hợp riêng. SQL oracle chỉ đọc đối chiếu operation, Sales header/dòng, stock ledger và valuation. Phép thử timeout giữ valuation gate tạm thời trên fixture và ghi nhận SQL waiter.
- WEB5 RESULT_EXPIRED và chứng nhận NOT_EXECUTED có ca contract/Core. Lượt HTTPS/SQL giữ retention và cấu hình terminal của backend pin. Tương tác native Sales và IME có phạm vi riêng với smoke startup/shutdown. B là **NOT REQUESTED**.

## Các phát hiện review đã xử lý

1. Chọn một phiếu Posted từ danh sách vẫn đọc được bản Posted có thẩm quyền khi đã mở một tab nháp cũ. Nháp có yêu cầu chờ được mở theo đúng khóa lưu cục bộ.
2. Khi nhận COMMITTED, editor lập tức lưu trạng thái Posted và rowversion từ receipt trước khi đọc chi tiết. Nếu GET bị chặn, mở lại bản máy chủ khi quyền được khôi phục sẽ tải chi tiết.
3. Trước khi dùng kết quả hoặc chứng nhận, client tính lại fingerprint từ ID phiếu và rowversion gốc rồi so với yêu cầu đã lưu.
4. F13-01 ghép CAS nháp và giữ đúng slot origin trong một giao dịch SQLite. Nếu giao dịch bị hủy hoặc rollback, không có liên kết mồ côi và không gửi POST. Lượt tranh slot giữ nguyên yêu cầu thắng. [Finding F13-01](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/13#discussion_r4772612711).
5. F13-02 ghép CAS trạng thái Posted từ exact receipt và xóa bản ghi journal tương ứng trong cùng giao dịch dưới session guard. Khi mở lại sau commit, nháp đã giữ rowversion từ receipt ngay cả khi WEB5 không còn trả kết quả. [Finding F13-02](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/13#discussion_r4772612728).

Hai kho vẫn dùng tệp SQLite riêng. Giao dịch ghép dùng tệp journal làm cơ sở dữ liệu chính, chỉ lưu metadata thao tác ở journal và yêu cầu cả hai kho dùng rollback journal bền vững. Đường khôi phục cho bản ghi được tạo bởi triển khai trước review vẫn đòi bằng chứng WEB5 khớp. Journal vắng mặt hoặc kết quả hết hạn vẫn giữ nháp chưa xác định. [SQLite ATTACH](https://www.sqlite.org/lang_attach.html).

## Closeout 2026-12-03

**DONE — phạm vi A của AD-04B, Sales posting và phục hồi mất ACK.** [PR #13](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/13) đã merge final PR HEAD `438a903650e53adc8480f7bbedb2181d54d2d933` vào main tại `c57b2a6eb707fd178076b65ad8a7cbb3001f4b62` (03/12/2026, 06:21 ICT). [Compare final PR HEAD với merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/438a903650e53adc8480f7bbedb2181d54d2d933...c57b2a6eb707fd178076b65ad8a7cbb3001f4b62) không có file thay đổi. [Review vòng 2](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/13#pullrequestreview-6160795871) xác nhận F13-01/F13-02 FIXED, MERGE READY, không có finding mới cần xử lý trong phạm vi review.

### Main Full CI — push/main, exact merge SHA

| Workflow | Kết quả cuối | Attempt |
| --- | --- | --- |
| [Foundation](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46993796568) | 1/1 | 1 |
| [Contracts](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46993796542) | 3/3 | 1 |
| [Nested editor](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46993796644) | 3/3 | 2 |
| [Runtime](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46993796470) | 3/3 | 1 |

Tổng **10/10 jobs success**. Nested attempt 1 có Windows/Linux success, macOS cancelled (không có failed step); attempt 2 có đủ 3/3 success. Không tính attempt đầu là PASS toàn workflow. Cả bốn workflow đều có head SHA đúng merge, event push, branch main. Foundation validator và whitespace PASS. Đối chiếu trực tiếp log của cả 10 jobs:

| Suite | Windows x64 | Linux x64 | macOS arm64 |
| --- | ---: | ---: | ---: |
| Tooling | 45/45 | 45/45 | 45/45 |
| Contract | 75/75 | 75/75 | 75/75 |
| Nested spike Headless | 142/142 | 142/142 | 142/142 |
| API | 251/251 | 251/251 | 251/251 |
| Core | 61/61 | 61/61 | 61/61 |
| Platform | 38/38 | 38/38 | 38/38 |
| Desktop Headless | 100/100 | 100/100 | 100/100 |
| Tổng | 712/712 | 712/712 | 712/712 |

Runtime 450/450, xUnit 667/667 mỗi RID; zero errors/failed/skipped/not run trong xUnit. Locked Release build 0 warning/0 error. Contract 187 files, 57 method/path, missing=0, extra=0, duplicates=0; Kestrel capture và X11-specific steps chạy trên Linux, OS-conditional skips không phải skipped xUnit cases. Native package startup/shutdown ngoài checkout PASS trên cả ba RID.

| RID | Runtime job | Artifact ID — SHA-256 ZIP theo metadata và upload log |
| --- | --- | --- |
| win-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46993796470/job/143867594607) | 15665781914 — `a79ebeb4439865039cd3a5b63c17b5f3ded8221fafdb0fee4e108530f71bed77` |
| linux-x64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46993796470/job/143867595126) | 15666041723 — `4576d1dd08d182f41d2c69852c84d2ff0d31ccf039f2c4b48ffca9c86050fcdd` |
| osx-arm64 | [log](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/actions/runs/46993796470/job/143867595389) | 15666253107 — `7d0cfbafe65dd5b234cfb7d577bb20fef62148aef4a73cd6599d11f89455009f` |

Artifact metadata và upload log khớp ID/digest, tên artifact và workflow_run.head_sha đúng merge SHA, chưa hết hạn tại closeout. Không tải/giải nén ZIP, không tự hash ZIP hoặc đọc toàn bộ xUnit XML; số đếm lấy trực tiếp từ runner logs. Main CI là bằng chứng riêng với PR CI 10/10 tại final PR HEAD.

### HTTPS/SQL sau review — provenance và raw oracle

[Receipt](runs/3470d208c34ca2886350adc46588d09a4778d993/receipt.json), [hồ sơ HTTPS/SQL](HTTPS-SQL.md). Lượt chạy **11/11 PASS, 0 failed/skipped** trên source `3470d208c34ca2886350adc46588d09a4778d993`, backend pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, Windows 11 x64 build 26300, SDK 10.0.404, runtime 10.0.15, SQL Server 2019 Express LocalDB 15.0.4382.1 schema13, trusted HTTPS Development. WEB5 và Desktop API bật, WEB6 tắt. Tính lại SHA-256 của **11/11 raw log files** tại merge SHA, tất cả khớp receipt; oracle dispatch và recover cùng blob và SHA-256.

| Pha | Draft | Posted | Sales.Post COMMITTED | Ledger | Valuation | Tồn / Giá trị |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| [Before](runs/3470d208c34ca2886350adc46588d09a4778d993/oracle-before.txt) | 0 | 0 | 0 | 0 | 0 | 20.0000 / 50.0000 |
| [Dispatch](runs/3470d208c34ca2886350adc46588d09a4778d993/oracle-dispatch.txt) | 0 | 1 | 1 | 2 | 2 | 17.0000 / 42.5000 |
| [Recover](runs/3470d208c34ca2886350adc46588d09a4778d993/oracle-recover.txt) | 0 | 1 | 1 | 2 | 2 | 17.0000 / 42.5000 |
| [Faults](runs/3470d208c34ca2886350adc46588d09a4778d993/oracle-faults.txt) | 3 | 1 | 1 | 2 | 2 | 17.0000 / 42.5000 |
| [Timeout](runs/3470d208c34ca2886350adc46588d09a4778d993/oracle-timeout.txt) | 4 | 1 | 1 | 2 | 2 | 17.0000 / 42.5000 |

Operation `3ac0220a-180f-491b-82b8-f2288f5ee40d`, target/result 15, fingerprint `9673b8cd3c449adf5beee8376ee6094bc9dc32ffd6c8a8f5375fb6df9334c135`, Posted rowversion `000000000002B751` khớp giữa dispatch/recover và oracle. Hai dòng 29/30 giữ thứ tự; dòng bán/Gift xuất 2/1 đơn vị, cost 5/2.5, doanh thu 14/0. Bốn negative exact UUID không có row; các phiếu tương ứng vẫn Draft và không tăng ledger/valuation. Timeout có marker SQL waiter; không suy diễn thiếu journal thành bằng chứng rollback.

[Compare SQL source với merge SHA](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/compare/3470d208c34ca2886350adc46588d09a4778d993...c57b2a6eb707fd178076b65ad8a7cbb3001f4b62) chỉ có docs/evidence và Platform tests (Program.cs, SalesPostDraftStoreTests.cs), không có runtime hoặc probe source thay đổi. Không gắn nhãn lượt SQL là chạy trực tiếp tại merge SHA; closeout không tự chạy lại Host/LocalDB.

### Ranh giới closeout và handoff

- F13-01: reserve origin journal và CAS nháp trong cùng transaction SQLite; lỗi/cancel/pre-commit kill rollback cả hai, không gửi POST, không làm mất slot writer khác. Post-reserve crash vẫn giữ pending.
- F13-02: exact COMMITTED receipt, Posted baseline và rowversion được lưu đồng bộ với xóa đúng journal dưới session guard; pre/post-commit kill và lỗi persistence có regression. Khi receipt không còn trả về sau restart, bản Posted đã lưu vẫn khả dụng; không replay. Legacy orphan chỉ được giải quyết bằng exact terminal evidence, không clear dựa trên journal absence.
- Explicit Sales posting có capability/state/original rowversion, persist-before-dispatch, origin fence, no automatic resend; server authoritative cho tồn kho, giá vốn và kết quả ghi sổ. G-AD-04B-01..03 đóng trong phạm vi A theo các lớp bằng chứng đã nêu.
- RESULT_EXPIRED và certified NOT_EXECUTED: Core/API, không phải live SQL. Native Sales interaction/active IME NOT_RUN; package smoke không chứng minh đầy đủ IME, UIA, screen reader hoặc mixed DPI. AD-01B vẫn IN_PROGRESS cho mixed DPI/đổi màn hình vật lý. B NOT_REQUESTED, không xác nhận production readiness hay phát hành rộng.
- AD-05A (Goods Receipt) là bước kế tiếp, NOT_STARTED; giữ riêng quantity/unitCost, duplicate-product rule, offset pagination và exact recovery/post. Không triển khai trong closeout này.
- Closeout chỉ thay docs/evidence, roadmap và acceptance matrix; không sửa runtime, backend pin, package lock hoặc frozen corpus. Main Full CI trên đây thuộc merge SHA của PR #13, không phải commit closeout tài liệu.
