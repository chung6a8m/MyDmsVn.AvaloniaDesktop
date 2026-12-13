# Hợp đồng tích hợp MyDmsVn-Vps

## 1. Nguồn được khóa và giới hạn bằng chứng

Backend repository: `chung6a8m/MyDmsVn-Vps`; commit chuẩn của tài liệu này là **`2f7dcb5519c3eea231dc6d703a6630a061e51b96`**, bản merge VPS-DEV-01 có Windows Native audit. [Đối chiếu pin AD-DEV-01](../evidence/ad-dev-01/pin-parity.md). AD-00A dùng pin `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. AD-11 giữ route và fixture bytes, đồng thời kiểm các thay đổi về session, cache và recovery. Xem [hồ sơ AD-11](../evidence/ad-11/README.md). [Backend lock](../../backend-contract.lock.json) giữ metadata provenance cho baseline này.

Backend hiện dùng native ASP.NET Core `net10.0`; [route inventory](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs) khai báo 57 cặp method/path trên v1/v2/v3. [Native API registration](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeApiRegistration.cs) mô tả strict wire rules và chỉ mở `/openapi/v1-native.json` trong Development. Không yêu cầu bật OpenAPI ở production để desktop hoạt động.

Nguồn/corpus không chứng nhận deployment đang chạy, feature flags, schema, TLS hoặc quyền của một actor. Client phải negotiate capability và kiểm tra thực tế; không tự bật server feature, migration hay quyền. Không dùng SQL Server connection từ client.

## 2. Corpus và phương pháp port

| Nguồn đã pin | Phần cần tái sử dụng/kiểm thử |
| --- | --- |
| [WEB2](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/docs/contracts/web2-v1/manifest.json) | Auth, Sales, lookup, error envelopes, numeric và cursor vectors. |
| [WEB3](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/docs/contracts/web3-v1/manifest.json) | GoodsReceipt, Inventory, offset paging, decimal/nullability/concurrency và error cases. |
| [WEB4](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/docs/contracts/web4-v1/manifest.json) | Operation identity, canonical intents/fingerprints, status và sáu Sales/Receipt write kinds. |
| [WEB5](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/docs/contracts/web5-resolution-v1/manifest.json) | Resolution `COMMITTED`/`NOT_EXECUTED`/indeterminate/expired/unavailable. |
| [WEB6](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/docs/contracts/web6-resend-eligibility-v1/README.md) | Default-off receipt và eligibility read-only; không cấp quyền mutation. |
| [Master Write recovery](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/docs/runbooks/master-write-recovery.md) | Catalog/Security typed identity, permissions, rowversion, secret exclusion và terminal resolution. |

Một số manifest giữ nhãn stage lịch sử như “preflight”; đó là provenance của corpus, không phải trạng thái runtime của repo Avalonia. AD-00A nhập fixture bytes được chọn vào `contracts/backend/**`, kiểm tra hash và ghi nguồn; không sửa nội dung corpus để test mới pass. Source directories chưa nhập chỉ được coi là kế hoạch.

Không có public portable desktop SDK trong phần nguồn đã xét. `Desktop.Application`/`Infrastructure.Http` hiện dựa trên `net48`/Json.NET/Windows DPAPI+ACL. Port có chọn lọc codec/state machine/pure logic và tests; không reference server assemblies, kéo toàn bộ desktop cũ hoặc phụ thuộc một sibling checkout. DTO client là explicit boundary model có tests, không do reflection từ server runtime.

## 3. Route families và phạm vi feature

| Nhóm | Routes quan trọng | Chú ý |
| --- | --- | --- |
| Auth | `/api/v1/auth/login`, `/refresh`, `/logout`, `/me`, `/capabilities` trong cùng prefix auth | Login/refresh/logout là POST; me/capabilities là GET. |
| Catalog | `/api/v1/catalog/{products,customers,warehouses,employees}`; `/{id:int}`; `/{id:int}/active`; `/lookup` | CRUD và lookup có contract/capability riêng; không suy từ việc lookup được rằng write được. |
| Sales | `/api/v1/sales-receipts`, `/{saleId}`, `/{saleId}/draft`, `/{saleId}/post` | GET list/detail, POST create/post, PUT draft; keyset paging. |
| GoodsReceipt | `/api/v1/goods-receipts`, `/{receiptId}`, `/{receiptId}/draft`, `/{receiptId}/post` | GET list/detail, POST create/post, PUT draft; offset paging. |
| Inventory | `/api/v1/inventory/balances`, `/api/v1/inventory/stock-card` | Read-only; server sở hữu số dư và giá vốn. |
| Security/Foundation | `/api/v1/security/*`, `/api/v1/foundation/status` | Desktop API/capability/permission phù hợp; Security mutation typed, import preview khác apply. |
| Operations v1 | `/api/v1/operations/context`, `/api/v1/operations/{operationId}` | Original operation status protocol. |
| Operations v2 | `/api/v2/operations/context`, `/api/v2/operations/{operationId}/resolution` | WEB5; dùng selector để negotiate Master Write khi phù hợp. |
| Operations v3 | `/api/v3/operations/resend-context`, `/{operationId}/resend-receipt`, `/{operationId}/resend-eligibility` trong prefix operations | GET, read-only; default-off eligibility không phải gửi lại. |

Bảng là chỉ dẫn feature, không thay route inventory 57 cặp verb/path. AD-00A khóa cả method, đường dẫn, query/header/body, envelope, status và capability cho từng nhóm sẽ dùng; không phát minh delete, bulk-save, PDF hoặc tenant route chưa có nguồn.

## 4. Profile, login và session transport

Login gửi username/password theo contract hiện có. Không thêm tenant, organization hoặc `DeploymentId` selector: nguồn đã xét chưa có các trường đó. Tên profile là local label; origin là HTTPS canonical; `deploymentEpoch` và `actorUserId` đến từ server, không lấy từ tên profile hay dữ liệu tự khai của người dùng.

Bearer token giữ trong RAM. Refresh dùng cookie `__Host-mydmsvn-rt` với `Path=/`, Secure/HttpOnly/SameSiteStrict. Refresh/logout gửi body rỗng; không serialize `{}` hoặc gửi lại credential. Gửi `Origin` đúng canonical origin trên unsafe API requests và `X-Requested-With: XMLHttpRequest` cho cookie-auth requests. AD-00A đối chiếu header value/envelope bằng fixtures và native source.

Một session/origin sở hữu HttpClient, handler và CookieContainer độc lập, long-lived. Không dùng cookie container chung/static giữa tài khoản hoặc handler pool có thể tái sử dụng cookie sang session khác. Profile aliases cùng origin vẫn dùng chung durable write fence dù session containers tách nhau. Không forward Authorization/cookie qua redirect sang origin khác; không tắt kiểm tra TLS để tránh lỗi môi trường.

Refresh là single-flight và gắn session generation. Logout/actor switch tăng generation và hủy hiệu lực kết quả cũ; một refresh về muộn không được phục hồi bearer của actor trước. Reauthenticate trước dispatch giữ nguyên draft. Sau dispatch, mutation không tự replay kể cả nhận 401; read retry nếu có phải được cấu hình riêng và không làm đổi policy của write.

## 5. Capability và concurrency gates

Trước một write: active session/permission → capability của feature → operation context/protocol phù hợp → deployment epoch/actor → concurrency mode/baseline → durable pending → dispatch. Profile DocumentWeb5 dùng sáu document kinds cố định từ contract và feature write/post capability; context WEB5 cũ không có trường `supportedKinds`. Profile MasterWriteV1 bắt buộc kiểm tra `supportedKinds` advertised như dưới đây. Kết quả capability cũ không là quyền ghi vĩnh viễn; refresh sau reauthentication/reconnect và các thay đổi phiên có liên quan.

Catalog/Security mới dùng `master-write-v1` khi được advertised. Selector `X-MyDmsVn-Master-Write: master-write-v1` trên WEB5 context/resolution chọn contract tương ứng; mutation dùng selector cùng `Idempotency-Key` UUIDv4, epoch và proof/fingerprint theo schema chính xác. Chỉ gửi kind có trong `supportedKinds`; không tự chuyển sang legacy write khi thiếu gate.

Catalog Update/SetActive cần `catalogConcurrency=catalog-rowversion-v1` cho mode được chọn và header `X-MyDmsVn-Catalog-RowVersion` từ baseline nguyên gốc. Create không có expected rowversion. Một token mới tải về không được gắn âm thầm vào payload cũ để overwrite. Security dùng expected revisions và catalog digest theo typed intent; bản thân revision vẫn là JSON number.

Tình trạng schema/feature của server do vận hành backend quản lý. Desktop hiển thị gate chưa đáp ứng và cho phép read/draft phù hợp; không chạy migration SQL hoặc đặt environment flag. Một backend không có đúng capability vẫn có thể phục vụ reads theo contract, nhưng không được suy diễn write downgrade.

## 6. Wire types, culture và tiền tệ

| Nhóm dữ liệu | Biểu diễn / quy tắc |
| --- | --- |
| Decimal quantity/money | Invariant JSON strings theo từng field; dấu thập phân `.` và precision/scale đúng corpus. Không float/double trung gian. |
| Int64 IDs/counts của hợp đồng hiện có | JSON strings nơi contract quy định, gồm receipt/sale IDs; URL dùng canonical positive decimal text. Không mất độ chính xác qua JavaScript-number assumptions. |
| Int32 IDs và Security revisions | JSON numeric tokens theo field; Security revisions có thể là Int64 nhưng vẫn numeric. Không global `WriteAsString`. |
| Calendar date | `yyyy-MM-dd`; không đổi thành local midnight rồi chuyển timezone. |
| UTC instant | UTC representation theo field; giữ precision gốc khi timestamp tham gia audit/canonical identity. Không round-trip qua format hiển thị làm mất chữ số. |
| Rowversion | Opaque canonical Base64 của 8 bytes; không số hóa, tăng, so thứ tự hoặc thay bằng timestamp. |
| Null/missing | Sales và WEB3 có quy tắc khác nhau; theo fixture/field. Không tự đồng nhất omitted với explicit null. |
| Cursor / concurrency token | Giữ nguyên giá trị opaque và binding với filters/page size; không suy từ UI pagination. |

Culture chỉ thuộc UI editor/display. Raw text, caret và trạng thái số đang nhập không phải wire value; validate và tạo typed snapshot trước encode. Decode/encode theo allowlist của từng DTO; kiểm tra unknown/duplicate query và JSON constraints theo source. Không copy serializer settings tổng quát rồi coi mọi field đã đúng.

Currency semantics không được suy từ ngôn ngữ tiếng Việt. Không ép money thành số nguyên VND, không chia/nhân 100 và không thêm FX/currency code mà API chưa có. Giữ decimal/scale theo field và chỉ format dấu phân nhóm/ký hiệu tiền ở UI theo cấu hình được xác nhận. Nếu cần đổi quy tắc làm tròn hoặc đa tiền tệ, đó là thay đổi nghiệp vụ/backend riêng. Kết quả tính tiền, tồn và moving-average cuối cùng là của server; phép tính local chỉ là preview có nhãn.

## 7. Khác biệt nghiệp vụ không được làm phẳng

Sales dùng `qty`/`unitPrice`; GoodsReceipt dùng `quantity`/`unitCost`. Sales cho phép nhiều dòng cùng product với local line identity độc lập và semantics `Gift`. `Guid LocalLineId` của editor không phải wire `saleLineId`; dòng mới dùng `"saleLineId": "0"` theo fixture, còn local `Gift` map sang `isGift`. GoodsReceipt từ chối duplicate products. Không deduplicate Sales tự động hoặc tái sử dụng một receipt DTO làm cả hai loại.

Sales list dùng keyset cursor ràng buộc filters/page size. GoodsReceipt và Inventory dùng offset pageNumber/pageSize theo API; Catalog CRUD có defaults riêng. Lookup có required canonical limit và allowlist query. Adapter không đổi cursor thành page number để làm UI tiện hơn; ViewModel chỉ expose navigation mà API hỗ trợ.

Giữ submitted snapshot và stable line IDs để map validation errors. Response về sau khi người dùng sửa/sắp xếp dòng phải được đối chiếu snapshot, không đánh dấu nhầm dòng hiện tại. Quyền, active references, concurrency, posted state và inventory/costing do server kiểm tra; client validation chỉ hỗ trợ trải nghiệm.

## 8. Identity ghi và recovery protocol

Operation scope gồm canonical origin + deploymentEpoch + actorUserId + protocol + operation ID + kind/route/target + fingerprint/proof theo contract. Chỉ một UUID hoặc một result ID không đủ để settle pending. Canonical encoding có vectors riêng; không dùng JSON text hash tùy ý vì thứ tự/escaping khác nhau có thể giữ cùng typed intent, trong khi spelling/whitespace có ý nghĩa theo field.

Master Write bao phủ 12 Catalog kinds: `Catalog.{products|customers|warehouses|employees}.{Create|Update|SetActive}`. Security có 12 typed kinds: User Create/Update/SetActive/SetPassword/SetMembership/SetPermission/Import và Role Create/Update/SetActive/SetPermission/Import. Import Preview không là mutation/journal. Capability từng kind và permission vẫn phải kiểm tra; số lượng kind không chứng minh tất cả đang bật.

Catalog fingerprint gắn intent và expected version khi áp dụng. Security dùng public proof ngẫu nhiên độc lập, còn server HMAC bảo vệ binding bí mật; key/digest server không được chuyển xuống client hay log. Journal chỉ giữ identity metadata, không password, personal detail values hoặc import body.

Pending bền vững phải có trước dispatch, với **một slot theo OS owner + canonical HTTPS origin xuyên account/process**. Không tự retry sau dispatch. `COMMITTED` settle exact identity; exact certified `NOT_EXECUTED` cho phép lấy fresh authorized baseline và người dùng tạo intent mới. Missing/404/bare 409/5xx/expired/unavailable không chứng minh rollback. WEB6 read-only eligibility không cấp quyền resend.

Pending `readback` cũ giữ protocol cũ qua upgrade; không re-label thành Master Write hoặc tạo UUID mới để bỏ fence. [Offline và recovery](../architecture/offline-and-recovery.md) là quy tắc điều phối phía client, gồm storage failure, actor switch và certificate confirmation.

## 9. Gate AD-00A và các thay đổi sau này

AD-00A cần khóa route/corpus/provenance, kiểm chứng codec/canonical vectors và xác định capability matrix cho từng increment; không cần chạy một deployment production. AD-02A thêm transport/session tests; AD-02B thêm persistence/recovery; feature increments chạy contract tests cùng backend evidence thích hợp. Phân biệt source compatibility với real HTTPS + SQL và native package evidence theo [test policy](../testing/test-policy.md).

Khi nâng backend pin: ghi SHA cũ/mới, diff routes/wire/permission semantics/recovery, cập nhật hashes và những vectors bị tác động, rồi review compatibility với pending đang tồn tại. Không regenerate corpus từ server live không rõ version hoặc tự cập nhật pin theo `main`. Chỉ đóng gate khi có chứng cứ thực chạy và giới hạn coverage được ghi rõ.

Hợp đồng này không bổ sung tenant selection, offline posting, auto-resend, PDF route hoặc public portable SDK. Các yêu cầu mới có thể được đề xuất sau, với thay đổi backend/Owner decision rõ ràng; roadmap hiện hành bắt đầu ở [AD-00A/AD-00B](../superpowers/plans/2026-12-01-ad-00-foundation.md).

## 10. Điều phối Backend trong LaptopNative

[OWN-AD-04](../decisions/OWN-AD-04.md) và [spec LaptopNative](../development/laptop-native.md) cho phép tooling phát triển gọi provider Backend đã khóa tại tools SHA riêng. Router có task Publish Host SQL-free và Live SalesDraft cho fixture Integration schema13 mới. Pin hiện hành có Windows Native audit cho Start; xem [tình trạng và lệnh](../development/laptop-native.md#5-lệnh-laptopnative). Đây là orchestration phục vụ A; runtime Client vẫn HTTPS-only và build/CI thông thường không phụ thuộc sibling checkout hoặc SQL provider.

Khi nâng pin trên laptop, khóa backendSourceSha/candidate, build Host/migrator/scripts/product assemblies từ đúng nguồn đó; provider khác SHA không được thay product input. Release Host publication chọn LaptopWinX64 cả restore/publish; composition OpenAPI harness giữ ordinary build SQL-free. Native live cần fixture/schema/actors phù hợp, instance thật và provider đã triển khai. Không lấy CI container/bootstrap hoặc mutable main để chữa thiếu dependency.

Tooling-only changes không tự buộc nâng Backend contract pin. Native sidecar mới tham chiếu receipt/capture bằng hash, không sửa frozen corpus hoặc strict historical evidence schema. Thiếu prerequisite được ghi riêng BLOCKED/NOT_RUN; không kế thừa counts hay acceptance của Backend thành Client.
