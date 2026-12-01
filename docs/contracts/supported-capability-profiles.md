# Profile capability của AD-00A

Ba profile là lựa chọn local của client. Server cấp `actorUserId` và `deploymentEpoch` qua context. Harness nhận feature capability cùng context và đối chiếu actor/epoch với phiên đã được admit tại cùng HTTPS origin. Quyền hiện hành của actor vẫn do server quyết định cho từng thao tác.

| Profile | Context và kind | Điều kiện |
| --- | --- | --- |
| `ReadOnly` | Reads theo quyền | Từ chối mọi business write. |
| `DocumentWeb5` | `web5-resolution-v1`, sáu kind `Sales.{Create,Update,Post}` và `Receipt.{Create,Update,Post}` | Create/Update cần Write của feature tương ứng. Post cần Post. WEB5 không khai báo `supportedKinds`. |
| `MasterWriteV1` | `master-write-v1`, kind phải vừa được client hỗ trợ vừa xuất hiện chính xác trong `supportedKinds` của server | Yêu cầu Write/permission của feature đó. Catalog Update và SetActive còn cần `catalogConcurrency=catalog-rowversion-v1` và baseline rowversion gốc khi tạo intent. |

Selector `X-MyDmsVn-Master-Write: master-write-v1` chọn contract Master trên WEB5 context/resolution và mutation. Catalog có 12 kind từ bốn family `products`, `warehouses`, `employees`, `customers`, mỗi family có Create, Update, SetActive. Security có User Create/Update/SetActive/SetPassword/SetMembership/SetPermission/Import và Role Create/Update/SetActive/SetPermission/Import. Import dùng `/api/v1/security/import/apply`. Preview chỉ đọc. Khi thiếu gate, client có thể tiếp tục đọc/lưu nháp theo quyền. Profile không tự hạ chế độ ghi. [Nguồn Catalog](../../contracts/backend/src/MyDmsVn.Contracts/MasterWriteProtocol.cs) và [nguồn Security](../../contracts/backend/src/MyDmsVn.Contracts/SecurityWriteProtocol.cs).

## Bằng chứng contract

- WEB4 khóa UTF-8 canonical và SHA-256 bằng 24 vector, gồm sáu document kinds, thứ tự/Gift, decimal cố định bốn số thập phân, Unicode và alias rowversion lịch sử của Sales. Codec gửi request vẫn yêu cầu rowversion Base64 chuẩn. [WEB4 vectors](../../contracts/backend/docs/contracts/web4-v1/fingerprint-vectors.json).
- MasterWriteFingerprintTests ở pin cung cấp bộ input và các quan hệ bằng/khác nhau. Harness bổ sung digest cố định tính độc lập bằng Python SHA-256 từ strict UTF-8 length prefix và typed little-endian primitives. Khi Catalog write có rowversion, trường đầu tiên là domain `catalog-rowversion-v1`, tiếp theo là rowversion gốc rồi tới các trường request theo thứ tự của kind. Security dùng public proof ngẫu nhiên 32 byte. Server sở hữu HMAC cho secret. [Catalog inputs](../../contracts/backend/tests/MyDmsVn.Server.AspNetCoreHost.Tests/MasterWriteFingerprintTests.cs) và [Security proof](../../contracts/backend/tests/MyDmsVn.Server.AspNetCoreHost.Tests/MasterWriteSecurityContractTests.cs).
- Harness phân loại response đang được đọc với quyền hiện hành. `COMMITTED` cần exact identity và result phù hợp với kind/target. `NOT_EXECUTED` cần terminal đúng decision/case/timestamp. Probe giữ nguyên chuỗi audit precision. Bước release fence cần xác nhận lại certificate/identity, fresh authorized baseline và thao tác chủ động tạo intent mới. Catalog conflict cần reason/case đúng và kiểm tra rowversion hiện hành đọc được. WEB6 eligibility là read-only kể cả khi decision là `ALLOW`. [WEB5 corpus](../../contracts/backend/docs/contracts/web5-resolution-v1/README.md) và [recovery runbook](../../contracts/backend/docs/runbooks/master-write-recovery.md).

## Phụ thuộc runtime

AD-01A/AD-02A phải thiết lập một HttpClient/handler/CookieContainer cho từng session/origin, refresh single-flight và session generation fence. AD-02B phải kiểm một pending slot theo OS owner + canonical HTTPS origin xuyên account/process/tab, persist trước dispatch, giữ fence khi store hỏng và giữ protocol readback cũ qua upgrade. Journal chỉ chứa bounded identity metadata. Draft và request body có vòng đời riêng. Sau dispatch, 401, cancel, timeout hay lost ACK đều giữ quy tắc không tự retry mutation. [Hợp đồng offline và recovery](../architecture/offline-and-recovery.md).

Các probe AD-00A chạy offline và không thao tác session thật, HTTP mutation, SQL hoặc durable storage. Các gate runtime cần HTTPS/SQL, fault injection và evidence theo increment sở hữu. [Test policy](../testing/test-policy.md).
