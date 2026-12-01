# Offline, draft bền vững và recovery

## 1. Hợp đồng sản phẩm

Offline đã được duyệt cho dự án này: người dùng tiếp tục nhập, sửa và lưu **draft cục bộ** khi mất kết nối. Ghi sổ, thay đổi tồn kho, giá vốn và accounting vẫn phải được backend thực hiện. Kết nối trở lại không tự đẩy một hàng đợi nghiệp vụ.

Thiết kế phục hồi dựa trên backend `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125` và [master-write recovery runbook](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/docs/runbooks/master-write-recovery.md). Các quy tắc nguồn được dùng làm contract; việc bật mode, migration hoặc can thiệp operator trên backend không thuộc client bootstrap. Xem [hợp đồng tích hợp](../contracts/backend-integration.md).

## 2. Ba trạng thái cần phân biệt

| Khái niệm | Ý nghĩa | Hành vi UI |
| --- | --- | --- |
| `LocalDraft` | Nội dung do client giữ, có thể chưa hợp lệ/chưa tồn tại trên server | Hiển thị lần lưu cục bộ và lỗi lưu nếu có; cho tiếp tục nhập offline. |
| `ServerDraft` | Bản draft backend đã xác nhận, có ID và concurrency token phù hợp | Local edits có thể mới hơn baseline server; hiển thị hai trạng thái lưu riêng. |
| `PendingUnknown` | Có một intent đã chuẩn bị/dispatch mà client chưa chứng minh được kết quả cuối cùng | Giữ identity và durable fence; chỉ thực hiện recovery reads, không gửi lại mutation. |

Ba khái niệm không loại trừ nhau: editor có thể có LocalDraft mới hơn ServerDraft trong khi một lần update trước còn PendingUnknown. UI không được dùng “đã lưu” chung cho autosave và server save, hoặc dùng sự hiện diện của ServerDraft để suy ra lần post chưa chạy.

## 3. Tách dữ liệu theo mục đích

| Kho dữ liệu | Nội dung cho phép | Phạm vi / giới hạn |
| --- | --- | --- |
| Draft SQLite | Raw text, dòng có stable local ID, lựa chọn lookup, server baseline/version, local revision và trạng thái validation cần khôi phục | Theo OS owner + profile + actor; draft có schema version. Không ghi password, bearer, cookie hoặc Security secret. |
| Pending journal | Schema/protocol version, canonical origin, epoch, actor, operation ID, kind, method/route scope, target, public fingerprint/proof và metadata recovery tối thiểu có giới hạn | Một slot theo OS owner + canonical origin, dùng chung qua account/profile/process. Không body, tên/địa chỉ/điện thoại, import payload hay secret. |
| Layout | Dock/tab placement, window geometry, document reference được phép mở lại | Tách file/schema/vòng đời khỏi draft và pending; không chứa token hoặc command. |
| Session/secret storage | Bearer và cookie trong RAM; secret persistence chỉ khi có feature được qualification với OS keyring | Không fallback plaintext. Hủy session cũ khi logout/đổi actor. |

Draft SQLite mặc định không encrypted. OS ACL và phân vùng actor trong app không phải mã hóa theo business account. Người dùng cùng OS owner có thể có quyền đọc dữ liệu cục bộ; không mô tả profile như một security boundary mật mã. Giới hạn retention/export/delete của draft phải hiển thị đúng dữ liệu thực tế khi triển khai; pending chưa giải quyết không bị dọn bằng TTL hoặc “clear cache”.

Fingerprint không thay body cache. Với Security, dùng public proof ngẫu nhiên theo protocol; không tạo password hash/digest phía client rồi lưu vào journal. Không log request/response body nhạy cảm; diagnostic tối thiểu phải qua redaction và không trở thành bản sao nội dung journal.

## 4. Durable fence: phạm vi không được thu hẹp

**Một write slot cho mỗi OS owner + canonical HTTPS origin, xuyên mọi business account, profile và tiến trình.** Hai profile cùng origin cùng dùng một slot. Đổi tài khoản, logout, mở thêm process hoặc tạo tab khác không giải phóng slot. Không thay bằng khóa theo actor, document, operation kind hoặc một `SemaphoreSlim` trong process.

AD-02B phải triển khai khóa liên tiến trình và lưu metadata atomically trước dispatch, với kiểm thử crash/race. Việc chuẩn hóa origin, tên khóa và đường dẫn phải dùng cùng quy tắc ở mọi process; mutex/file lock kết hợp transaction chỉ là cơ chế thực thi, không được đổi phạm vi trên. Core sở hữu invariant; LocalStorage/Platform cung cấp cơ chế.

Account khác có thể đăng nhập và đọc những gì server cho phép, nhưng không được ghi khi slot origin đang unresolved. Recovery chỉ dùng original actor với quyền hiện hành; actor khác không được nhận quyền phục hồi thay thế. UI tiết lộ tối thiểu cần thiết để giải thích write bị khóa, không đưa dữ liệu riêng của draft actor trước vào workspace actor mới.

Giảm phạm vi fence là thay đổi protocol/concurrency cần review riêng. Không coi throughput thấp là lý do tự chia slot trong PR feature.

## 5. Trước dispatch

Thứ tự bắt buộc cho một write mới:

1. Chốt submitted snapshot và stable line identities; kiểm tra raw text, tham chiếu và validation nghiệp vụ phía client.
2. Kiểm tra active session, original actor của editor, capability/supported kind, deployment epoch, quyền và concurrency baseline còn phù hợp. Reauthenticate tại đây nếu cần, giữ nguyên draft.
3. Kiểm tra slot origin trống; tạo canonical intent, operation UUID/fingerprint/proof theo protocol chính xác. Không tự downgrade nếu capability thiếu.
4. Lấy khóa liên tiến trình, xác nhận lại slot và ghi bounded pending identity bằng transaction bền vững. Lỗi khóa/I/O/validation metadata làm write không được dispatch.
5. Chỉ sau durable commit mới gửi mutation **một lần**. Command/toolbar/keyboard đều đi qua cùng use case, tránh double-submit từ hai entry points.

Crash sau lưu pending nhưng trước khi thấy response vẫn cần xử lý thận trọng. Khi process khởi động lại, một cờ “định gửi” không tự chứng minh request chưa tới server. Không xóa pending chỉ vì local timestamp cũ hoặc không thấy log gửi. Chỉ xử lý một trường hợp pre-dispatch chắc chắn theo chứng cứ và protocol đã kiểm thử; mọi khoảng không chắc chắn giữ fence.

Mặc định cookie và bearer ở RAM. Refresh trước send có single-flight và session generation fencing. Một 401 của mutation đã dispatch không được chuyển thành refresh rồi replay; người dùng vẫn được giữ draft và đi vào phục hồi phù hợp.

## 6. Sau dispatch: phân loại bằng chứng

| Kết quả quan sát | Client được làm | Client không được làm |
| --- | --- | --- |
| Thành công trực tiếp, envelope/identity/result hợp lệ | Áp dụng kết quả đúng submitted intent; settle đúng pending record atomically; cập nhật ServerDraft/version tương ứng | Xóa một pending khác đã thay đổi hoặc áp response vào editor actor mới. |
| Recovery `COMMITTED` khớp toàn bộ identity | Nhận result ID/result theo protocol; settle đúng record và load trạng thái server được phép đọc | Gửi lại mutation để “lấy response đẹp hơn”. |
| Certified `NOT_EXECUTED` khớp chính xác | Xác thực lại certificate/identity; lấy fresh authorized baseline; cho người dùng xác nhận trước khi kết thúc pending và tạo intent mới | Replay payload cũ hoặc thay operation ID âm thầm. |
| Timeout, disconnect, cancellation sau dispatch, response không đọc được | Giữ PendingUnknown; có thể check status/resolution khi kết nối/authorization hợp lệ | Tự retry bằng key cũ hoặc key mới. |
| 401/403, 404/missing/not observed, bare 409, 5xx, expired/unavailable | Giữ fence nếu chưa có terminal hợp lệ cho exact identity; giải thích giới hạn bằng chứng | Coi lỗi HTTP, row không thấy, journal không có hoặc hết hạn là rollback. |
| Epoch/actor/protocol/fingerprint/target khác | Từ chối settle; giữ metadata cũ và hướng dẫn kiểm tra origin/session | Gắn pending cũ vào deployment mới hoặc rewrite identity cho khớp response. |

Các response lỗi khác chỉ được settle khi protocol hiện hành có bằng chứng terminal rõ ràng, được validator kiểm tra cho exact identity. Không tổng quát rằng “4xx nghĩa là chưa ghi”. Network retry handlers, command retry và refresh handlers đều phải tuân thủ cùng nguyên tắc.

Normal success nhưng local clear/save thất bại cũng phải giữ khả năng recovery; không gửi lại vì giao diện chưa cập nhật. Khi người dùng tiếp tục sửa draft trong lúc chờ response, chỉ baseline của submitted snapshot được cập nhật; không ghi đè phần nhập mới bằng response cũ.

## 7. Kiểm tra kết quả chưa biết

Recovery read cần canonical origin, original actor, epoch, protocol, operation ID, kind, target và fingerprint/proof đã lưu. Server kiểm tra quyền hiện tại; actor bị khóa/thu hồi quyền không có bypass ở client. UI cung cấp hành động kiểm tra rõ ràng, kết quả đọc và lý do còn chờ; không hiện nút “Thử gửi lại” cho PendingUnknown.

`COMMITTED` chỉ settle sau kiểm tra identity/version/state và result phù hợp với kind. Một kết quả readback legacy là quan sát trạng thái hiện tại theo protocol cũ; không tự đổi nghĩa thành certificate mới. Pending đã tạo theo `readback` phải giữ protocol đó sau upgrade.

Certified `NOT_EXECUTED` không sinh từ phỏng đoán client. Backend có quy trình operator riêng; app chỉ đọc/xác thực certificate và tải dữ liệu hiện hành được phép đọc. Với Catalog conflict, cần terminal exact `Catalog.ConcurrencyConflict` và current readable rowversion theo protocol. Bare 409 không đủ. Không sao chép runbook operator thành chức năng SQL trong desktop.

Trước khi người dùng chấp nhận kết thúc pending, kiểm tra lại record/certificate không đổi và fresh baseline vẫn đọc được. Mất mạng, đổi certificate, pending bị thay, quyền bị từ chối hoặc không lấy được baseline đều giữ fence. Intent tiếp theo có UUID mới, dựa trên dữ liệu vừa xem và một thao tác chủ động của người dùng.

WEB6 cung cấp context/receipt/eligibility read-only và default-off ở baseline. Eligibility không là quyền resend; client không bật backend flag, không gọi mutation từ eligibility response và không suy ra hỗ trợ replay tự động. [WEB6 corpus](https://github.com/chung6a8m/MyDmsVn-Vps/blob/4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125/docs/contracts/web6-resend-eligibility-v1/README.md) mô tả đúng ranh giới này.

## 8. Reconnect và concurrency

Khi kết nối trở lại: xác thực phiên → kiểm tra capability/epoch → giải quyết pending nếu có → tải baseline/version và quyền hiện tại → để người dùng review local edits → chỉ gửi khi họ chủ động chọn. Không có background queue tự post/import/catalog mutation.

Rowversion là opaque token, không phải timestamp để so lớn/nhỏ. Giữ baseline gốc của edit. Khi server đổi dữ liệu, hiển thị conflict và nội dung cần review; không lấy rowversion mới rồi ghép vào payload cũ để ghi đè. Security revisions và catalog digest cũng là điều kiện concurrency, không được tự “sửa cho hợp lệ”.

Lookup cache chỉ giúp nhập liệu; item từng active hoặc từng đọc được không bảo đảm quyền và trạng thái lúc ghi. Reconnect không tự thay product/customer/warehouse của dòng người dùng đã chọn. Inventory và amount preview được đánh dấu thời điểm/nguồn; không coi cache là số liệu server hiện hành.

## 9. Lỗi lưu trữ, shutdown và upgrade

| Sự cố | Yêu cầu hành vi |
| --- | --- |
| Disk full hoặc transaction pending không commit | Không dispatch; giữ editor trong RAM nếu có thể và hiển thị chưa lưu. |
| Draft autosave thất bại | Không báo “đã lưu”; giữ dirty state, cho xử lý lỗi và cảnh báo trước khi đóng mất nội dung. |
| Pending metadata hỏng/không đọc được | Fail closed cho write tại origin liên quan; giữ bản dữ liệu chẩn đoán, không tạo store rỗng để mở khóa. |
| Local schema mới hơn ứng dụng | Không downgrade/rewrite; giữ store và báo version không tương thích. |
| Migration bị ngắt | Có cơ chế atomic/recoverable đã kiểm thử; không xóa pending hoặc draft để khởi động thành công. |
| App tắt/hủy request đang gửi | Lưu trạng thái còn bảo toàn được; lần mở sau bắt đầu bằng recovery, không replay. |
| Layout hỏng | Reset layout riêng, không ảnh hưởng draft/journal/session policy. |

Draft/pending đặt ngoài install directory. AD-07A cần chứng minh update đọc protocol/schema cũ, giữ phạm vi fence và không mất dữ liệu; chưa chứng minh thì không activate bản mới khi còn unresolved write. Không coi một backup SQLite chứa draft/pending là backup credential được mã hóa.

## 10. Chứng cứ bắt buộc theo increment

AD-02B phải có kiểm thử có ý nghĩa cho crash trước/sau durable persist/dispatch/ACK/settle; hai process tranh một slot; account/profile switch; timeout/cancel/401/404/409/5xx; epoch/certificate mismatch; corruption/disk-full; restore không double-submit; upgrade pending protocol cũ. Dùng fault injection có kiểm soát, không thử làm hỏng dữ liệu thật.

AD-03A và AD-04B nối lại các invariant vào Catalog và Sales thật; AD-05A lặp lại theo GoodsReceipt contract; AD-08 kiểm tra Security secret exclusion và typed kinds. Test state machine/headless không thay evidence real HTTPS + SQL hoặc native storage/keyring. [Test policy](../testing/test-policy.md) và [roadmap](../roadmap/implementation-roadmap.md) quy định gate, không kế thừa acceptance backend.
