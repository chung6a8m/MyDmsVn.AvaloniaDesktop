# Blueprint triển khai theo increment

**Spec:** [OWN-AD-01](../decisions/OWN-AD-01.md), [OWN-AD-02](../decisions/OWN-AD-02.md), [architecture](../architecture/overview.md), [backend integration](../contracts/backend-integration.md), [offline/recovery](../architecture/offline-and-recovery.md).

**Trạng thái:** xem duy nhất [roadmap index](README.md). Các đường dẫn code dưới đây là đường dẫn **dự kiến**, chưa có trong baseline tài liệu. Tên lớp chi tiết được quyết định trong increment; giữ ranh giới trách nhiệm và tiêu chí hành vi. Chia PR nhỏ nếu cần, không gom nhiều feature chỉ để đạt một lần merge.

**Global constraints:** contract ghim, server quyết định nghiệp vụ, một pending-write slot bền vững theo OS owner + canonical HTTPS origin, không tự retry dispatched write, offline chỉ nháp, bằng chứng theo môi trường thực thi. [Test policy](../testing/test-policy.md) áp dụng xuyên suốt. Mỗi increment cập nhật hướng dẫn sử dụng và giới hạn thực tế cùng code.

## AD-00A — Contract và toolchain

**Phụ thuộc:** không. **Mục tiêu:** clone repository độc lập có thể kiểm chứng contract và chạy test adapter mẫu bằng toolchain đã ghim.

**Phạm vi/đường dẫn dự kiến:** `contracts/backend/`, `tools/import-backend-contract.py`, `tests/MyDmsVn.Client.Contracts.Tests/`, `Directory.Packages.props`, lockfiles và workflow .NET contract. [Kế hoạch chi tiết](../superpowers/plans/2026-12-01-ad-00-foundation.md) quy định chính xác các bước mở đầu.

1. Import allowlist source/corpus từ đúng commit trong source lock; giữ bytes, manifest, provenance và license liên quan. Không biến upstream AGENTS thành instructions của client.
2. Kiểm tra inventory 57 method/path và mẫu scalar/auth/error/operation của WEB2–WEB6/master-write. Ghi rõ cái gì mới được đọc nguồn và cái gì đã capture qua runtime.
3. Tạo test contract .NET 10 đủ kiểm tra serializer/DTO mẫu và các negative vectors; lock NuGet versions, restore theo lockfile.
4. Tạo CI ba OS cho phạm vi contract/toolchain đã tồn tại. OpenAPI Development capture là evidence riêng từ backend dev được phép dùng, không tải production hoặc để credentials vào Git.

**Ra khỏi increment:** corpus nhập đúng hash, không cần sibling checkout; wire assertions có ý nghĩa và số test dương; build/test trên ba OS chạy thật hoặc phạm vi còn thiếu được giữ chưa hoàn tất. Nếu thiếu runtime dev, ghi riêng OpenAPI/live verification chưa có và không gọi đó là PASS; source/fixture baseline vẫn có thể hoàn tất phần offline theo kế hoạch. AD-00A tổng thể giữ IN_PROGRESS/BLOCKED đến khi có capture hợp lệ và CI ở HEAD cuối; chưa mở dependency AD-00B.

**Không gồm:** shell sản phẩm, backend feature mới, bật WEB6, claim live API tương thích từ OpenAPI giả lập.

## AD-00B — Grid, lookup và Dock spike

**Phụ thuộc:** AD-00A. **Mục tiêu:** quyết định control bằng dữ liệu nhập liệu thực tế trước khi viết hàng loạt màn hình.

**Phạm vi/đường dẫn dự kiến:** `spikes/ad-00b/`, quyết định grid tại `docs/decisions/ad-00b-grid-lookup-dock.md` và evidence tương ứng. Mọi package Avalonia/Dock/grid phải tương thích dòng đã chọn.

1. Làm Sales-like editor có line ID độc lập, sản phẩm trùng, Gift, raw numeric text, lookup chậm và lỗi theo dòng.
2. Thử Enter/Tab/Shift+Tab/Escape, sửa dấu tiếng Việt, caret/selection, paste, focus, viewport lớn, popup và nhiều document Dock.
3. Thử Headless có giới hạn và chạy native trên Windows/Linux/macOS; phân biệt X11/XWayland/native Wayland.
4. Ghi pass/fail từng tình huống, package/license, máy/dataset và lựa chọn có lý do. Nếu ProDataGrid không đạt, xem fallback; license thương mại cần được giải quyết trước adoption/distribution.

**Ra khỏi increment:** có ADR chốt control hoặc blocker cụ thể; editor không làm mất raw text/dòng khi focus/layout thay đổi; thực tế IME/native được báo đúng phạm vi. Không suy ra native PASS từ Headless.

**Không gồm:** generalized grid framework, code sản phẩm chứa nghiệp vụ giả từ spike, đổi theme stack để chữa một lỗi editor.

## AD-00D — Nested và lookup sản phẩm trong ô chứng từ

**Phụ thuộc:** AD-00B. **Mục tiêu:** đặt nền cho editor chứng từ Nested với lookup inline đã được [Owner duyệt](../decisions/OWN-AD-02.md). Thực hiện trên spike hiện có bằng fixture tổng hợp, ở PR độc lập bắt đầu từ `main`.

1. Khóa gói NuGet chính thức `ProDataGrid [12.2.0]`, dùng Nested và kiểm tra runtime backend. Tái sử dụng có chọn lọc source/case từ PR #3/#4 cùng provenance.
2. Tích hợp text editor/popup vào ô Product. Giữ riêng committed value, query, highlight và candidate. Nối keyboard, validation và cancellation với phiên edit của đúng LineId.
3. Kiểm chứng nhập ký tự đầu, chọn bằng phím/chuột, Enter/Tab/Shift+Tab, Escape hai bước, validation, race và chọn trùng sản phẩm. Giữ trường số/Gift khi commit đúng bộ ProductId, mã, tên và đơn vị.
4. Chạy gate repository/restore/build, unit/Headless và publish theo phạm vi spike trong PR. Theo dõi riêng lượt laptop Windows Owner đã yêu cầu và đính kết quả vào cùng hồ sơ. [Thiết kế](../architecture/inline-product-lookup.md) · [Hồ sơ và case](../evidence/ad-00d/README.md).

**Ra khỏi increment:** có editor thực trong spike, reviewable PR với kết quả chạy cụ thể, và trạng thái thực của lượt Windows theo tested SHA. UIA TextPattern selection, phát âm screen reader, native IME đang composition, mixed DPI và độ rõ nhãn tab LightDock theme Light được theo dõi ở increment Workspace/nền tảng. AD-00D kiểm focus editor theo các ca inline.

**Ranh giới:** Shell trung lập AD-01A có thể thực hiện độc lập. AD-04A sở hữu editor Sales sản phẩm, lưu nháp và API. AD-04B sở hữu posting và recovery.

## AD-01A — Runtime foundations

**Phụ thuộc:** AD-00A, AD-00B. **Mục tiêu:** shell chạy được với dependency boundaries rõ và công cụ chẩn đoán an toàn.

**Phạm vi/đường dẫn dự kiến:** `MyDmsVn.AvaloniaDesktop.slnx`; năm project trong `src/`: `MyDmsVn.AvaloniaDesktop`, `MyDmsVn.Client.Core`, `MyDmsVn.Client.Api`, `MyDmsVn.Client.LocalStorage`, `MyDmsVn.Client.Platform`.

1. Tạo composition root, DI/lifetime, cancellation, error boundary và log có redaction; Core không reference UI/HTTP/SQL/OS.
2. Tạo shell Fluent Compact + Dock, navigation, keyboard basics, localization `vi-VN`, Light/Dark/System và app paths qua Platform.
3. Bổ sung Windows/Linux/macOS build/headless; tạo self-contained smoke artifacts cho RID runner đang chạy, chưa gọi đó là signed installer.
4. Viết architecture boundary checks và smoke startup/shutdown thực sự có assertion; ghi diagnostics không có token/password/document body.

**Ra khỏi increment:** app mở/đóng đúng, lifetime/cancellation không treo; dependencies đúng chiều; shell keyboard/theme hoạt động trong phạm vi đã chạy; CI chứng minh artifacts và tests hiện hữu.

**Không gồm:** ERP screens, auto-update, thêm event bus/service locator/mediator khi chưa có nhu cầu.

## AD-01B — Document workspace

**Phụ thuộc:** AD-01A. **Mục tiêu:** vòng đời nhiều editor và layout có thể phục hồi mà không tự thực hiện nghiệp vụ.

**Phạm vi/đường dẫn dự kiến:** UI `Workspace/`, `Features/Shared/`, Core `Documents/`; Platform/local storage adapter cho layout theo phiên bản.

1. Định nghĩa document identity, tab instance, dirty/close guard, navigation và scope ViewModel riêng cho document.
2. Implement Dock layout restore có schema version và safe default khi hỏng; tách layout khỏi draft/auth/pending.
3. Chốt đóng tab/đóng app/hủy close, focus restore và một document được kích hoạt lại thay vì nhân đôi ngoài ý muốn.
4. Thử recreate/restore nhiều lần, disposed document không nhận callbacks/commands, autosave hook không giữ ViewModel bị đóng. Theo dõi độ rõ của nhãn tab LightDock trong theme Light đã ghi tại [OWN-AD-02](../decisions/OWN-AD-02.md).

**Ra khỏi increment:** layout không chứa credentials hoặc payload nghiệp vụ; restore không gọi save/post API; không double-subscribe/double-submit; dirty-close không làm mất việc nhập trong các tình huống được hỗ trợ.

**Không gồm:** real draft persistence hoặc session handshake; việc đó thuộc AD-02A/B.

## AD-02A — Session và API đọc

**Phụ thuộc:** AD-01A. **Mục tiêu:** đăng nhập và đọc API đúng security/wire contract.

**Phạm vi/đường dẫn dự kiến:** API `Session/`, `Serialization/`, `Capabilities/`, `Reads/`; Core `Session/` và các ports; UI `Features/Connection/`.

1. Chuẩn hóa HTTPS origin/profile; không thêm tenant/DeploymentId không có trong contract. Implement login/me/capabilities và chọn policy bằng kết quả backend.
2. Dùng handler/CookieContainer cô lập, bearer RAM, single-flight refresh và session-generation fence; giữ header và body auth chính xác.
3. Typed reads với cancellation và stale-response suppression; phân biệt 401/403, network/timeout và application errors. Chỉ retry read được xác nhận an toàn với budget hữu hạn.
4. Chứng minh strict field converters, invalid payload rejection, account switch và refresh/logout không để cookie/token rò sang profile khác.

**Ra khỏi increment:** tests session race/logout/late callback và real HTTPS dev login/read đã chạy trong scope tương ứng; capability thiếu không được giả định. Chưa có backend dev thì integration giữ chưa chạy, không đánh dấu bằng fake HTTP PASS.

**Không gồm:** password vault tùy tiện, permissive certificate handler, automatic write replay, UI quản trị tài khoản.

## AD-02B — Durable draft và recovery coordinator

**Phụ thuộc:** AD-01B, AD-02A. **Mục tiêu:** bảo toàn nháp và áp đặt dispatch barrier trước màn hình ghi đầu tiên.

**Phạm vi/đường dẫn dự kiến:** Core `Drafts/`, `Writes/`, `Recovery/`; LocalStorage `Drafts/`, `PendingOperations/`, `Migrations/`; API `Operations/`; UI `Features/Recovery/`.

1. SQLite migrations/versioning, autosave/debounce có cancellation, explicit save/restore và chính sách giữ/xóa draft theo actor/profile. Giữ raw edit text ở draft.
2. Implement slot duy nhất liên tiến trình theo OS owner + HTTPS origin; atomic durable metadata trước dispatch, identity/fingerprint/protocol được cố định. Request body nằm ở draft riêng, không trong pending journal.
3. Implement state machine cho exact `COMMITTED`, certified `NOT_EXECUTED`, unknown/mismatch/expired/unavailable; không dispatch lại một request đã qua barrier.
4. Test crash trước/sau persist, trước/sau gửi, mất ACK, disk full/corrupt, process cạnh tranh, đổi actor/epoch, không có keyring và upgrade pending cũ.

**Ra khỏi increment:** mọi ambiguity giữ fence cho đến khi có chứng cứ hợp lệ; reopen giữ nháp/pending; logout không xóa bằng chứng unresolved; reconnect không âm thầm gửi; state machine có tests điều kiện lỗi và recovery UI có lối xử lý rõ.

**Không gồm:** queue write offline, background business sync, chuyển WEB6 read-only thành resend, tự tăng số pending slot.

## AD-03A — Product Catalog

**Phụ thuộc:** AD-02B. **Mục tiêu:** vertical slice danh mục đầu tiên xuyên UI → Core → API → recovery.

**Phạm vi/đường dẫn dự kiến:** UI/Core `Features/Products/` hoặc các feature folder tương ứng; API `Catalog/Products/` và shared lookup ports có semantics rõ.

1. List/search/page/detail theo contract, lookup debounce/cancellation và permission-based command availability.
2. Create/update/set-active qua master-write capability + kind; giữ rowversion/fingerprint của intent ban đầu, validation gắn submitted snapshot.
3. Hiển thị conflict với reload/compare/re-edit có chủ đích; không thay rowversion để ép ghi. Khi thiếu supportedKinds/catalogConcurrency, dừng write với lý do rõ.
4. Test create/update/active, quyền bị thu hồi, stale rowversion, lost ACK, duplicate click và actor đổi khi đang xem.

**Ra khỏi increment:** luồng real dev backend chạy với synthetic data; exact outcome/readback theo protocol; list/editor không tự overwrite người khác; docs sử dụng/recovery có thể làm theo.

**Không gồm:** toàn bộ Security admin, CRUD generic bỏ mất contract hoặc Direct SQL để bù endpoint thiếu.

## AD-03B — Customer, Warehouse và Employee

**Phụ thuộc:** AD-03A. **Mục tiêu:** đủ danh mục phục vụ Sales và Goods Receipt.

**Phạm vi/đường dẫn dự kiến:** feature folder và typed adapters riêng cho `Customers`, `Warehouses`, `Employees`; chia PR theo từng feature nếu cần.

1. Áp dụng pattern đã chứng minh, giữ trường bắt buộc/null/filter/permission riêng từng entity.
2. Bổ sung create/update/set-active theo capability/kind; lookup trả inactive/missing item phải hiển thị được trạng thái có ý nghĩa cho draft đã lưu.
3. Kiểm tra error mapping và concurrency cho từng loại, không chỉ chạy Product tests rồi suy rộng.

**Ra khỏi increment:** 3 feature có read/write và recovery tương ứng; 12 Catalog kinds được ánh xạ đúng contract khi server hỗ trợ. Không nhận DONE nếu chỉ có màn hình trống hoặc generic mock.

**Không gồm:** import hàng loạt không có contract, mở rộng schema backend để thuận tiện UI.

## AD-04A — Sales draft

**Phụ thuộc:** AD-03A, AD-03B. **Mục tiêu:** luồng lập/sửa phiếu bán và bảo toàn nháp nhập liệu.

**Phạm vi/đường dẫn dự kiến:** UI `Features/Sales/`, Core `Sales/`, API `Sales/`, draft schema và tests tương ứng.

1. List keyset theo API; editor header/lines dùng line identity, cho phép sản phẩm trùng, giữ Gift, `qty`/`unitPrice` và scalar wire chính xác.
2. Tái sử dụng nền tảng editor/lookup của AD-00D theo hợp đồng Sales thật. Phân biệt raw edit state, local draft và server draft. Local totals là preview. IME và qualification của feature dùng evidence theo nền tảng thực tế.
3. Create/update server draft qua write coordinator với original rowversion, operation identity, submitted snapshot và server validation theo dòng.
4. Test dòng trùng/đổi thứ tự/xóa dòng, caret/raw decimal, null/missing field, stale rowversion, tab close/reopen/offline restore và save mất ACK.

**Ra khỏi increment:** tạo/sửa server draft real backend đúng contract, khôi phục local draft không gửi; lỗi không gắn nhầm dòng khi UI đã sửa sau submit.

**Không gồm:** post nghiệp vụ, client tự cấp số chứng từ hoặc tự làm nguồn dữ liệu tồn kho.

## AD-04B — Sales posting và mất ACK

**Phụ thuộc:** AD-04A. **Mục tiêu:** hoàn tất Sales có concurrency và recovery được chứng minh xuyên hệ thống.

**Phạm vi/đường dẫn dự kiến:** Core Sales posting use case, API Sales post adapter, recovery UI và integration/fault-injection scenarios.

1. Recheck auth/capability/state trước explicit post; khóa command theo document và origin fence, nhưng không khóa toàn bộ UI đọc/soạn nháp.
2. Persist pending metadata, dispatch một lần, xử lý ACK/outcome chính xác; giá vốn/tồn kho/trạng thái cuối do server trả.
3. Fault injection có kiểm soát ở dev: commit rồi mất ACK, chưa dispatch, timeout lúc thực thi, restart client, epoch/actor mismatch và result expiration.
4. Chứng minh không gửi lại sau 401/refresh/cancel; certified NOT_EXECUTED cần fresh authorized baseline và intent mới của user.

**Ra khỏi increment:** tests chứng minh luồng đi tới trạng thái xác định khi có chứng cứ hợp lệ, giữ unresolved khi không có; không double-post; Owner có hướng dẫn dùng và xử lý lỗi cho phiên bản Sales đầu tiên.

**Không gồm:** tự chứng nhận production, tự yêu cầu B/laptop, tự bật WEB6 hay thay retention backend.

## AD-05A — Goods Receipt

**Phụ thuộc:** AD-04B. **Mục tiêu:** nhập hàng với semantics riêng của Goods Receipt.

**Phạm vi/đường dẫn dự kiến:** UI `Features/GoodsReceipts/`, Core/API `GoodsReceipts/`, typed DTOs và shared coordinator ports.

1. List offset theo API; editor dùng `quantity`/`unitCost`, null và response post đúng contract, không ép Sales DTO vào receipt.
2. Chặn sản phẩm trùng theo quy tắc receipt; vẫn cần stable line identity để lỗi theo submitted snapshot không bị lệch.
3. Local draft/server draft/create/update/post và lost ACK dùng cùng invariant recovery nhưng giữ protocol/operation kind đúng loại.
4. Test duplicates, concurrency, cost rounding/wire precision, unsupported capability, restart/offline và cập nhật inventory phía server.

**Ra khỏi increment:** create/update/post và recovery real backend đã chạy; số liệu cuối so với response/readback server, không ghi inventory client-side.

**Không gồm:** xóa bất biến nghiệp vụ bằng một shared generic document editor.

## AD-05B — Inventory

**Phụ thuộc:** AD-05A. **Mục tiêu:** tra cứu số dư và thẻ kho có quyền, bộ lọc và phân trang đúng.

**Phạm vi/đường dẫn dự kiến:** UI `Features/Inventory/`, Core/API `Inventory/` và query state.

1. Implement balances/stock-card, warehouse/product/date filters, offset paging và trạng thái loading/empty/error.
2. Cancel request cũ; không để response trước ghi đè bộ lọc mới. Hiển thị thời điểm dữ liệu và lỗi cập nhật khi offline; cache không đại diện tồn kho hiện tại.
3. Verify permission changes, strict counts/decimal/date, empty/large pages và chuyển múi giờ UI mà không đổi ngày nghiệp vụ.

**Ra khỏi increment:** dữ liệu/filters/page boundaries khớp real backend; UI không suy ra giá vốn/quyền từ cache; query không khóa nhập liệu ở tab khác.

**Không gồm:** inventory write/offline synchronization hoặc tính lại moving-average ở client.

## AD-06 — In và xuất tài liệu

**Phụ thuộc:** AD-04B, AD-05A. **Mục tiêu:** tài liệu in tiếng Việt có semantics rõ và đường đi native được kiểm chứng.

**Phạm vi/đường dẫn dự kiến:** Core `Documents/Printing/`, Platform `Printing/`, UI print/export commands và contract extension riêng nếu được giao backend work.

1. Chốt nguồn dữ liệu/snapshot được in; PDF canonical phía server cần endpoint/backend deliverable mới, không giả định đã có trong 57 routes.
2. Nếu cần backend mới, ghi dependency/blocker và thực hiện theo phạm vi được giao. Trong lúc đó có thể chứng minh mở/in PDF fixture bằng OS viewer mà chưa gọi đó là business print hoàn tất.
3. Chọn thư viện theo license thực tế; kiểm tra fonts tiếng Việt, A4/A5, page breaks, margins và số/tiền đúng. Tránh coi mọi PDFsharp mới là MIT hoặc QuestPDF Community luôn áp dụng.
4. Native test Windows/macOS/Linux cho open/save/print/cancel/không có viewer/printer; export phải giữ quyền, không gửi dữ liệu sang dịch vụ thứ ba mặc định.

**Ra khỏi increment:** nguồn tài liệu, version/snapshot và license được ghi; PDF thật + từng OS claim có evidence. Không cho DONE khi endpoint bắt buộc chưa có hoặc chưa có quyền phân phối dependency.

**Không gồm:** mua component, triển khai backend production hoặc tự chọn license sản phẩm.

## AD-07A — Package và upgrade

**Phụ thuộc:** AD-04B, AD-05A. **Mục tiêu:** gói phát hành có thể nâng cấp mà giữ draft, pending và quyền sở hữu dữ liệu.

**Phạm vi/đường dẫn dự kiến:** `build/packaging/`, release workflow theo RID, Platform updater adapter, migration/upgrade evidence.

1. Pin Velopack nếu spike xác nhận phù hợp; tách build/package/sign/publish. Tạo artifact không tự xuất bản release.
2. Self-contained packages theo RID được hỗ trợ, native dependencies, data paths ngoài install dir và diagnostics redaction.
3. Test upgrade/downgrade policy, SQLite/schema/layout versions, interrupted update và pending protocol cũ. Chặn activation quanh write unresolved cho đến khi tương thích được chứng minh.
4. Sign/notarize khi có workflow và credentials được Owner cấp; không đưa keys vào repo. Ghi checksum, package versions, dependency/license inventory.

**Ra khỏi increment:** install/launch/update/uninstall behavior và data preservation được chứng minh ở các RID claim; signed/notarized/publication status ghi riêng. Unsigned smoke không được gọi là production release.

**Không gồm:** auto-release trên merge, telemetry opt-in giả định, đòi credential chỉ để hoàn tất docs/build cục bộ.

## AD-07B — Qualification đa nền tảng

**Phụ thuộc:** AD-05B, AD-06, AD-07A. **Mục tiêu:** quyết định phạm vi hỗ trợ dựa trên evidence tích lũy và lượt kiểm tra cuối.

**Phạm vi/đường dẫn dự kiến:** `docs/testing/evidence/`, support matrix, user/admin troubleshooting và release candidate report.

1. Tổng hợp Windows/Linux/macOS versions, CPU/RID, desktop session, IME, scaling/fonts, keyboard, keyring, printing và accessibility có trong support claim.
2. Chạy các kịch bản quan trọng bằng đúng artifact của candidate; ghi SHA/package checksum/backend identity/test counts, không mượn binary từ commit khác.
3. Review regressions về draft/recovery/upgrade/performance; công bố gaps hoặc thu hẹp phạm vi hỗ trợ thay vì ghi PASS theo build matrix.
4. Hoàn thiện hướng dẫn cài đặt, đăng nhập, nhập liệu, offline/recovery, in, chẩn đoán và cập nhật. B chỉ diễn ra khi Owner yêu cầu.

**Ra khỏi increment:** không có blocker nghiêm trọng trong phạm vi công bố; mọi claim nối được tới evidence; bản candidate và tài liệu dùng được độc lập với phiên chat.

**Không gồm:** mặc nhiên phủ mọi Linux distribution, native Wayland khi chỉ thử XWayland, hay đưa review agent thành người nghiệm thu vận hành.

## AD-08 — Security administration

**Phụ thuộc:** AD-03B, AD-04B. **Mục tiêu:** UI quản trị theo những contract Security đã tồn tại và quyền hiện hành.

**Phạm vi/đường dẫn dự kiến:** UI/Core/API `Security/`, preview/apply flow, recovery mappings cho typed Security mutations.

1. Đọc users/roles/permission catalog/check theo endpoint; map đúng 12 typed kinds và capability, giữ revision numeric đúng wire.
2. Preview/import/apply chỉ theo contract và intent được user xác nhận; phân biệt preview đọc với apply mutation.
3. Dùng write barrier/recovery, kiểm tra quyền bị thu hồi và không tự fallback sang route/schema khác.
4. Test permission/revision conflict, lost ACK, exact outcome và không lộ nội dung bí mật trong diagnostics.

**Ra khỏi increment:** kind/capability coverage rõ; dev backend scenarios chạy và hướng dẫn quyền tối thiểu có trong handoff.

**Không gồm:** tạo authorization engine ở client hoặc bulk operations không có contract; có thể triển khai sau MVP.

## AD-09 — Cải tiến có số đo

**Phụ thuộc:** AD-07B. **Mục tiêu:** giảm các chi phí đã đo mà giữ hành vi và mức hỗ trợ.

**Phạm vi/đường dẫn dự kiến:** performance scenarios/baselines và các module có hotspot xác định.

1. Đo cold/warm start, memory, grid/lookup latency, local draft write và API time với dataset/hardware có tên.
2. Chọn một bottleneck mỗi thay đổi; so baseline/candidate cùng điều kiện, ghi tradeoff và regression coverage.
3. Cân nhắc AOT/trimming/cache hoặc SDK dùng chung chỉ khi có lợi ích đo được và dependency/platform compatibility được chứng minh.

**Ra khỏi increment:** có số trước/sau tái lập, không mất wire/recovery/IME/platform correctness. Nếu không có bottleneck đáng giải quyết thì không tạo refactor chỉ để hoàn tất roadmap.

**Không gồm:** synthetic benchmark thay cho trải nghiệm nhập liệu hoặc telemetry ra ngoài được bật tự động.

## AD-10 — Laptop Release publication profile

**Phụ thuộc:** AD-00B, AD-01A. **Mục tiêu:** áp dụng [OWN-AD-03](../decisions/OWN-AD-03.md): laptop chọn `LaptopWinX64`, Release, `win-x64`, `SelfContained=false`; CI tiếp tục Default hiện hữu. Đây là tooling độc lập với AD-09 và qualification AD-07B.

**Phạm vi:** hai profile của runtime/spike, notices và smoke có mode FDD tường minh, hướng dẫn Codex/build và evidence theo môi trường. [Kế hoạch triển khai](../superpowers/plans/2026-12-12-ad-10-laptop-winx64.md).

1. Chọn profile tường minh, CLI truyền Release/RID/SelfContained và publish vào output mới. Giữ lockfiles, plural RID, SDK/package pins và workflows.
2. Kiểm tra FDD có shared runtime reference, đúng RID, không kèm .NET runtime hoặc file sót từ SCD. Notices tiếp tục bao phủ dependencies thật được publish.
3. Giữ default self-contained checks; native smoke laptop ghi SHA/hash, runtime thực chạy, mode, file count/bytes và phạm vi scenario.
4. Chạy repository/tooling gates và CI hiện hữu; native Windows, disk trước/sau chỉ được ghi PASS/MEASURED khi đã chạy.

**Ra khỏi increment:** review xong, các gate áp dụng có evidence đúng SHA; profile được locked restore/publish và startup trên Windows x64 theo môi trường đã ghi. Nếu thiếu SDK/Windows thì PR ghi phần chưa chạy, roadmap giữ IN_PROGRESS.

**Không gồm:** đổi CI package format/matrix, thu hẹp lock graph, AOT/trimming, backend hoặc application behavior, xóa cache/dữ liệu, signing/deployment hay merge tự động.

## AD-11 — Backend baseline requalification và SDK 10.0.405

**Phụ thuộc:** AD-00A, AD-10. **Mục tiêu:** giải quyết [issue #21](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21) bằng backend đã vá dependency và phục hồi contract CI đầy đủ; nâng client SDK lên 10.0.405 trong cùng thay đổi baseline. Đây không phải waiver của AD-10.

**Phạm vi:** source lock, corpus/import receipt, route/OpenAPI capture và provenance, harness lock, SDK và tài liệu hiện hành; client changes tối thiểu nếu delta đã chứng minh cần tương thích. [Execution plan](../superpowers/plans/2026-12-13-ad-11-backend-sdk.md).

1. Ghim candidate backend full SHA đã khảo sát; kiểm active default lock, transitive audit và SDK đúng phiên bản. So sánh toàn bộ delta với pin cũ, không chỉ route count.
2. Re-import allowlist từ Git objects, kiểm blob/hash/tree/license và giữ lịch sử evidence. Review Auth/session, Security revision conflict và mọi thay đổi liên quan contract/recovery.
3. Nâng SDK root và metadata toolchain đồng bộ; regenerate affected locks bằng NuGet, không sửa content hashes tay. Capture Development 200 và Production 404 qua Kestrel HTTPS, review OpenAPI schema delta và replay exact bytes trong CI.
4. Chạy full applicable CI, runtime/package gates và HTTPS/SQL regression theo impact, giữ CI Default và LaptopWinX64 đã duyệt. Không suppress NU1903, không chuyển skip/old SHA thành PASS.

**Ra khỏi increment:** candidate source/corpus/capture/SDK đồng nhất, audit và locked restores đạt, 57 route pairs hoặc delta được review/Owner quyết định nếu thay đổi, replay Ubuntu và applicable client gates PASS, live regression chịu ảnh hưởng có evidence. Chỉ đóng issue sau nghiệm thu và merge được duyệt; main CI ghi riêng.

**Không gồm:** sửa backend ngoài scope, dependency upgrade đại trà, thay CI matrix/publish mode, production deployment, native qualification mới hoặc B trial tự động.

## AD-DEV-01 — LaptopNative và orchestration Backend

**Phụ thuộc:** AD-10, AD-11; phần live cần provider VPS-DEV-01 của Backend tại tools SHA rõ ràng. **Mục tiêu:** thực thi [OWN-AD-04](../decisions/OWN-AD-04.md) nhất quán khi Dev A hoặc nâng pin từ Client trên laptop.

**Phạm vi:** publication wrapper/guard cho runtime/spike, task router Build/Publish/OpenApi/Live, adapter Backend exact source/tools SHA, native SQL fixture/lifecycle contract và evidence sidecar. [Spec](../development/laptop-native.md) · [Plan](../superpowers/plans/2026-12-13-ad-dev-01-laptop-native.md) · [Acceptance](../testing/ad-dev-01-acceptance.md) · [Prompt](../development/prompts/ad-dev-01-laptop-implementation.vi.md).

1. Bắt buộc LaptopWinX64 khi publish laptop, không ép profile lên build/test hoặc SQL-free harness. Giữ restore graph riêng của Client và Host.
2. Không gọi Docker/Compose/WSL/Testcontainers hoặc fallback. Native live chỉ dùng configured SQL instance và owned synthetic fixture; giữ Dev/B data, TLS, roles, process/draft/pending lifecycle.
3. Backend provider có tools SHA riêng nhưng phải dùng exact product pin cho Host/migrator/scripts. Không sửa pin/corpus hoặc tạo sibling runtime dependency để dùng tooling.
4. Kiểm chứng negative routing/profile/source/SQL ownership và một native smoke có liên quan; ghi source/tool/effective publication/runtime/SQL evidence. CI Default giữ nguyên.

**Ra khỏi increment:** code được review, acceptance áp dụng có evidence thật trên SHA đã kiểm chứng và Windows/native SQL scope được ghi rõ. Thiếu provider/SQL thì phần live BLOCKED/NOT_RUN; không ghi DONE từ static tests.

**Không gồm:** đổi CI workflow/checks/matrix, nâng pin/SDK/packages, thay nghiệp vụ/recovery, chạy lại mọi historical suite, merge/deploy/release hoặc B trial. PR tài liệu chỉ chuẩn bị thực thi; roadmap giữ NOT_STARTED cho code.
