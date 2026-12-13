# Ma trận nghiệm thu

## Cách sử dụng

Bảng ánh xạ scenario với increment sở hữu. [Roadmap](../roadmap/README.md) ghi trạng thái increment. Kết quả chạy từng commit nằm trong PR và artifact CI.

Các mã lớp: D = tài liệu/tooling; U = unit; C = contract; H = Avalonia headless; S = storage integration; I = HTTPS thật + kiểm chứng SQL qua harness backend; N = native UI; P = package/upgrade. Đọc giới hạn từng lớp tại [chính sách kiểm thử](test-policy.md).

Khi triển khai, thêm record evidence theo scenario ID vào PR/artifact và cập nhật trạng thái thực. Dùng `PASS`, `FAIL`, `NOT_RUN`, `BLOCKED`, `SKIPPED` đúng nghĩa trong policy. Một scenario có nhiều lớp chỉ hoàn tất khi phần required của scenario đã được chứng minh; có thể ghi rõ kết quả từng lớp để tránh che mất thiếu hụt.

Không dùng bảng này để yêu cầu tất cả scenario chạy lại trong mọi PR. Chọn theo increment, dependency và phạm vi ảnh hưởng. Scenario phát hiện regression trở thành focused check cho thay đổi đó.

## AD-00A — Contract & Toolchain

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-00A-01 | D/C | Corpus đúng source/hash; Development OpenAPI capture thật có backend build identity và đối chiếu đủ 57 method/path pairs; thiếu capture giữ NOT_CAPTURED và AD-00A chưa DONE; không tải `main` làm oracle | PASS — Development HTTPS 200, Production HTTPS 404, 57/57 cặp và [provenance](../contracts/openapi-capture.md) |
| G-AD-00A-02 | D/U | SDK 10.0.404 được chọn từ root; xUnit v3/runner có discovery thật, không zero-test; dependency graph dự kiến giữ Core tách Avalonia/HTTP/SQLite | PASS — SDK và discovery của standalone harness |
| G-AD-00A-03 | C | Vector decimal/ID/date/UTC/rowversion, headers, cookie và recovery phân biệt field/protocol; record nguồn của mỗi fixture | PASS — offline contract harness |

## AD-00B — Grid, lookup và dock spike

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-00B-01 | H/N | ProDataGrid candidate xử lý Enter/Tab/Shift+Tab/Escape, commit/cancel và chuyển cell; ghi rõ hạn chế thực tế của component | NOT_STARTED |
| G-AD-00B-02 | H/N | Text/caret và giá trị trung gian không mất khi validate/format; native IME tiếng Việt giữ composition khi edit cell và lookup | NOT_STARTED |
| G-AD-00B-03 | U/H | Query A trả sau B, hủy lookup, đổi dòng hoặc đóng tab không áp response cũ; có assertion identity và generation | NOT_STARTED |
| G-AD-00B-04 | H/N | Dock 12.2.0 và Fluent Compact phối hợp với grid; đổi tab/popup không mất focus ngoài thiết kế; restore không nhân subscription | NOT_STARTED |
| G-AD-00B-05 | D/N | Record version, license, native hạn chế và phép đo spike nếu có; quyết định candidate dựa evidence, không tuyên bố performance PASS khi chưa đo | NOT_STARTED |

## AD-00D — Nested và lookup inline

Checks của PR ghi trạng thái D/U/H/P theo SHA. Tình trạng lượt laptop Owner yêu cầu ở lớp N và kết quả từng SHA nằm trong [hồ sơ AD-00D](../evidence/ad-00d/README.md#nhận-dạng-và-kết-quả-của-ad-00d). [Ca kiểm chứng chi tiết](../evidence/ad-00d/cases.json).

| ID | Lớp | Điều kiện đạt |
| --- | --- | --- |
| G-AD-00D-01 | D/H/P | Locked restore đúng ProDataGrid chính thức 12.2.0. Snapshot ghi dòng và cell đã dựng, `surfaceCount=0`, `rowless=false`, `fallback=false` và đúng hash của DLL đã load. Có thể dùng packaged native `PASS` cùng SHA, RID và package. |
| G-AD-00D-02 | H/N | Ô Product nhận ký tự đầu, popup neo đúng editor và textbox giữ focus/caret khi hiện kết quả. |
| G-AD-00D-03 | H/N | Up/Down đổi highlight. Enter xác nhận ứng viên đang highlight hoặc mã/tên khớp chính xác duy nhất và commit một lần trên đúng LineId. |
| G-AD-00D-04 | H/N | Tab/Shift+Tab giải quyết ô hiện tại rồi di chuyển đúng hướng. Lỗi giữ focus và trạng thái edit. |
| G-AD-00D-05 | H/N | Escape đầu đóng popup và trả text về giá trị hiển thị ban đầu trong ô vẫn đang sửa. Escape tiếp hủy edit. |
| G-AD-00D-06 | H/N | Text không khớp hoặc khớp mơ hồ khi chưa chọn sản phẩm chặn commit và hiện validation. Model giữ nguyên. |
| G-AD-00D-07 | H/N | Chuột chọn ứng viên qua cùng đường validate và commit của editor. |
| G-AD-00D-08 | U/H/N | Response cũ bị loại khi query mới hoàn tất hoặc khi editor kết thúc, đổi dòng hay đổi document. Harness kiểm soát thứ tự completion ở lớp tự động. |
| G-AD-00D-09 | U/H/N | Chọn sản phẩm ghi đúng bộ ID/mã/tên/đơn vị, giữ Qty, đơn giá, Gift và cho phép hai LineId cùng sản phẩm. |
| G-AD-00D-10 | H/N | Cuộn trong fixture Sales và sửa nối tiếp vẫn giữ đúng dòng/ô. Kết quả Stress ghi số đo khi thực hiện. |
| G-AD-00D-11 | H/N | **Thêm dòng** tạo một draft trống và mở ô Product đúng LineId. Chọn trong ô điền đủ dữ liệu sản phẩm cho dòng đó và giữ Qty, giá, Gift. |

UIA TextPattern selection, phát âm screen reader, native IME đang composition, mixed DPI và độ rõ nhãn tab LightDock theme Light tiếp tục theo backlog Workspace/nền tảng. [OWN-AD-02](../decisions/OWN-AD-02.md).

## AD-01A — Runtime Foundations

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-01A-01 | U/H | Composition của 5 project đúng ranh giới; command async/disposal/cancellation không cập nhật ViewModel đã đóng | NOT_STARTED |
| G-AD-01A-02 | P/N | Có packaging smoke sớm cho win-x64, linux-x64, osx-arm64; ghi riêng publish, launch và môi trường thực sự chạy | NOT_STARTED |
| G-AD-01A-03 | U/N | Path settings/draft/log tách install; platform adapters không rò secrets; lỗi keyring/đĩa được biểu diễn rõ và không cho write vượt persistence | NOT_STARTED |

## AD-01B — Document Workspace

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-01B-01 | U/H | Mỗi document có edit state và lifetime riêng; mở/đóng tab, cancel close và dispose không trộn dữ liệu hay command | NOT_STARTED |
| G-AD-01B-02 | H/N | Dock/undock, keyboard navigation, focus dialog/lookup và restore layout hoạt động theo thiết kế; restore không gửi nghiệp vụ | NOT_STARTED |
| G-AD-01B-03 | H/N | Scale/DPI, đổi màn hình và cửa sổ nằm ngoài vùng hiển thị được xử lý; layout lỗi trở về cấu hình an toàn mà draft còn nguyên | NOT_STARTED |

## AD-02A — Session và API reads

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-02A-01 | U/C/I | Một HttpClient/handler/CookieContainer cô lập theo session + canonical HTTPS origin; cookie và bearer không trộn giữa actor/origin | NOT_STARTED |
| G-AD-02A-02 | C/I | Login, refresh/logout empty body, cookie `__Host-mydmsvn-rt`, Origin và X-Requested-With theo endpoint; bearer chỉ ở RAM | NOT_STARTED |
| G-AD-02A-03 | U/I | Concurrent 401 chỉ có single-flight refresh; logout/relogin tăng generation; response cũ không phục hồi session cũ | NOT_STARTED |
| G-AD-02A-04 | U/C/I | Capability/protocol thiếu hoặc thay đổi làm disable write liên quan; MasterWriteV1 kiểm supportedKinds/catalogConcurrency, DocumentWeb5 giữ fixed kinds; không guessed downgrade | NOT_STARTED |
| G-AD-02A-05 | C/H/I | Pagination/search/cancellation đúng feature; lỗi read và auth hiển thị rõ, draft đang nhập được giữ | NOT_STARTED |

## AD-02B — Durable draft và recovery

[Closeout và evidence phân lớp](../evidence/ad-02b/README.md#closeout-2026-12-02): main CI 10/10 tại `8f43bac8`; HTTPS/SQL 10/10 tại `109c24b1`, không suy rộng các ca fault injection thành SQL thật. Trạng thái dưới đây ghi riêng lớp đã chứng minh và phần NOT_RUN; DONE của nền tảng không tương đương toàn bộ qualification sản phẩm.

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-02B-01 | U/H | Offline cho nhập và lưu LocalDraft; không post tồn kho/kế toán; LocalDraft, ServerDraft và PendingUnknown phân biệt rõ | PASS U/H — nháp mẫu và trạng thái riêng; không post |
| G-AD-02B-02 | S/I | Commit bounded identity metadata atomically trước dispatch; disk full/corruption/persist failure chứng minh HTTP write không được gửi | PASS S; I PASS journal hỏng, SQLITE_FULL I NOT_RUN |
| G-AD-02B-03 | S/I/P | Kill ở ranh giới persist/dispatch/response/settle rồi mở lại: unresolved identity còn, không tự resend, không suy ra rollback | PASS S/I cho các ranh giới đã chạy; P startup/shutdown PASS, kill qua package NOT_RUN |
| G-AD-02B-04 | S/N | Hai process, hai actor cùng OS owner + canonical HTTPS origin dùng chung one-slot fence; đổi profile không vượt fence | PASS S/N — process fence và actor/profile trên fixture |
| G-AD-02B-05 | C/I | Timeout/cancel/401/5xx sau dispatch không retry ở bất kỳ layer nào; đếm request và tác động SQL qua harness | PASS C/fault injection; I PASS lost ACK, timeout/cancel/401/5xx I NOT_RUN |
| G-AD-02B-06 | C/I | COMMITTED chỉ settle exact identity; NOT_EXECUTED chỉ chấp nhận chứng nhận đúng identity, rồi refresh baseline/quyền và chờ explicit new intent | PASS C/fault injection; I PASS COMMITTED, certified NOT_EXECUTED I NOT_RUN |
| G-AD-02B-07 | C/I/H | 404/missing/409/5xx/expired/unavailable giữ chưa rõ; WEB6 default-off read-only eligibility không bật nút tự gửi lại | PASS C/H theo phạm vi harness; I PASS 404, các nhánh I chưa chạy giữ NOT_RUN |
| G-AD-02B-08 | U/H/I | Reconnect chạy auth/capability/recovery/concurrency trước manual send; rowversion stale không bị thay âm thầm để overwrite | PASS U/H và fault injection cho admission/rowversion; I luồng ghi Catalog và stale rowversion NOT_RUN |
| G-AD-02B-09 | S/N | Draft theo actor/profile tách pending metadata; journal không có secrets/body; OS scope và SQLite chưa mã hóa được mô tả đúng | PASS S — scope, metadata và SQLite; không claim OS keyring/native ACL đầy đủ |
| G-AD-02B-10 | S/C | Fixture pending có version/protocol cũ và master-write-v1; reader không bỏ identity chưa hiểu, không xóa pending để mở khóa | PASS S/C — migration, protocol cũ và giữ pending chưa hiểu |

## AD-03A — Product Catalog

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-03A-01 | C/H/I | Read/search/edit Product đúng DTO, validation và capability; response cũ không thay editor mới | PASS C/H với wire, validation và session fencing. PASS I với list/search/detail, create và thu hồi quyền. |
| G-AD-03A-02 | C/I/H | Hai editor dùng rowversion khác nhau tạo conflict rõ; giữ local edits để người dùng xử lý, không refresh token rồi ghi đè | PASS C/H với original rowversion và đối chiếu. PASS I với stale preflight và stale race HTTP 409. |
| G-AD-03A-03 | U/C/I | Master-write kind/supportedKinds/catalogConcurrency và exact recovery áp dụng cho intent catalog; lỗi map về submitted snapshot | PASS U/C với matched operation, capability và lỗi theo snapshot. PASS I với NOT_EXECUTED, lost ACK, actor fence và exact COMMITTED/readback. |

[Hồ sơ AD-03A](../evidence/ad-03a/README.md) · [Closeout](../evidence/ad-03a/README.md#closeout-2026-12-02): A DONE, PR #10 đã merge; main `0db9c12c44bcf674a61a85df7448249f49c139ca` 10/10 jobs, runtime 310/310 mỗi RID (70 Headless). I: 9/9 trên code SHA `aec8d9f2` với backend pin; diff đến main chỉ evidence/docs. N/P: startup/shutdown package trên ba RID, không claim Product native interactive. B NOT_REQUESTED.

## AD-03B — Customer, Warehouse, Employee

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-03B-01 | C/H/I | Từng feature có DTO, quyền, validation và concurrency riêng; PR có evidence của feature thực sự triển khai | PASS C/H/I cho cả ba danh mục trên commit triển khai. |
| G-AD-03B-02 | U/H/I | Lookup giữa các feature giữ identity; đổi catalog/quyền khi editor mở không tạo reference hoặc intent trái capability | PASS U/H/I với đúng ID, inactive/missing, đổi actor và thu hồi quyền. |

[Hồ sơ AD-03B](../evidence/ad-03b/README.md) · [Closeout](../evidence/ad-03b/README.md#closeout-2026-12-02): A DONE, PR #11 đã merge; main `6defb9997d261d8f999b2893ddd85db61a01483c` 10/10 jobs, runtime 358/358 mỗi RID (79 Headless). F11-01/F11-02 resolved. I: AD-03B 33/33 + Product 9/9 trên integration SHA `02095265` với backend pin; API/Core/SQLite/probe unchanged, UI review fixes có Headless regressions. SQL oracle 5/5 attachment hashes, 4 entity, 16 commit + 4 terminal rows, zero StockLedger. N/P: package startup/shutdown trên ba RID; không claim Catalog native interactive. B NOT_REQUESTED.

## AD-04A — Sales Draft

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-04A-01 | U/C/H | Duplicate product được giữ bằng lineID độc lập, Gift đúng contract; reorder/delete không trộn số liệu hay lỗi dòng | PASS U/C/H · Main 10/10 jobs; lookup phân trang không tự chọn khi chưa chứng minh duy nhất (F12-02). [Closeout](../evidence/ad-04a/README.md#closeout-2026-12-02) |
| G-AD-04A-02 | U/C/H/N | qty/unitPrice giữ precision; edit số theo culture và IME/caret không làm sai wire; preview được phân biệt với giá trị server | PASS U/C/H · Native IME NOT_RUN; package startup/shutdown PASS không thay thế native interactive. [Closeout](../evidence/ad-04a/README.md#closeout-2026-12-02) |
| G-AD-04A-03 | U/H/I | Local save, ServerDraft và PendingUnknown có command đúng; lỗi validation về submitted snapshot, draft được khôi phục sau restart | PASS U/H trên merge SHA; PASS I Sales 7/7 và AD-02B 10 PASS markers trên `35a5fb61` (WEB5), giữ fence nếu snapshot không khớp (F12-01). [Closeout](../evidence/ad-04a/README.md#closeout-2026-12-02) |

## AD-04B — Sales Post và recovery

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-04B-01 | U/H/I | Double click, command binding và dock restore chỉ tạo một intent được fence; post đúng capability/rowversion | U/H kiểm xác nhận, chặn thao tác lặp và mở lại nháp đúng yêu cầu. I kiểm stale preflight, journal trước dispatch và origin fence. **PASS (A)** theo SHA/lớp bằng chứng đã ghi. |
| G-AD-04B-02 | C/I | Post commit rồi mất response được settle qua exact recovery; không có write thứ hai, kể cả qua refresh hoặc reopen | C kiểm fingerprint, identity và terminal evidence. I kiểm mất ACK sau commit, restart, epoch/actor mismatch, 401/GET refresh, timeout có SQL waiter và không có POST phát lại. **PASS (A)** theo SHA/lớp bằng chứng đã ghi. |
| G-AD-04B-03 | C/H/I | Quyền hết hạn/conflict/stock rule từ server được trình bày chính xác; tồn kho/moving-average/cost không lấy preview làm authoritative | C/H kiểm mã lỗi và dữ liệu chi tiết Posted. I kiểm thiếu quyền, rowversion cũ và thiếu tồn kho. Oracle đối chiếu stock và valuation của dòng bán và Gift. **PASS (A)** theo SHA/lớp bằng chứng đã ghi. |

[Closeout AD-04B](../evidence/ad-04b/README.md#closeout-2026-12-03): DONE phạm vi A; main 10/10 jobs tại `c57b2a6eb707fd178076b65ad8a7cbb3001f4b62`, 11/11 HTTPS/SQL trên source `3470d208c34ca2886350adc46588d09a4778d993` và 11/11 raw log hashes khớp receipt. F13-01/F13-02 đã có SQLite process-crash và Headless regressions. Expired và certified NOT_EXECUTED dùng ca contract/Core/API, không phải SQL live. Native Sales interaction và IME NOT_RUN; B NOT_REQUESTED.

## AD-05A — Goods Receipt

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-05A-01 | U/C/H | quantity/unitCost dùng đúng field và validation; duplicate product bị chặn đúng hành vi GoodsReceipt | **PASS (A)** U/C/H: wire quantity/unitCost, duplicate-product validation, Nested editor, stable LineId; Core F01 kiểm overflow một dòng/tổng và exact limit, không chặn lưu nháp. |
| G-AD-05A-02 | C/H/I | List dùng offset, edit giữ rowversion; quyền/concurrency/error snapshot không kế thừa nhầm Sales DTO | **PASS (A)** C/H/I: offset, original rowversion, session/actor/profile/origin fence, lỗi theo submitted LineId; HTTPS kiểm stale baseline và read-only actor. |
| G-AD-05A-03 | C/I | Post/recovery giữ bất biến persist-before-dispatch, exact identity và không auto resend; tác động stock/cost kiểm chứng ở server | **PASS (A)** theo lớp C/I; Core/Platform kiểm paired SQLite draft/journal, persist-before-dispatch, exact recovery và no auto resend; SQL kiểm stock/valuation tăng một lần sau lost ACK/restart. |

[Closeout AD-05A](../evidence/ad-05a/README.md#closeout-2026-12-03): DONE phạm vi A; main 10/10 jobs tại `ae48da0d87848048210277dc47b5b9ab61790fcb`, 10/10 HTTPS/SQL trên source `3eef0b45d2ace12ac809feb00b6b7992faf96c8f`, 5/5 raw log hashes khớp receipt. F01 resolved; native Goods Receipt interaction/IME NOT_RUN, B NOT_REQUESTED. Không suy rộng kết quả package smoke thành qualification native.

## AD-05B — Inventory

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-05B-01 | C/H/I | Filter/offset pagination và response generation đúng; số tồn/giá vốn hiển thị từ server và đúng phạm vi quyền | **PASS (A)** C/H/I: strict decimal/Int64/UTC, ID/search/date filters, offset paging, independent route permissions; SQL so với server balances/ledger và tick boundaries. Request page size 200 đã kiểm, fixture dưới 200 dòng. |
| G-AD-05B-02 | U/H/I | Offline hoặc read lỗi không tạo số liệu authoritative giả; refresh sau post không áp response từ query/actor cũ | **PASS (A)** U/API/H/I: stale response và cancellation khi đổi filter/actor/quyền/rời trang, read denial/network, Dock input không bị khóa; SQL fresh reads sau Post đối chiếu số lượng, giá trị và đúng một ledger movement. |

[Closeout AD-05B](../evidence/ad-05b/README.md#closeout-2026-12-03): DONE phạm vi A; main 10/10 jobs tại `65222b8c0cb92ddfdeb95d56151ee6e0d7d599a4`, 11/11 HTTPS/SQL trên source `4bf3f49af2638707f4b1ce011057a1261536845c` và 8/8 raw log hashes khớp receipt. Live revoke dùng đăng nhập lại; denial trong phiên và late response có API/Headless tests. Native Inventory interaction/IME NOT_RUN, B NOT_REQUESTED. Không suy rộng package smoke thành qualification native.

## AD-06 — Printing và export

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-06-01 | D/U | Pin engine/version/font/license trước phân phối; xác định rõ PDF local preview hay canonical PDF cần backend mới; historical snapshot có quyết định dữ liệu | PASS D/U — [nguồn, quyền và giấy phép](../evidence/ad-06/README.md). |
| G-AD-06-02 | U/N | PDF tiếng Việt, A4/A5, portrait/landscape, margin và page break được xem thật; mở viewer OS trên từng OS được claim | PASS U — [PDF và hình học](../evidence/ad-06/rendered/verification.txt). Windows viewer có lượt riêng; Linux/macOS NOT_RUN. |
| G-AD-06-03 | N | Print dialog/driver và bản giấy đúng ở printer/OS đã chạy; lưu evidence, không dùng PDF render làm PASS in vật lý | Windows Edge print preview/cancel đã chạy với PDF mẫu. Driver/bản giấy NOT_RUN. |

## AD-07A — Packaging và upgrade

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-07A-01 | P/N | Artifact có version/RID/SHA256, cài và launch ngoài checkout; paths, native dependencies, signature/notarization đúng phạm vi phân phối | PASS P/N trong phạm vi unsigned manual archive: final PR package 3/3 RID, main startup/shutdown 3/3 RID; signing/notarization và clean-machine NOT_RUN. [Closeout](../evidence/ad-07a/README.md#closeout-2026-12-03). |
| G-AD-07A-02 | S/P | Snapshot phiên bản cũ có draft/raw text/layout/pending đọc được sau upgrade; migration fail/rollback giữ dữ liệu gốc và fence | PASS S/P trong phạm vi fixture. Storage test bao phủ snapshot schema 1 và rollback transaction. Apphost từ hai package giữ draft/raw text, layout, pending và fence qua cài dở, nâng cấp và quay về bản cũ trên ba RID. [Hồ sơ](../evidence/ad-07a/README.md). |
| G-AD-07A-03 | C/I/P | Pending readback protocol cũ còn được resolve sau upgrade; master-write kind mới không làm mất parser/identity cũ | PASS C/I cho resolver WEB4 và WEB5 qua HTTPS/SQL tổng hợp, P cho storage fixture và fence. Master Write được kiểm giữ slot trong SQLite, chưa chạy live dispatch. [Receipt và oracle](../evidence/ad-07a/README.md#https-và-sql). |
| G-AD-07A-04 | U/P | Nếu chọn updater: unresolved write chặn activation/restart tới khi tương thích được chứng minh; không auto update/resend để thoát pending | N/A updater không được chọn; manual side-by-side, không auto activation/restart/resend, hướng dẫn xử lý PendingUnknown trước đổi bản. [Hướng dẫn](../../build/packaging/README.md) · [Closeout](../evidence/ad-07a/README.md#closeout-2026-12-03). |

## AD-07B — Cross-platform qualification

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-07B-01 | N/P | Tổng hợp exact artifact trên Windows x64, Linux x64 và macOS arm64; mỗi OS/session có claim khớp kết quả thực | PASS phạm vi package/upgrade fixture trên 3 RID và launch Windows tương tác. [Hồ sơ candidate](evidence/ad-07b/README.md). |
| G-AD-07B-02 | N | IME tiếng Việt, caret, lookup focus, dock, DPI/multi-monitor và platform dialogs chạy trên môi trường claim; Linux tách X11/XWayland/native Wayland | Windows đã chạy tab mẫu và Unicode literal. Qualification native đầy đủ còn mở. [Support matrix](evidence/ad-07b/support-matrix.md). |
| G-AD-07B-03 | I/N/P | Offline nhập/lưu, reconnect, manual send và recovery sau restart/upgrade chạy xuyên suốt; không dùng một binary khác để bù evidence thiếu | Package fixture PASS. Luồng xuyên suốt với HTTPS/SQL trên candidate NOT_RUN. [Hồ sơ candidate](evidence/ad-07b/README.md). |

## AD-08 — Security Admin

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-08-01 | C/H/I | Từng typed Security kind được triển khai trong 12 kind của master-write-v1 có supportedKinds/quyền/concurrency đúng; không ép generic DTO | **PASS (A)** C/H/I. Kind/capability và payload trên API, thao tác xác nhận trên Headless và 12 kind đối chiếu SQL. |
| G-AD-08-02 | U/C/I | Security revision numeric và capability generation giữ đúng; thu hồi quyền khi editor mở chặn ý định mới, dispatched write vẫn theo recovery | **PASS (A)** U/C/I. Numeric Int64, epoch đã duyệt, thu hồi quyền giữa phiên và HTTP 409 tại backend giữ pending. |
| G-AD-08-03 | C/I | Exact identity, origin/process fence và recovery giữ nguyên cho admin; không coi thay quyền là quyền tự resend | **PASS (A)** C/I. Mất ACK, isolate theo actor, so proof/identity và recovery qua tiến trình mới. |

[Hồ sơ AD-08](../evidence/ad-08/README.md) ghi ca kiểm chứng, nguồn và phạm vi. [Closeout 2026-12-03](../evidence/ad-08/README.md#closeout-2026-12-03): DONE phạm vi A; main merge `a60aef0b95b0398cf378e99d8e1e4f617be4976c`, 10/10 jobs, 570/570 runtime tests mỗi RID (Headless 123/123 gồm 3 regression F16-01/F16-02); HTTPS/SQL 20/20 tại source `e152279d7c91fc653ea833ececc93beaa73e89dc`, 10/10 raw log hashes khớp receipt và 12/12 kind/UUID/result ID khớp SQL. Native Security GUI NOT_RUN, B NOT_REQUESTED; smoke startup/shutdown không thay native qualification.

## AD-09 — Measured Improvements

| ID | Lớp | Điều kiện đạt | Trạng thái |
| --- | --- | --- | --- |
| G-AD-09-01 | U/H/N | Đo baseline và sau thay đổi với workload/máy/cấu hình ghi rõ; kết luận latency/memory/virtualization có số liệu thật và không mất correctness | NOT_STARTED |
| G-AD-09-02 | C/N/P | Nếu đề xuất AOT/trimming/cache: đo lợi ích, kiểm tra reflection/serialization/native dependencies và package; không bật mặc định trước quyết định có evidence | NOT_STARTED |

## Điều kiện môi trường tối thiểu

| Candidate | RID | Evidence native cần ghi | Claim hiện tại |
| --- | --- | --- | --- |
| Windows x64 | `win-x64` | OS build, architecture, IME, scale, physical/VM, keyring, printer nếu có | Chưa kiểm chứng |
| Linux x64 dùng glibc | `linux-x64` | Distro/version, X11 hoặc XWayland hoặc native Wayland, compositor, IME, keyring, fonts và native dependencies | Chưa kiểm chứng |
| macOS Apple Silicon | `osx-arm64` | OS version/build, arm64 thực hay emulation, IME, scaling, keychain, bundle/signing | Chưa kiểm chứng |

AD-00A ghi môi trường dự kiến; AD-01A bắt đầu package smoke; AD-00B/01B bắt đầu native input/workspace; AD-07B gom evidence đã tích lũy. Chọn version OS cụ thể theo .NET/Avalonia support khi thực hiện và ghi trong record, không biến tên RID thành lời hứa hỗ trợ mọi version.

Linux có một RID nhưng nhiều desktop path. X11 là baseline candidate; nếu thử trên Wayland session phải nêu ứng dụng chạy XWayland hay native Wayland. Chỉ claim native Wayland sau khi lựa chọn package/config, license/dependencies và scenario native tương ứng đã được kiểm chứng.

Máy vật lý chỉ được claim khi đã chạy trên máy vật lý. Không có máy/running environment thì ghi ô chưa chạy và giới hạn release; không tạo chứng nhận từ CI compile. B vẫn chỉ được kích hoạt theo yêu cầu; bảng này không tự yêu cầu dùng laptop của Owner.

## Evidence và dependencies

Record phải có source SHA, artifact hash, test discovery, actual skips và các thông tin tại [policy](test-policy.md#evidence-đủ-để-review). Backend integration còn cần backend SHA/artifact, SQL fixture và capability. Dữ liệu thử là synthetic, không dùng acceptance hoặc test counts của repository backend làm kết quả cho ứng dụng này.

Các ID scenario giữ ổn định khi tách PR. Thêm case khi phát hiện rủi ro thật, không đổi số ID để giấu FAIL. Việc đóng increment tuân theo dependency của roadmap; scenario đạt riêng không tự bỏ qua prerequisite hoặc quyết định license còn thiếu.

## AD-DEV-01 — LaptopNative workflow

[Ma trận riêng AD-DEV-01](ad-dev-01-acceptance.md) định nghĩa gate tài liệu và code tương lai: profile/restore routing, exact source/tools pin, SQL native isolation/TLS/roles, lifecycle, sidecar evidence và CI invariance. Không đổi các kết quả lịch sử hoặc mở lại toàn bộ business suites. Phần code chưa bắt đầu trong PR tài liệu; xem roadmap trước khi nhận định provider đã có.
