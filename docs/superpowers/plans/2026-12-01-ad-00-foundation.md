# AD-00A / AD-00B Implementation Plan

> **For agentic workers:** Dùng `superpowers:subagent-driven-development` hoặc `superpowers:executing-plans` khi có sẵn. Codex không cần cài plugin để chạy kế hoạch: phương thức native là đọc các đầu vào, thực hiện từng task, chạy kiểm chứng rồi review toàn bộ thay đổi. Các bước dùng checkbox để theo dõi.

**Goal:** Khóa hợp đồng backend và toolchain bằng kiểm chứng độc lập, rồi chọn grid/lookup/docking qua một spike nhập liệu có bằng chứng.

**Architecture:** AD-00A tạo corpus có provenance và harness .NET độc lập; chưa tạo năm project runtime. AD-00B phụ thuộc đầu ra đã kiểm chứng của AD-00A, chạy trong `spikes/ad-00b/`, không đưa mã thử nghiệm vào ứng dụng sản xuất.

**Tech Stack:** SDK `10.0.404`, `net10.0`, `xunit.v3` `3.2.2`; spike dùng Avalonia `12.2.0`, CommunityToolkit.Mvvm `8.4.2`, Dock `12.2.0`, ProDataGrid `12.2.0`, Avalonia.Headless.XUnit `12.2.0`, official Fluent Compact.

**Spec:** [Architecture](../../architecture/overview.md), [roadmap](../../roadmap/README.md), [source lock](../../../backend-contract.lock.json). Đây là kế hoạch triển khai tiếp theo, không phải bằng chứng rằng các increment đã chạy.

**Trạng thái tại thời điểm lập kế hoạch:** AD-00A và AD-00B bắt đầu ở `NOT_STARTED`. Xem [roadmap](../../roadmap/README.md) để biết kết quả thực thi và phụ thuộc hiện hành.

## Global Constraints

- Backend duy nhất được pin là `chung6a8m/MyDmsVn-Vps` tại `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`; tên branch không thay cho SHA.
- `global.json` ở root đã pin SDK `10.0.404`; kiểm tra file hiện có, không dựng một pin khác trong spike. Dùng VS 2026 từ 18 hoặc VS Code + SDK cho .NET 10.
- Không reference Server assemblies, Desktop net48, sibling checkout hoặc SQL Server từ client/harness. Fixtures được nhập vào chính repository này.
- Frozen files dưới `contracts/backend/**` giữ nguyên bytes; không đổi BOM, newline, thứ tự JSON hoặc chạy lại generator upstream để thay baseline.
- Mã/tài liệu mới tuân theo `.gitattributes`; lockfiles NuGet được commit. Mọi package của spike có version cụ thể, không floating version.
- Không dùng production credentials, sửa production settings, bật server feature, mua giấy phép, phát hành ứng dụng hoặc coi việc đọc source là runtime certification.
- UI quản lý culture, raw text, caret và trạng thái đang nhập; wire giữ đúng kiểu từng field. Không bật `WriteAsString` toàn cục.
- `LocalDraft`, `ServerDraft`, `PendingUnknown` là các trạng thái khác nhau. Offline chỉ cho phép nhập và lưu nháp; spike không gửi nghiệp vụ.
- Mọi kết quả có source/HEAD SHA, lệnh, OS/runtime, số test discovered/executed/skipped và artifact digest khi áp dụng. Không có test được phát hiện là FAIL.
- Native checks bắt đầu từ spike; compile/headless không chứng minh IME, printing hay hỗ trợ OS. Trial B chỉ chạy khi được yêu cầu.

## Review Focus

- Corpus bị sửa newline, thiếu file hoặc giả pin: importer phải phát hiện trước khi thay corpus; Task 1 có byte/provenance tests.
- Int64 lớn, decimal theo culture và timestamp chính xác: typed codec không làm tròn hoặc đổi wire kind; Task 3 có scalar tests.
- Response đọc đến muộn sau hủy hoặc đóng tab: chỉ query generation hiện hành được đổi UI; Task 5 có race tests.
- Hai Sales lines cùng Product và đổi Gift: mọi thao tác bám `LineId`, không gộp theo ProductId; Tasks 3/6 có assertions.
- IME/invalid raw text đang edit khi scroll hoặc float/dock: bảo toàn nội dung và không commit hai lần; Tasks 6/7 có headless và native scenarios riêng.

## File map và ranh giới

Tất cả đường dẫn trong bảng sau là **file dự kiến tạo/sửa khi thực thi**, không khẳng định chúng tồn tại trong bootstrap.

| Phạm vi | File hoặc nhóm file | Trách nhiệm |
| --- | --- | --- |
| AD-00A import | `tools/import-backend-contract.py`, `tests/tooling/test_import_backend_contract.py` | Nhập offline, kiểm pin/blob/hash, staging atomic, verify corpus đã commit |
| AD-00A provenance | `contracts/backend/`, `contracts/backend/import-manifest.json`, `backend-contract.lock.json` | Bytes upstream, nguồn từng file, commit/tree/blob và trạng thái nhập |
| AD-00A capture | `tools/capture-openapi.py`, `tools/verify-route-inventory.py`, `tests/tooling/test_route_inventory.py`, `contracts/captures/` | Capture Development, phân biệt source inventory và runtime document |
| AD-00A .NET | `tests/MyDmsVn.Client.Contracts.Tests/` | Project test `net10.0` độc lập, typed probes; không phải Client.Api runtime |
| AD-00A policy | `docs/contracts/supported-capability-profiles.md`, `docs/contracts/import-provenance.md` | Profile local, capability requirements, license inventory và cách tái lập |
| AD-00A gates | `.github/workflows/contracts.yml`, `tools/verify-test-results.py` | Restore khóa version, tests khác zero trên Windows/Linux/macOS |
| AD-00B app | `spikes/ad-00b/GridLookupDock.Spike/` | App dùng synthetic data, grid/lookup/edit/dock, không có HTTP nghiệp vụ |
| AD-00B tests | `spikes/ad-00b/GridLookupDock.Spike.Tests/` | xUnit v3 + Avalonia.Headless, async races và trạng thái edit |
| AD-00B decision | `docs/decisions/ad-00b-grid-lookup-dock.md`, `docs/evidence/ad-00b/` | Quyết định có căn cứ, evidence theo OS, khoảng trống đã ghi nhận |

Các lớp `Harness/*` chỉ là đối tượng kiểm chứng chuyển đổi contract. AD-01A sẽ quyết định phần nào được port vào `Client.Api/Core`; không tự biến test project hoặc spike thành dependency sản phẩm.

## AD-00A — Contract & Toolchain

### Task 1: Nhập corpus có pin và bảo toàn bytes

**Files:** Tạo importer, tooling test và provenance files trong file map; sửa `backend-contract.lock.json` sau khi kiểm chứng thành công. Đọc `global.json`, `NuGet.config`, `.gitattributes` hiện có.

**Interfaces:** `import_contracts(bundle: Path, lock: Path, output: Path) -> ImportReport`; `verify_contracts(lock: Path, output: Path) -> ImportReport`. `ImportReport` có `file_count`, `errors`; CLI trả 0 khi hợp lệ, 2 khi từ chối, không thay corpus khi lỗi.

Lock bootstrap hiện có `source`, `routeInventory.expectedMethodPathPairs=57`, `referenceFiles[]`, `corpus.status=NOT_IMPORTED`, `openApi.status=NOT_CAPTURED`; chưa có fixture hashes hay import receipt. Task này định nghĩa extension schema/version cho manifest nhập, giữ metadata gốc và chỉ thêm kết quả sau verify thực.

- [ ] **1.1 — Viết test importer:** `test_rejects_wrong_commit_without_replacing_output`, `test_preserves_bom_crlf_and_sha256`, `test_rejects_manifest_path_escape`, `test_detects_missing_or_mutated_blob`; assert output cũ không đổi khi lỗi, bytes đầu ra bằng đúng blob gốc và một byte đổi làm verify fail.
- [ ] **1.2 — Chạy RED:** `python -m unittest discover -s tests/tooling -p test_import_backend_contract.py -v`; phải phát hiện các test và fail vì importer chưa tồn tại, không dùng lỗi môi trường làm bằng chứng RED.
- [ ] **1.3 — Viết importer:** Đọc một Git bundle được cung cấp rõ ràng, verify object database tạm, xác nhận commit đầy đủ từ lock rồi đọc blob bằng `git cat-file`. Không network trong importer; không nhận ref động, symlink hoặc path ra ngoài allowlist.
- [ ] **1.4 — Khóa allowlist:** Nhập nguyên các thư mục `docs/contracts/web2-v1/`, `web3-v1/`, `web4-v1/`, `web5-resolution-v1/`, `web6-resend-eligibility-v1/`; thêm `NativeRouteContract.cs`, `NativeApiRegistration.cs` tại `src/MyDmsVn.Server.AspNetCoreHost/Composition/` và `docs/runbooks/master-write-recovery.md` làm provenance.
- [ ] **1.4a — Bổ sung nguồn pure contract:** Nhập `src/MyDmsVn.Server.AspNetCoreHost/Features/Auth/AuthController.cs`, `src/MyDmsVn.Server.AspNetCoreHost/CoreApiBoundary.cs`, `src/MyDmsVn.Contracts/MasterWriteProtocol.cs`, `src/MyDmsVn.Contracts/SecurityWriteProtocol.cs`, `tests/MyDmsVn.Server.AspNetCoreHost.Tests/MasterWriteFingerprintTests.cs`, `tests/MyDmsVn.Server.AspNetCoreHost.Tests/MasterWriteSecurityContractTests.cs`. Chỉ dùng làm reference/vectors, không compile thành dependency Server.
- [ ] **1.5 — Giữ nguồn và giấy phép:** Mirror path upstream dưới `contracts/backend/`; giữ manifest, README, notices, license và generator như bytes tham chiếu, không thực thi generator. Liệt kê license files thực có từ tree pin; ghi rõ `NOT_FOUND` nếu thiếu, không suy luận public repo có license mở.
- [ ] **1.6 — Tạo manifest local:** Mỗi file có repository, commit, sourcePath, Git blob SHA, SHA-256, byte length và importedPath; ghi SHA-256 bundle, commit/tree SHA và phiên bản importer. Kiểm manifest upstream khi có hash; không sửa `sourceBaseline` lịch sử trong manifest upstream.
- [ ] **1.6a — Kiểm Git attributes:** `git check-attr text -- contracts/backend/docs/contracts/web4-v1/fingerprint-vectors.json` phải cho `text: unset`; kiểm tương tự toàn allowlist vì `.gitattributes` nested có thể override root. Nếu upstream attributes mâu thuẫn, lưu bản ấy tại provenance path không có hiệu lực Git, giữ bytes và mapping; không sửa bytes để né lỗi.
- [ ] **1.7 — Kiểm toolchain:** Chạy `dotnet --version` tại root; phải là `10.0.404`. Nếu SDK thiếu, cài SDK được pin bằng hướng dẫn phát triển; không đổi `global.json` để tận dụng SDK ngẫu nhiên có sẵn.
- [ ] **1.8 — Nhập và kiểm chứng:** Dùng bundle từ đúng commit đã tải vào `artifacts/source/backend-contract.bundle`; chạy các lệnh bên dưới. Kết quả: các test PASS, `IMPORTED N files` với N > 0, verify exit 0, không lỗi manifest; chỉ lúc này chuyển trạng thái fixture sang imported trong lock.

```bash
python -m unittest discover -s tests/tooling -p test_import_backend_contract.py -v
python tools/import-backend-contract.py --bundle artifacts/source/backend-contract.bundle --lock backend-contract.lock.json --output contracts/backend
python tools/import-backend-contract.py --verify --lock backend-contract.lock.json --output contracts/backend
```

Bundle là input trao đổi, không dependency sibling. Có thể chuẩn bị bằng bare Git repository tạm, fetch SHA vào `refs/contracts/backend-pin`, rồi `git bundle create ... refs/contracts/backend-pin`; checksum bundle không thay việc kiểm commit/blob bên trong. Chỉ commit corpus/manifest; không commit bundle, Git database hay dữ liệu ngoài allowlist.

- [ ] **1.9 — Review và commit:** Kiểm thay đổi Git bằng `git diff --check` và manifest diff; commit `test: pin offline backend contract corpus`. Ghi source pin, các license chưa xác định và lệnh import vào provenance doc.

### Task 2: Capture Development OpenAPI và đối chiếu 57 method/path pairs

**Files:** Tạo capture/route tools và route tests trong file map; tạo `contracts/captures/openapi/v1-native.json`, `contracts/captures/openapi/capture-manifest.json`, `contracts/captures/routes/native-route-inventory.json`; cập nhật lock sau capture.

**Interfaces:** `capture_openapi(base_url: str, output: Path, evidence: Path) -> CaptureManifest`; `compare_routes(source: Path, openapi: Path) -> RouteDiff`. `RouteDiff` có `missing`, `extra`, `duplicates`; chỉ empty cả ba mới PASS.

- [ ] **2.1 — Viết route tests:** `test_counts_method_path_pairs_not_paths`, `test_normalizes_int_constraint_only`, `test_missing_or_duplicate_pair_fails`, `test_excludes_openapi_metadata_keys`; assert GET/POST cùng path là hai pairs và `/products/{id:int}` chỉ chuẩn hóa thành `/products/{id}` để so OpenAPI.
- [ ] **2.2 — Chạy RED:** `python -m unittest discover -s tests/tooling -p test_route_inventory.py -v`; test phải fail ở parser/comparator chưa triển khai.
- [ ] **2.3 — Viết capture/comparator:** Chỉ capture `GET /openapi/v1-native.json` trên Development HTTPS origin đã chuẩn bị bằng dữ liệu synthetic. Không dùng `--insecure`, không theo redirect sang origin khác, không ghi headers/cookies/password vào artifact.
- [ ] **2.4 — Ghi evidence nguồn runtime:** Capture manifest lưu URL không chứa credentials, UTC timestamp, SHA-256 response, backend build SHA/artifact digest và các capability/profile flags không bí mật. `artifacts/source/backend-build.json` phải đến từ build thực đã chạy; việc gõ SHA vào CLI không chứng minh process đang chạy SHA đó.
- [ ] **2.5 — Thực hiện capture:** Với Development instance có inventory phù hợp, chạy lệnh dưới. Nếu chưa có instance hoặc chưa chứng minh build identity, giữ `NOT_CAPTURED`, ghi blocker thật; không lấy source JSON để giả một capture và không sửa production settings để mở endpoint.

```bash
python tools/capture-openapi.py --base-url https://localhost:7243 --output contracts/captures/openapi --backend-evidence artifacts/source/backend-build.json
python tools/verify-route-inventory.py --source contracts/backend/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs --openapi contracts/captures/openapi/v1-native.json --expected-count 57
```

- [ ] **2.6 — Kiểm GREEN và diff:** Chạy route tests cùng comparator; kỳ vọng `57 method/path pairs; missing=0; extra=0; duplicates=0`. Kiểm từng v1/v2/v3 và route-order collision; nếu capture khác inventory, điều tra profile/build trước khi sửa expected count.
- [ ] **2.7 — Review và commit:** Commit `test: capture development OpenAPI route baseline`. OpenAPI capture là bằng chứng schema/inventory của Development instance này, chưa chứng minh authentication, SQL transaction hoặc endpoint behavior.

### Task 3: Tạo typed contract harness cho scalar, auth và ordered lines

**Files:** Tạo `tests/MyDmsVn.Client.Contracts.Tests/MyDmsVn.Client.Contracts.Tests.csproj`; trong project tạo `Harness/FixtureCatalog.cs`, `Harness/WireModels.cs`, `Harness/WireCodec.cs`, `Harness/AuthRequestFactory.cs`, `Harness/SubmittedLineMap.cs`, `ScalarWireTests.cs`, `AuthRequestTests.cs`, `DocumentWireTests.cs`.

**Interfaces:** `FixtureCatalog.Read(string relativePath) -> byte[]`; `WireCodec.DecodeSales(byte[] json) -> SalesDocumentWire`; `WireCodec.EncodeSales(SalesDocumentWire value) -> byte[]`; tương tự `DecodeReceipt/EncodeReceipt` với `ReceiptDocumentWire`. Các record nằm trong `WireModels.cs`, lấy field names và required/nullability từ corpus đã nhập.

`SalesLineWire(long SaleLineId, int ProductId, decimal Qty, decimal UnitPrice, bool Gift)` map sang `saleLineId`/`productId`/`qty`/`unitPrice`/`isGift`; new row có `saleLineId: "0"`, khác với Guid LineId của UI. `ReceiptLineWire(int ProductId, decimal Quantity, decimal UnitCost)` giữ wire names `productId`/`quantity`/`unitCost`.

`AuthRequestFactory.Create(Uri origin, AuthAction action, LoginInput? login) -> HttpRequestMessage`; `AuthAction` là `Login/Refresh/Logout`, `LoginInput` có username/password chỉ tồn tại trong RAM. `SubmittedLineMap.Capture(IReadOnlyList<Guid> lineIds) -> SubmittedLineMap`; `Resolve(int submittedIndex) -> Guid`, index ngoài range bị từ chối.

- [ ] **3.1 — Tạo test project và test RED:** `TargetFramework=net10.0`, `OutputType=Exe`, `RestorePackagesWithLockFile=true`, `xunit.v3=3.2.2`, native xUnit command line, nullable bật; dùng System.Text.Json của framework. Tạo `packages.lock.json` và thư mục output tạm `artifacts/tests/`; không reference project runtime chưa tồn tại.
- [ ] **3.2 — Viết scalar assertions:** `Int64Ids_Retain9007199254740993AndMaxValueAsStrings` kiểm cả `9007199254740993` và `9223372036854775807`; `Int32IdsAndSecurityRevisions_RemainJsonNumbers` kiểm `JsonValueKind.Number`; `DecimalFields_UseInvariantStrings` kiểm `Qty/UnitPrice` và `Quantity/UnitCost` không thành JSON number.
- [ ] **3.3 — Viết scalar negative tests:** `RowVersion_RejectsNonCanonicalOrNonEightByteBase64`; `AuditTimestamp_PreservesExactLexicalPrecision`; `DateOnly_UsesYyyyMmDd`; `CultureDoesNotChangeWire` chạy `vi-VN` và `en-US`. Roundtrip token audit phải bằng nguyên chuỗi; không đi qua phép làm tròn DateTime.
- [ ] **3.4 — Viết auth assertions:** `RefreshAndLogout_HaveZeroBodyBytes`; `UnsafeAuthRequests_UseCanonicalOrigin`; `CookieAuth_AddsRequestedWith` assert giá trị `XMLHttpRequest`; `CookieContainer_DoesNotShareAcrossOriginsOrSessions`. Header probe từ AuthController source phải có `__Host-mydmsvn-rt`, `Path=/`, Secure/HttpOnly/SameSite=Strict, không Domain; Origin không chứa path/trailing slash.
- [ ] **3.5 — Giới hạn cookie test:** Dùng `CookieContainer` riêng và request factory với fake message handler; assert cookie Secure không đi qua HTTP, session thứ hai không thấy cookie session thứ nhất. SameSite là yêu cầu server được kiểm trên header, không giả rằng .NET CookieContainer cung cấp browser SameSite enforcement.
- [ ] **3.6 — Viết ordered-line assertions:** `Sales_RetainsDuplicateProductsGiftAndOrder` giữ hai lines cùng ProductId nhưng khác qty/Gift và thứ tự; `Receipt_DuplicateProductsAreRejected` assert `ArgumentException` khi EncodeReceipt nhận repeated ProductId; `SalesAndReceipt_DoNotRenameEachOthersFields` kiểm tên wire đúng từng family.
- [ ] **3.7 — Viết snapshot assertion:** `FieldErrors_MapToSubmittedLineIdentityAfterUiReorder` lưu mapping index → `Guid LocalLineId` khi submit snapshot; reorder UI không đổi dòng nhận lỗi. LocalLineId không tự thêm vào JSON nếu backend contract không có field đó.

Ví dụ assertion tối thiểu cho object mới do test tạo, không đọc rồi echo fixture:

```csharp
Assert.Equal(JsonValueKind.String, line.GetProperty("saleLineId").ValueKind);
Assert.Equal("0", line.GetProperty("saleLineId").GetString());
Assert.Equal(JsonValueKind.Number, line.GetProperty("productId").ValueKind);
Assert.Equal("1.2500", line.GetProperty("qty").GetString());
Assert.True(line.GetProperty("isGift").GetBoolean());
Assert.Equal(submittedLineId, submittedMap.Resolve(0));
```

- [ ] **3.8 — Chạy RED bằng lệnh dưới:** Dùng `-class` khi khoanh vùng một test class; phải fail do codec/factory chưa hiện thực. Không chỉ parse JSON rồi serialize lại nguyên JsonDocument để làm tất cả test xanh.

```bash
dotnet restore tests/MyDmsVn.Client.Contracts.Tests/MyDmsVn.Client.Contracts.Tests.csproj
dotnet run --project tests/MyDmsVn.Client.Contracts.Tests/MyDmsVn.Client.Contracts.Tests.csproj -c Release -- -xml artifacts/tests/contracts.xml
```

- [ ] **3.9 — Hiện thực typed probes:** Converter chỉ áp dụng field/type cần thiết; serialize từ object được tạo độc lập và deserialize vào typed object. Giữ cursor Sales opaque/keyset, GoodsReceipt/Inventory offset theo corpus; thêm assertion parser không trao đổi hai pagination models.
- [ ] **3.10 — Chạy GREEN và commit:** Restore lại bằng `--locked-mode`, chạy toàn bộ harness; yêu cầu tests > 0, failed=0, skipped=0 cho bộ này. Commit `test: verify typed wire and authentication contracts`; ghi rõ fake HTTP chưa chứng minh refresh thật qua HTTPS.

### Task 4: Chọn capability profiles và kiểm protocol/recovery trước khi mở write

**Files:** Thêm `Harness/CapabilityPolicy.cs`, `Harness/OperationIdentity.cs`, `Harness/CanonicalIntent.cs`, `Harness/RecoveryProbe.cs`, `CapabilityProfileTests.cs`, `ProtocolTests.cs`; tạo profile doc, test-result verifier và contract CI trong file map.

**Interfaces:** `CapabilityPolicy.Evaluate(CapabilitySnapshot snapshot, LocalProfile profile, string operationKind) -> WriteAdmission`; `WriteAdmission` có `Allowed`, `Reason`. `LocalProfile` là `ReadOnly/DocumentWeb5/MasterWriteV1`, chỉ là tên policy client, không phải trường tenant/deployment gửi lên server.

`CapabilitySnapshot` giữ `string Protocol`, `Guid DeploymentEpoch`, `int ActorUserId`, `bool CanWrite`, `bool CanPost`, `IReadOnlySet<string>? SupportedKinds`, `string? CatalogConcurrency`; đây là normalized input từ feature capability + operation context, không là một DTO wire mới. `OperationIdentity` giữ protocol/epoch/actor/operation UUID/fingerprint/kind/method/routeScope và `long? TargetId`.

`DocumentIntent` có identity scope (`Kind`, `Method`, `RouteScope`, `TargetId`) và đúng một typed Sales/Receipt payload; `CanonicalIntent.Hash(DocumentIntent intent) -> string` port encoding WEB4. Cùng file có `HashCatalog(string kind, int? target, IReadOnlyList<object?> fields) -> string`, chỉ nhận các typed primitives null/string/int/long/bool của encoding MasterWrite. `ResolutionReply` có identity, state, outcome và terminal (`DecisionId`, `CaseId`, `DecidedAtUtc` giữ nguyên precision). `RecoveryProbe.Classify(OperationIdentity pending, ResolutionReply reply) -> RecoveryDisposition` trả `KeepPending/Committed/CertifiedNotExecuted`; nó không gửi HTTP hoặc xóa pending.

- [ ] **4.1 — Viết capability tests:** `MissingCapability_DeniesWriteWithoutDowngrade`; `CatalogUpdate_RequiresCatalogRowversionV1`; `UnsupportedKind_DeniesEvenWhenProtocolMatches`; `ReadOnlyProfile_NeverAdmitsWrite`. Assert `Allowed=false` và reason cụ thể khi một điều kiện thiếu.
- [ ] **4.2 — Khóa profile matrix:** ReadOnly chỉ cho reads được quyền; DocumentWeb5 yêu cầu `web5-resolution-v1`, đúng actor/epoch, feature Write/Post phù hợp và sáu kinds cố định `Sales.{Create,Update,Post}`/`Receipt.{Create,Update,Post}` từ corpus. WEB5 context cũ không có `supportedKinds`; không thêm field này lên wire. MasterWriteV1 yêu cầu `master-write-v1`, kind có trong `supportedKinds` được advertised và `catalogConcurrency=catalog-rowversion-v1` cho existing-row Catalog writes. Không biến capability thành permission.
- [ ] **4.3 — Viết protocol assertions:** `CanonicalFingerprint_MatchesPinnedVectors`; `CatalogFingerprint_MatchesPinnedSourceVectors` dùng expected values trong `MasterWriteFingerprintTests.cs`; `SalesOrderOrGiftChange_ChangesFingerprint`; `IdentityMismatch_AlwaysKeepsPending`; `Bare404409TimeoutAnd5xx_DoNotProveNotExecuted`; `CertifiedNotExecuted_IsNotAutomaticResend`; `Web6Eligibility_NeverAdmitsBusinessWrite`.
- [ ] **4.4 — Chạy RED rồi hiện thực:** Lệnh harness ở Task 3 phải fail đúng các assertions mới trước khi port thuật toán. So canonical bytes/hash với WEB4 vectors độc lập; không lấy expected hash từ hàm đang test. Giữ đủ 12 Catalog kinds và 12 typed Security kinds theo nguồn pin; kiểm các constants/scopes với hai file Protocol đã nhập. Security proof không tái sử dụng Catalog fingerprint hoặc chứa secret trong journal.
- [ ] **4.5 — Khóa recovery scope:** Test exact identity gồm actor/epoch/protocol, COMMITTED đúng identity mới phân loại settled; certified NOT_EXECUTED chỉ mở đường đọc baseline có quyền và intent mới sau xác nhận. Test pending `readback` giữ protocol cũ sau upgrade; profile mới không viết lại metadata cũ.
- [ ] **4.6 — Phân biệt probe/runtime:** Ghi yêu cầu chưa hiện thực: một HttpClient/handler/CookieContainer mỗi session/origin, refresh single-flight có generation fence, một pending slot theo OS owner+HTTPS origin xuyên account/process, persist trước dispatch, dispatched write không tự retry kể cả 401/cancel. Runtime/durability tests thuộc AD-01A/AD-02B; không nhận PASS từ classifier.
- [ ] **4.7 — Tạo CI:** Windows, Linux, macOS dùng SDK pin; chạy tooling tests, offline corpus verify, route compare, locked restore và native xUnit runner. `verify-test-results.py` đọc xUnit XML, fail nếu total=0, failed>0, errors>0 hoặc skipped không khai báo; dùng test `test_zero_or_missing_results_fail` và `test_failed_or_skipped_results_fail` trước implementation.
- [ ] **4.8 — Chạy gate đầy đủ:** `python tools/verify-test-results.py artifacts/tests/contracts.xml --require-nonzero --allow-skipped 0`; expected exit 0 và summary khớp XML. Artifact CI giữ reports và source/HEAD SHA, không có tokens/body/dữ liệu thật; dùng cache packages nhưng không cache CookieContainer hoặc credentials.
- [ ] **4.9 — Review và commit:** Commit `test: gate supported protocol profiles across platforms`. AD-00A chỉ hoàn tất khi Task 1–4 có evidence cùng source pin, capture hợp lệ và CI đúng HEAD; cập nhật roadmap sau khi review, không lấy CI của commit trước làm CI của final HEAD.

## AD-00B — Grid / Lookup / Dock spike

**Dependency:** AD-00A hoàn tất và corpus/capability decision đọc được từ checkout sạch. Nếu AD-00A thiếu capture hoặc fixtures chưa verify, AD-00B không tự chọn giả một wire contract.

### Task 5: Spike tách biệt và lookup chỉ đọc có cancellation

**Files:** Tạo `spikes/ad-00b/README.md`; app project `GridLookupDock.Spike.csproj`, `Program.cs`, `App.axaml`, `App.axaml.cs`, `MainWindow.axaml`, `MainWindow.axaml.cs`, `Lookup/IProductLookup.cs`, `Lookup/SyntheticProductLookup.cs`, `Lookup/LookupController.cs`; test project, `HeadlessAppBuilder.cs` và `LookupRaceTests.cs` trong thư mục test đã nêu.

**Interfaces:** `IProductLookup.SearchAsync(string query, CancellationToken cancellationToken) -> Task<IReadOnlyList<ProductOption>>`; `ProductOption(int ProductId, string Code, string Name, string Unit)`. `LookupController.QueryAsync(string query) -> Task`; controller có `Items`, `Error`, `IsLoading`, implements `IDisposable` và tự tăng query generation. `HeadlessAppBuilder.BuildAvaloniaApp() -> AppBuilder` cấu hình App với headless platform; đăng ký bằng assembly `AvaloniaTestApplication`, UI tests dùng `AvaloniaFact`.

- [ ] **5.1 — Tạo scaffold nhỏ cùng RED tests:** App dùng `Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent` `12.2.0`, `CommunityToolkit.Mvvm` `8.4.2`, `Dock.Avalonia`/`Dock.Model.Mvvm` `12.2.0`, `ProDataGrid` `12.2.0`. Test project dùng `xunit.v3` `3.2.2`, `Avalonia.Headless.XUnit` `12.2.0`; bật `RestorePackagesWithLockFile=true` và khóa transitive dependencies trong mỗi `packages.lock.json`.
- [ ] **5.2 — Viết race tests:** `LateResponse_DoesNotReplaceNewerResults`, `DisposedLookup_IgnoresCompletion`, `CancelledQuery_DoesNotShowErrorForCurrentQuery`. Dùng `TaskCompletionSource`, hoàn thành query B trước A; assert Items cuối chỉ là B và callback sau Dispose không đổi state.
- [ ] **5.3 — Chạy RED rồi implementation:** Dùng generation check ngoài cancellation, vì provider có thể trả kết quả dù đã cancel. Synthetic provider chứa tiếng Việt và Unit; không API endpoint, connection string hoặc bearer token trong spike.
- [ ] **5.4 — Dựng read-only lookup view:** Chọn bằng keyboard và mouse trả đúng ProductOption; filter có empty/loading/error state. Commit selection bằng ID ổn định, không bằng display text hay row index thay đổi khi sort.
- [ ] **5.5 — Chạy GREEN:** Lệnh dưới phải có tests > 0 và failed=0; chạy app hiển thị Fluent Compact và lookup synthetic. Ghi license/dependency inventory thực tế; version không restore được là lỗi cần xử lý, không tự nâng package để vượt gate.

```bash
dotnet restore spikes/ad-00b/GridLookupDock.Spike.Tests/GridLookupDock.Spike.Tests.csproj
dotnet run --project spikes/ad-00b/GridLookupDock.Spike.Tests/GridLookupDock.Spike.Tests.csproj -c Release -- -xml artifacts/tests/ad-00b.xml
dotnet run --project spikes/ad-00b/GridLookupDock.Spike/GridLookupDock.Spike.csproj -c Release
```

- [ ] **5.6 — Review và commit:** Commit `spike: add isolated read-only product lookup`; README ghi cách chạy và rằng mã có thể bị bỏ sau quyết định, không làm production foundation tự động.

### Task 6: Edit Sales lines, culture/raw text và keyboard contract

**Files:** Thêm app `Editing/SalesLineVm.cs`, `Editing/EditCellController.cs`, `Editing/SubmittedLines.cs`, `Views/SalesGridView.axaml`, `Views/SalesGridView.axaml.cs`; test `SalesLineIdentityTests.cs`, `EditCellTests.cs`, `SalesGridHeadlessTests.cs`.

**Interfaces:** `SalesLineVm` có `Guid LineId`, `long SaleLineId`, `int ProductId`, `string Unit`, `string QtyText`, `string UnitPriceText`, `bool Gift`; new rows có SaleLineId=0 nhưng LineId khác nhau. `EditCellController.Begin(string originalText, int originalCaret) -> void`; `UpdateRaw(string text, int caret, bool composing) -> void`; `Commit(CultureInfo culture) -> EditResult`; `Cancel() -> void`; `EditResult` là `Committed/Invalid/PendingComposition`.

`SubmittedLines.Capture(IReadOnlyList<SalesLineVm> lines) -> SubmittedSnapshot` giữ thứ tự, LineId và parsed values của snapshot; capture thất bại nếu còn field invalid/composing. Nó không tạo HTTP request hoặc tính giá vốn/tồn kho có thẩm quyền.

- [ ] **6.1 — Viết duplicate/Gift tests:** Hai rows cùng ProductId có LineId khác; sửa qty hoặc toggle Gift row A không đổi row B. `SubmittedSnapshot_RetainsOrderAndLineIds` assert thứ tự/chỉ số map lỗi ổn định ngay cả khi người dùng reorder sau capture; Unit của mỗi Product được giữ và hiển thị, không tự đổi đơn vị.
- [ ] **6.2 — Viết raw text tests:** `IntermediateText_DoesNotBecomeZero` với `""`, `"-"`, dấu decimal và dấu decimal ở cuối; `InvalidCommit_RetainsTextAndCaret`; `CultureSpecificDecimal_ExportsInvariantValue` với `vi-VN: "1,25"` và `en-US: "1.25"`; assert số 1.25 chỉ được xuất sau commit hợp lệ, không parse theo current machine culture ngầm.
- [ ] **6.3 — Viết keyboard tests:** Enter commit đúng một lần rồi đi xuống, Tab commit rồi sang editable cell kế, Shift+Tab đi ngược, Escape phục hồi giá trị/caret trước edit. Khi invalid, Enter/Tab giữ focus và nội dung tại cell; không mặc định sửa lỗi bằng zero hoặc bỏ chữ.
- [ ] **6.4 — Viết composition model test:** `EnterDuringComposition_DoesNotCommitOrNavigate`; `CompositionEnd_LeavesFinalTextForExplicitCommit`. Test headless chứng minh policy của controller, không giả lập hoàn chỉnh bộ gõ OS.
- [ ] **6.5 — Chạy RED và nối control:** Chạy spike tests trước khi viết edit controller; sau đó bind vào editing pipeline ProDataGrid có explicit begin/commit/cancel. Chặn double handling giữa key handler, binding update và row edit; Gift vẫn là field riêng, không tự gộp lines hoặc suy ra nghiệp vụ free-of-charge ngoài contract.
- [ ] **6.6 — Chạy GREEN và kiểm UI:** Chạy lại lệnh Task 5 với locked restore; headless phải thực sự load AXAML, tạo control và phát keyboard events qua control. ViewModel-only tests không thay cho control-binding tests; thêm AutomationId và tên accessible cho lookup/cell.
- [ ] **6.7 — Review và commit:** Commit `spike: verify sales editing and keyboard behavior`; lưu các lỗi control thực gặp cùng minimal repro, không đánh dấu PASS bằng việc thay tất cả cell bằng TextBox ngoài grid.

### Task 7: Virtualization, dock lifecycle và evidence native

**Files:** Thêm app `Workspace/DocumentSession.cs`, `Workspace/DockFactory.cs`, `Diagnostics/GridProbe.cs`; test `DockLifecycleTests.cs`, `VirtualizationHeadlessTests.cs`; tạo decision/evidence docs trong file map và workflow `.github/workflows/ad-00b-spike.yml`.

**Interfaces:** `DocumentSession(Guid documentId)` sở hữu Sales lines, controller và lookup; `Dispose() -> void` hủy subscription/query một lần. `DockFactory.CreateDocument(DocumentSession session)` tạo một dock document theo API Dock đã pin; mọi move/reparent dùng lại session này. `GridProbe.Snapshot() -> GridMetrics` có total/realized rows/cells, visible columns và active LineId.

- [ ] **7.1 — Viết dock tests:** `FloatAndRedock_PreservesSessionRawTextAndLineIdentity`, `RestoredLayout_DoesNotDuplicateCommitSubscription`, `ClosingDocument_CancelsLookupAndDisposesOnce`. Assert cùng reference session sau di chuyển, một Enter tăng commit counter đúng 1, close lần hai không gọi dispose nghiệp vụ thêm lần nữa.
- [ ] **7.2 — Viết virtualization tests:** Synthetic fixture 10.000 rows × 40 columns, viewport cố định 1280×800; scroll dọc/ngang rồi quay lại row đang edit. Assert 0 < realized rows < total rows, 0 < realized cells < realized rows × total columns khi column virtualization bật, raw text/Gift/LineId vẫn đúng; nếu control không hỗ trợ thì ghi FAIL/limitation, không giả property.
- [ ] **7.3 — Chạy RED rồi nối Dock/GridProbe:** Không rebuild VM theo vị trí dock. Layout chỉ lưu cấu trúc hiển thị và document IDs; draft state riêng, không serialize tokens/callbacks vào layout. Đo startup/scroll/typing và allocations với dataset/viewport/OS rõ ràng; chưa đặt hoặc tuyên bố SLO sản phẩm từ máy CI.
- [ ] **7.4 — Chạy GREEN headless:** Run spike suite, kiểm xUnit XML bằng verifier Task 4. Test assertion trạng thái tồn tại độc lập với screenshot; screenshot phục vụ review layout, không thay validation dữ liệu.
- [ ] **7.5 — Build native artifacts sớm:** Workflow matrix Windows/Linux/macOS build và publish spike tương ứng RID runner, `--self-contained true`; upload package cùng SHA-256, SDK/package lock digest và HEAD SHA. Build từng RID không tương đương chạy package trên OS đó; ghi đúng artifact nào đã khởi chạy.

Ví dụ publish job Linux x64: `dotnet publish spikes/ad-00b/GridLookupDock.Spike/GridLookupDock.Spike.csproj -c Release -r linux-x64 --self-contained true -o artifacts/ad-00b/linux-x64`. Expected: exit 0, executable và runtime files trong output; job Windows/macOS thay bằng RID khớp runner và ghi RID ấy trong evidence.

- [ ] **7.6 — Chạy native scenarios trên môi trường thực có sẵn:** Nhập tiếng Việt bằng IME, composition + Enter/Tab/Escape, paste/undo, đổi focus, float/dock giữa cửa sổ, DPI/scaling và horizontal scroll lúc edit; dùng synthetic data và artifact của chính HEAD đang review. Ghi OS/version, display server trên Linux, input method, thao tác và kết quả từng scenario.
- [ ] **7.7 — Phân biệt evidence:** Windows/macOS có thể dùng Appium khi phù hợp; Linux dùng native/manual hoặc công cụ được kiểm chứng vì không giả một Linux Appium desktop driver ổn định. OS/scenario chưa chạy ghi `UNKNOWN`/`NOT_RUN`; lỗi biết rồi ghi `FAIL`. Trial B không được yêu cầu vẫn là `NOT_REQUESTED`, không là điều kiện thường trực để đóng công việc A.
- [ ] **7.8 — Ra quyết định grid/dock:** Decision ghi `ACCEPTED_FOR_AD01`, `REJECTED` hoặc `INCONCLUSIVE` cho từng candidate, link evidence và limitation. ProDataGrid là ứng viên đầu; official DataGrid đã deprecated/bugfix-only nên không làm mặc định, TableView chỉ đọc. Vendor TreeDataGrid chỉ là phương án thương mại sau quyết định license riêng; không tự mua hoặc coi license đã được duyệt.
- [ ] **7.9 — Xử lý khoảng trống:** Thiếu native OS không được nâng thành PASS hay tuyên bố support OS; có thể ghi lựa chọn kỹ thuật provisional với native qualification còn mở. Nếu còn FAIL về mất dữ liệu/IME/double commit ở môi trường đã chạy, sửa rồi kiểm lại hoặc kết luận INCONCLUSIVE; không cho AD-01A phụ thuộc một quyết định control chưa đủ căn cứ.
- [ ] **7.10 — Review và commit:** Commit `spike: record grid dock and native evidence`; cập nhật roadmap cùng trạng thái thật. Spike có thể hoàn tất đánh giá dù một candidate bị loại; việc bắt đầu AD-01A cần quyết định control khả dụng và phạm vi platform limitations rõ ràng.

## Acceptance và bàn giao thực thi

- [ ] Checkout sạch chạy corpus verify offline không cần backend checkout; tất cả bytes, source pins và license/provenance records khớp.
- [ ] AD-00A có Development capture thật và đối chiếu đúng 57 pairs; mọi capture chưa thực hiện giữ `NOT_CAPTURED`, không đóng increment bằng source-only metadata.
- [ ] Harness kiểm kiểu dữ liệu, auth headers/cookies, ordered lines, canonical protocol và capability policy bằng assertions có nghĩa; không chỉ echo fixture hoặc đếm file.
- [ ] AD-00B giữ biệt lập, lookup chỉ đọc, synthetic data, không gửi write; decision có headless/native evidence và các giới hạn thực tế của từng OS.
- [ ] Review toàn bộ diff theo kiến trúc, contract và test policy; sửa phát hiện rồi chạy lại gate bị ảnh hưởng. Chỉ dùng review độc lập khi có người/agent thật làm review; không bắt buộc thêm một người vận hành.
- [ ] CI required của increment áp dụng trên **final HEAD**, có run URL, tested SHA, package hashes và số tests/skips; nếu commit cuối đổi code/gate thì đợi CI của commit đó. CI bootstrap documentation-only không thay gate .NET tương lai.
- [ ] Cập nhật roadmap từ `NOT_STARTED` theo evidence thực; ghi phần chưa chạy, chỉ định task tiếp theo AD-01A theo dependency. Không đánh dấu application runtime, durable recovery, production readiness hoặc cross-platform qualification hoàn tất từ hai increment này.

Kế hoạch này chỉ được thực thi khi công việc triển khai AD-00A/AD-00B nằm trong yêu cầu đang hoạt động. Yêu cầu hiện tại về tài liệu/commit không đồng nghĩa đã chạy các checkbox; Codex có thể thực hiện native mà không cài Superpowers, đọc cùng spec và giữ nguyên các gate.

## Nguồn chính thức để thực thi

- [Native route inventory tại pin](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs) và [Development OpenAPI registration](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeApiRegistration.cs).
- [Sales create fields](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/docs/contracts/web2-v1/sales-create-request.json), [WEB5 context fields](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/docs/contracts/web5-resolution-v1/context-response.json), [cookie response](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/src/MyDmsVn.Server.AspNetCoreHost/Features/Auth/AuthController.cs), [Origin/header boundary](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/src/MyDmsVn.Server.AspNetCoreHost/CoreApiBoundary.cs).
- [Master-write recovery tại pin](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/docs/runbooks/master-write-recovery.md); fixture README/manifest giữ provenance lịch sử riêng, không kế thừa acceptance của backend.
- [Avalonia 12 changes](https://docs.avaloniaui.net/docs/avalonia12-breaking-changes), [Avalonia.Headless.XUnit 12.2.0](https://www.nuget.org/packages/Avalonia.Headless.XUnit/12.2.0), [xunit.v3 3.2.2](https://www.nuget.org/packages/xunit.v3/3.2.2), [xUnit native command line](https://xunit.net/docs/getting-started/v3/cmdline).
- [ProDataGrid editing](https://wieslawsoltes.github.io/ProDataGrid/articles/editing-interaction-model.html), [virtualization](https://wieslawsoltes.github.io/ProDataGrid/articles/scrolling-virtualization.html), [Dock](https://github.com/wieslawsoltes/Dock), [themes](https://docs.avaloniaui.net/docs/styling/themes).
- [Official DataGrid status](https://docs.avaloniaui.net/controls/data-display/structured-data/datagrid/), [TreeDataGrid](https://docs.avaloniaui.net/controls/data-display/structured-data/treedatagrid), [native UI/Appium guidance](https://docs.avaloniaui.net/docs/testing/ui-testing-with-appium), [HttpClient lifetime/cookies](https://learn.microsoft.com/en-us/dotnet/fundamentals/networking/http/httpclient-guidelines).

Sau khi hoàn tất đánh giá AD-00B, Owner đã duyệt [kế hoạch AD-00C](2026-12-01-ad-00c-grid-qualification.md) và [amendment](../../decisions/ad-00c-grid-qualification.md). Điều kiện chọn control ở bước 7.9–7.10 áp dụng cho phần dùng editor. Runtime/Dock shell trung tính của AD-01A có thể bắt đầu độc lập.
