# Tổng quan kiến trúc

## 1. Phạm vi và mức độ hoàn thành

Tài liệu này mô tả kiến trúc đích của **MyDmsVn.AvaloniaDesktop**, đã được Owner chấp thuận trong [OWN-AD-01](../decisions/OWN-AD-01.md). Đợt bootstrap hiện tại chỉ tạo tài liệu và cấu hình Git/toolchain; chưa có ứng dụng, solution, project hay chứng cứ chạy native. Mọi increment bắt đầu ở `NOT_STARTED`; [roadmap](../roadmap/README.md) là nơi duy nhất quản lý trạng thái.

Ứng dụng là desktop client Windows/Linux/macOS cho backend MyDmsVn-Vps. Backend được khóa tại commit `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`, quan sát ngày 2026-12-01. Nguồn backend và corpus là bằng chứng về hợp đồng nguồn, chưa chứng minh một deployment thực tế đang bật cùng capability hoặc chạy đúng cấu hình. Xem [hợp đồng tích hợp](../contracts/backend-integration.md) và [backend-contract.lock.json](../../backend-contract.lock.json).

Phạm vi sản phẩm đã duyệt: đăng nhập, danh mục, chứng từ bán hàng/nhập hàng, tồn kho, in/xuất, draft bền vững, phục hồi kết quả ghi và quản trị Security theo giai đoạn. Offline cho phép tiếp tục nhập và lưu draft cục bộ; ghi sổ, tồn kho và tính giá vốn vẫn do server quyết định.

## 2. Năm project và hướng phụ thuộc

Đây là tên project **dự kiến**, chưa phải đường dẫn source đã tồn tại:

| Project | Sở hữu | Ràng buộc phụ thuộc |
| --- | --- | --- |
| `MyDmsVn.AvaloniaDesktop` | Views, ViewModels, feature folders, theme, workspace/docking, composition root | Tham chiếu Core; composition khởi tạo các adapter Api/LocalStorage/Platform. ViewModel gọi port/use case của Core. |
| `MyDmsVn.Client.Core` | Use cases, editor state, validation, draft/pending state machine, các port và kiểu dữ liệu nghiệp vụ phía client | Không tham chiếu Avalonia, HTTP, SQLite, OS API hoặc assembly server. |
| `MyDmsVn.Client.Api` | Typed HTTP, System.Text.Json codec, session, canonical intent/fingerprint, capability và recovery protocol | Tham chiếu Core; nhận port secret storage/config từ composition; không thao tác UI hay database cục bộ trực tiếp. |
| `MyDmsVn.Client.LocalStorage` | SQLite, migrations cục bộ, draft repository, pending metadata và phối hợp khóa liên tiến trình | Tham chiếu Core; nhận đường dẫn/quyền truy cập qua port; không gửi HTTP. |
| `MyDmsVn.Client.Platform` | OS keyring, file paths, mở PDF/in theo OS, adapter nền tảng | Tham chiếu Core; không chứa quy tắc ghi sổ hay DTO HTTP. |

Core định nghĩa port; adapter thực thi port. Chỉ composition root biết adapter cụ thể. Không tạo phụ thuộc vòng Api ↔ LocalStorage hoặc đưa service locator vào ViewModel. Không bắt ViewModel gọi `HttpClient`, SQL hay API hệ điều hành để hoàn tất một nghiệp vụ.

Ranh giới xử lý một intent ghi là: ViewModel chốt snapshot nhập liệu → use case Core kiểm tra điều kiện → Api tạo biểu diễn canonical theo contract → LocalStorage đặt pending bền vững → Api gửi một lần → Core áp dụng kết quả hoặc chuyển sang recovery. Core điều phối bằng port, không tự serialize JSON hay mở transaction SQLite.

## 3. Tổ chức feature và tái sử dụng

Các nhóm feature dự kiến trong UI gồm Session, Workspace, Catalog, Sales, GoodsReceipts, Inventory, Recovery, Printing và Security. Mỗi nhóm có View/ViewModel, trạng thái và command riêng; không gom toàn bộ ứng dụng vào một ViewModel hoặc một service tổng quát. Chia sẻ editor/lookup primitives khi semantics giống nhau; không ép Sales và GoodsReceipt dùng chung DTO hoặc một transaction editor có hàng loạt cờ điều kiện.

Tái sử dụng được ưu tiên theo thứ tự:

1. Hợp đồng HTTP, corpus, numeric/canonical fingerprint vectors và các trường hợp lỗi từ backend đã pin.
2. Quy tắc thuần, state transitions và ý tưởng kiểm thử có nguồn gốc rõ ràng; port sang .NET 10 sau khi kiểm tra assumptions.
3. UI patterns phù hợp sau spike; triển khai Avalonia native, giữ logic độc lập với control cụ thể.

`Desktop.Application` và `Infrastructure.Http` của dòng desktop hiện có dựa trên `net48`, Json.NET và pending store Windows DPAPI/ACL. Chúng không phải public portable SDK có thể reference nguyên khối. Không tham chiếu assembly Server, không phụ thuộc sibling checkout và không kết nối SQL Server từ desktop. Khi chuyển logic, ghi provenance và kiểm thử đối chiếu; không kế thừa AGENTS, acceptance hay số lượng test của dự án nguồn.

## 4. Workspace có vòng đời rõ ràng

Tabs và Dock được đưa vào AD-01A/AD-01B, trước màn hình nghiệp vụ. Shell quản lý navigation, mở/đóng/activate document; mỗi document có ViewModel và cancellation scope riêng. Service phiên có vòng đời theo session; editor không trở thành singleton. Đóng tab giải phóng subscription, timer, lookup/read request và tài nguyên UI.

Khóa document gồm loại màn hình + local draft ID hoặc server entity ID + actor/profile phù hợp. Khi người dùng mở lại cùng document, kích hoạt tab đang mở thay vì tạo editor thứ hai có thể ghi đồng thời. Nhiều document vẫn có draft độc lập, nhưng mọi write đi qua cùng durable fence theo [quy tắc recovery](offline-and-recovery.md).

Persist layout chỉ lưu cấu hình bố trí, kích thước, trạng thái cửa sổ và định danh document có thể mở lại. Layout tách khỏi draft, pending journal, token và use case. Restore layout không phát command ghi, không tạo operation ID và không đánh dấu draft đã đồng bộ. Layout hỏng được phép reset riêng; draft và pending còn nguyên.

Sau khởi động, chỉ mở lại editor khi actor/profile và quyền truy cập phù hợp. Chuyển tài khoản làm mất hiệu lực session generation cũ; kết quả đọc đến trễ không được ghi vào document của actor mới. Hủy request ghi đã dispatch chỉ hủy việc chờ phía client; kết quả có thể vẫn cần recovery.

## 5. Editor, số liệu và trách nhiệm nghiệp vụ

Editor giữ raw text, caret, selection, trạng thái IME và lỗi tạm thời. Việc gõ `-`, dấu phân cách, ô trống hoặc số chưa hoàn chỉnh không buộc serialize hay đổi thành số 0. Chuyển raw text thành giá trị có kiểu ở boundary validation/submit; culture hiển thị độc lập với invariant wire codec.

Mỗi submit có snapshot bất biến với identity dòng và giá trị gửi. Lỗi server phải ánh xạ về snapshot đó, không áp vào chỉ số dòng hiện tại nếu người dùng đã sắp xếp, thêm hoặc sửa dòng. Sales cho phép trùng sản phẩm qua line ID độc lập và có semantics `Gift`; GoodsReceipt cấm trùng sản phẩm. Chỉ tái sử dụng phần UI phù hợp với khác biệt này.

Server sở hữu quyền, kiểm tra concurrency, tồn kho, moving-average, giá vốn và trạng thái posted. Tổng tiền hoặc tồn kho dự kiến phía client phải có nhãn xem trước. Không tự sửa giá vốn, tự cấp quyền, hoặc ghi sổ offline. Tiền và số lượng sử dụng decimal theo field contract; không ngầm coi mọi giá trị là số nguyên VND hay quy đổi sang đơn vị tiền nhỏ nhất.

## 6. Phiên, profile và biên tin cậy

Profile là cấu hình cục bộ cho một canonical HTTPS origin và tên dễ nhận biết. Hợp đồng được kiểm tra chưa có tenant/org/`DeploymentId` selector; không thêm các trường này vào login hay request. `deploymentEpoch` là identity do server cung cấp cho operation, không phải tên profile do người dùng đặt.

Một session sở hữu HttpClient/handler/CookieContainer riêng, sống đủ dài và chỉ dùng với origin đó. Bearer token ở RAM. Refresh single-flight được ràng buộc session generation để logout/đổi actor không bị một refresh cũ hồi sinh. Không chia sẻ cookie pool qua tài khoản, profile hoặc origin.

UI có thể ẩn/khóa chức năng theo capability và permission hiện tại để giải thích khả năng sử dụng; server vẫn là cơ quan kiểm tra quyền cuối cùng. Capability thiếu hoặc không biết nghĩa làm write bị khóa, không dẫn tới một request legacy suy đoán. Tài liệu [backend integration](../contracts/backend-integration.md) quy định handshake và codec.

## 7. Dữ liệu cục bộ và phục hồi

Ba khái niệm độc lập là `LocalDraft`, `ServerDraft` và `PendingUnknown`. Autosave cục bộ không phải server save. Tồn tại ServerDraft không chứng minh lần update/post gần nhất chưa thực hiện. Một pending phải giữ nguyên identity qua restart, nâng cấp và thay đổi tài khoản.

Fence hiện hành có đúng một slot cho **mỗi OS owner + canonical HTTPS origin**, dùng chung giữa mọi business account, profile trỏ cùng origin và mọi tiến trình. Chỉ tách phạm vi nhỏ hơn sau một thay đổi thiết kế được review riêng. Phân vùng draft theo actor/profile không thay đổi phạm vi fence này.

SQLite draft mặc định không được mã hóa. ACL/OS user scope không tương đương mã hóa theo business account. Pending journal chỉ chứa metadata identity có giới hạn, không chứa body, mật khẩu, cookie, bearer hay dữ liệu cá nhân. Xem [offline và recovery](offline-and-recovery.md) cho state machine, lỗi lưu trữ và giới hạn replay.

## 8. Giai đoạn đưa kiến trúc vào chạy

| Giai đoạn | Kiến trúc cần chứng minh |
| --- | --- |
| AD-00A → AD-00B | Khóa toolchain/corpus; thử grid, lookup, nhập tiếng Việt, keyboard, docking và license. ProDataGrid chỉ là ứng viên đến khi spike đạt. |
| AD-01A → AD-01B | Năm project, DI/lifecycle, shell/workspace, restore layout an toàn; smoke package và matrix ba OS bắt đầu sớm. |
| AD-02A → AD-02B | Session/API reads; sau đó draft bền vững, durable fence, recovery và lỗi lưu trữ trước write nghiệp vụ. |
| AD-03A → AD-05B | Product; Customer/Warehouse/Employee; Sales draft/post; GoodsReceipt; Inventory theo đúng dependencies roadmap. |
| AD-06, AD-07A, AD-07B | In/xuất, packaging/upgrade; tập hợp qualification từng OS trên binary thực tế. |
| AD-08, AD-09 | Security Administration theo dependency; cải thiện hiệu năng sau đo đạc. |

Lộ trình đầy đủ và điều kiện hoàn thành ở [implementation roadmap](../roadmap/implementation-roadmap.md); bước tiếp theo là [AD-00A/AD-00B](../superpowers/plans/2026-12-01-ad-00-foundation.md), không triển khai toàn bộ kiến trúc trong bootstrap.

## 9. Chứng cứ và quy trình

Unit/contract, headless UI, real HTTPS + SQL, và native package là các lớp chứng cứ khác nhau. Headless pass không chứng minh IME, clipboard, in hoặc OS keyring native. Chỉ công bố hỗ trợ một OS sau kiểm tra package thực tế theo [test policy](../testing/test-policy.md).

A là vòng lặp phát triển/review/CI và binary artifacts theo phạm vi công việc. B là thử nghiệm theo yêu cầu, không là gate laptop thường trực. C/D dùng sản phẩm và hướng dẫn bàn giao/vận hành; không đòi người thứ hai chỉ vì có nhiều nhãn vai trò. Xem [Codex workflow](../development/codex-workflow.md).

Kiến trúc không tự cấp phép mua control, bật feature backend, triển khai production, thêm telemetry hoặc sử dụng secret. Các dependency/phát hành cần quyết định riêng được ghi trong [technology stack](technology-stack.md) và Owner decisions.
