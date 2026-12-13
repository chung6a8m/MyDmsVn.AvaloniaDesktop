# Chính sách kiểm thử

## Phạm vi và trạng thái hiện tại

AD-00A dùng tooling và project contract test độc lập. [Roadmap](../roadmap/README.md) ghi trạng thái hiện tại. Workflow tài liệu, contract tests và kiểm chứng runtime có phạm vi riêng.

Áp dụng chính sách này khi Codex triển khai từng increment. Chọn kiểm thử theo rủi ro và hành vi thay đổi; không tạo test chỉ để đạt một số lượng, không dùng tổng test của backend làm chỉ tiêu cho desktop. Sửa tài liệu thuần túy dùng kiểm tra tài liệu phù hợp.

Quy trình A là phát triển, review, CI và binary artifacts thường xuyên. B là chạy thử theo yêu cầu cụ thể; chưa có yêu cầu thì ghi `NOT_REQUESTED`. C/D sử dụng sản phẩm và hướng dẫn bàn giao. Native checks có thể thuộc A; không tự biến mọi PR thành buổi thử laptop B hoặc yêu cầu một người thứ hai.

Các scenario và increment sở hữu nằm trong [ma trận nghiệm thu](acceptance-matrix.md). Quy tắc artifact nằm trong [build và release](../development/build-and-release.md).

## Các lớp bằng chứng

| Mã | Lớp kiểm thử | Chứng minh được | Giới hạn |
| --- | --- | --- | --- |
| D | Tài liệu và cấu hình repository | Link, metadata, encoding, pin và các quy tắc mà validator thực sự kiểm tra | Không chạy ứng dụng |
| U | Unit | State machine, tính toán UI, parser, use case với port giả lập | Không chứng minh HTTP, SQLite thực hoặc native UI |
| C | Contract | Wire bytes, header, canonicalization, error/recovery mapping từ corpus được pin | Không chứng minh backend đang triển khai đúng corpus |
| H | Avalonia headless | Binding, command, edit state, tương tác điều khiển trong môi trường mô phỏng | Không chứng minh native IME, accessibility, driver in hoặc compositor |
| S | Storage integration | SQLite thật, transaction, migration, file/process fence và lỗi persistence | Không chứng minh API/backend hoặc keyring trên OS khác |
| I | HTTPS + SQL integration | Client gọi backend thật; harness phía server kiểm chứng tác động database và recovery | Không cấp desktop quyền truy cập SQL trực tiếp |
| N | Native UI | Hành vi trên OS, desktop session, IME và thiết bị đã ghi nhận | Không suy rộng sang OS, compositor hoặc phần cứng chưa chạy |
| P | Package/upgrade | Artifact cụ thể cài/chạy/nâng cấp trên môi trường cụ thể | Publish thành công chưa chứng minh cài hoặc chạy thành công |

Một scenario có thể cần nhiều lớp. Log headless không thay thế ô N; kết quả compile không thay thế ô P. Máy ảo, display ảo và máy vật lý phải được ghi đúng loại, không đổi tên thành bằng chứng phần cứng thật.

## LaptopWinX64 và phạm vi evidence

[OWN-AD-03](../decisions/OWN-AD-03.md) quy định local Release publication dùng Windows x64 framework-dependent; [hướng dẫn](../development/laptop-release.md) có command và record cần lưu. Các lớp U/C/H/S/I vẫn theo impact của thay đổi, không hạ mức kiểm thử do đổi profile. Package/native evidence ghi thêm `publishProfile`, deployment mode và required/actual runtime.

`LOCAL VERIFIED` có nghĩa command/scenario đã thực thi trên laptop tại tested SHA; không áp nhãn này cho Python fixture tests hoặc cross-publish. CI Default, self-contained, candidate/upgrade và OS khác có kết quả riêng. Smoke mở/đóng không chứng minh workflow nghiệp vụ hoặc qualification tương tác. Chưa chạy là `NOT_RUN`, disk chưa đo là `NOT_MEASURED`; B vẫn `NOT_REQUESTED` khi chưa có yêu cầu trial.

## LaptopNative và native SQL trong A

[OWN-AD-04](../decisions/OWN-AD-04.md), [spec](../development/laptop-native.md) và [AD-DEV-01 acceptance](ad-dev-01-acceptance.md) quy định runner laptop không gọi Docker/Compose/WSL/Testcontainers hoặc fallback. Kiểm guard thực bằng `pwsh -NoProfile -File tests/tooling/laptop_workflow_contract.ps1` trên Windows. Kiểm routing và receipt bằng suite Python tooling. Chọn prerequisite theo task: unit/build/harness SQL-free không cần database; live test cần explicit native instance, fixture/schema/actors/TLS và provider đã triển khai.

Evidence phải tách Client source, Backend product source và tools SHA; profile chỉ bắt buộc cho publication tương ứng. Ghi effective MSBuild/import proof và artifact hashes, engine/schema/principal roles đã lọc khi có SQL. Negative command-routing tests phải kiểm side effects thật qua adapter; grep source hoặc nhãn provenance không đủ. No-container claim giới hạn vào lệnh/runner đã quan sát.

Dev bền vững, synthetic integration và B trial dùng database riêng. Native seed/reset/fault/race không được chạm Dev/B; Start/Stop/Resume giữ database/draft/pending và chỉ dừng Host sở hữu. Missing native support/certificate/SQL là BLOCKED/NOT_RUN cho gate tương ứng. CI SQL2022 hoặc static mock không thay qualification SQL2017 trên laptop; B vẫn NOT_REQUESTED. Kiểm chứng incremental theo impact, không replay lịch sử AD-11 chỉ vì đổi docs/tooling.

## Toolchain và tổ chức test tương lai

.NET target là `net10.0`; SDK hiện hành là `10.0.405` theo `global.json`. Chọn xUnit v3; `Avalonia.Headless.XUnit` `12.2.0` phụ thuộc `xunit.v3.extensibility.core >= 3.2.2`. AD-00A phải pin phiên bản xUnit v3/runner tương thích và chứng minh discovery trước khi có gate .NET; không sao chép cấu hình xUnit v2 cũ. Xem [metadata package chính thức](https://www.nuget.org/packages/Avalonia.Headless.XUnit/12.2.0).

AD-00A dùng native xUnit v3 runner theo kế hoạch chi tiết. Các project tiếp theo chọn rõ native xUnit runner, VSTest hoặc Microsoft.Testing.Platform, rồi lưu lệnh và định dạng report tương ứng. Không đổi runner âm thầm rồi dùng lại parser đếm test của runner cũ. AD-01A bổ sung headless fixture đúng Avalonia 12, khởi tạo application và UI dispatcher theo runner đã chọn.

Các đường dẫn sau là đề xuất tương lai, chưa phải project hiện có:

| Thành phần | Test project dự kiến | Trọng tâm |
| --- | --- | --- |
| Client.Core | `tests/MyDmsVn.Client.Core.Tests/` | Use case, edit state, transition và port; không tham chiếu Avalonia/HTTP/SQLite |
| Client.Api | `tests/MyDmsVn.Client.Api.Tests/` | Contract, session generation, HttpMessageHandler kiểm soát được |
| Client.LocalStorage | `tests/MyDmsVn.Client.LocalStorage.Tests/` | SQLite thật trong thư mục tạm, transaction, migration, lỗi đĩa |
| AvaloniaDesktop | `tests/MyDmsVn.AvaloniaDesktop.HeadlessTests/` | Views/ViewModels, grid, lookup và document workspace |
| Integration | `tests/MyDmsVn.Client.IntegrationTests/` | HTTPS thật, fault harness và kiểm chứng SQL qua hạ tầng test backend |
| Platform/package | `tests/MyDmsVn.Client.NativeTests/` | Adapter OS và automation phù hợp; kèm checklist cho phần không tự động hóa được |

Không thêm đầy đủ các project chỉ để khớp bảng. Tạo khi increment có hành vi cần kiểm thử. Test setup phải cô lập dữ liệu, origin và thư mục tạm; không dùng secrets hay database sản xuất.

## Unit và contract: các bất biến phải giữ

- Kiểm thử chuyển trạng thái `LocalDraft`, `ServerDraft`, `PendingUnknown` và hành vi được phép ở từng trạng thái; không dùng một cờ `IsSaved` cho cả ba.
- Giữ raw text, caret và giá trị nhập trung gian: rỗng, dấu phân cách đang gõ, âm hoặc phân số theo field. Parse/format theo culture UI; serializer chỉ tạo wire hợp lệ khi gửi.
- Dùng vector biên cho decimal quantity/money dạng chuỗi invariant theo từng field; Int64 ID/count dạng chuỗi hiện hành; Int32 ID và Security revision dạng số. Không cấu hình toàn cục `WriteAsString`.
- Date là `yyyy-MM-dd`; UTC instant và token audit phải giữ precision của contract. Rowversion là opaque base64 của 8 byte: không tăng số, làm tròn hoặc tự dựng lại.
- Kiểm thử Sales `qty`/`unitPrice`, line identity độc lập, duplicate product và Gift; GoodsReceipt `quantity`/`unitCost` với duplicate product bị cấm. Không ép chung DTO gây mất khác biệt.
- Đọc Sales keyset và Goods/Inventory offset đúng API của từng feature; response trang cũ không được ghi đè query mới.
- Map lỗi validation về submitted snapshot bằng identity ổn định. Nếu người dùng đã sửa hoặc sắp xếp dòng sau dispatch, không tô nhầm lỗi lên dòng mới.
- Header, empty body refresh/logout, cookie, `Origin`, `X-Requested-With`, capability và supportedKinds của MasterWriteV1 phải có assertion trực tiếp; mock chỉ trả 200 không đủ.
- Chứng minh single-flight refresh và session-generation fence: response/refresh của session cũ không được cập nhật session mới; logout/login khác actor không nhận cookie hay dữ liệu cũ.
- Phân biệt chưa dispatch cần reauth với write đã dispatch trả 401. Trường hợp đầu giữ draft; trường hợp sau không tự refresh rồi replay write.

Nguồn contract là `backend-contract.lock.json` và frozen corpus được duyệt trong AD-00A. Dùng commit SHA và hash file, không lấy `main` làm oracle biến động. OpenAPI Development-only là đầu vào đối chiếu, không phải public portable SDK; không import assembly Server/net48 hoặc đòi sibling checkout.

## Headless: hành vi UI cần assertion

Test kết quả người dùng quan sát được: row/cell đang edit, text/caret được giữ, command có thể chạy, focus logic, validation và trạng thái lưu. Không chỉ chụp ảnh cây control rồi cho PASS.

Với grid/lookup, điều khiển thứ tự completion: query A chậm trả sau query B; đóng tab khi request còn chạy; đổi actor; đổi dòng đang edit. Kết quả cũ phải bị bỏ qua. Cancellation là tối ưu tài nguyên, kiểm tra generation/query identity mới là hàng rào tính đúng.

Kiểm tra Enter/Tab/Shift+Tab/Escape, commit/cancel edit, popup lookup, paste nhiều ô theo khả năng component, selection/scroll sau virtualization. Với dock, kiểm tra chuyển tab, đóng/hủy đóng, restore layout, dispose subscription và không đăng ký command hai lần.

Thao tác text mô phỏng không tái tạo đầy đủ composition của bộ gõ tiếng Việt. Ghi phần headless kiểm tra được và giữ scenario native riêng cho IME, caret trong composition, focus khi popup/dock thay đổi và scaling nhiều màn hình.

## Durable draft và recovery: fault injection bắt buộc theo rủi ro

Đặt điểm fault có kiểm soát trong harness/test adapter, không thêm endpoint thử lỗi vào production. Mỗi case cần bằng chứng request đã dispatch hay chưa, metadata trên đĩa và trạng thái khi mở lại ứng dụng.

| Điểm lỗi | Assertion tối thiểu |
| --- | --- |
| Persist identity metadata thất bại trước dispatch | Không gửi HTTP write; draft còn; UI cho biết chưa gửi |
| Kill sau commit metadata, trước/ở ranh giới dispatch | Mở lại vẫn nhận diện intent và fence; không suy ra chắc chắn đã/chưa thực thi chỉ từ việc thiếu response |
| Server commit, response mất; process chết trước khi settle | Giữ `PendingUnknown`, truy vấn recovery theo exact identity; không phát write lần hai |
| Timeout, cancel, 401, disconnect hoặc 5xx sau dispatch | Không auto resend trong handler, resilience policy, UI retry hay restart |
| Đĩa đầy, SQLite hỏng, keyring không dùng được | Fail closed với dispatch cần persistence; không xóa unresolved metadata để mở khóa |
| Process khác hoặc actor khác cùng OS owner + canonical HTTPS origin | Giữ one-slot write fence trên phạm vi hiện hành; process thứ hai không vượt fence |
| Hai origin độc lập hoặc generation cũ | Không trộn identity/cookie; chỉ mở phạm vi khác khi canonicalization và storage isolation đúng |
| Upgrade/migration gặp lỗi | Giữ bản gốc và trạng thái pending; chặn đường ghi không đọc được protocol cũ |

Pending journal chỉ chứa bounded identity metadata, không chứa password, token, cookie hoặc request body. Draft content ở kho riêng theo actor/profile; test dùng raw text thực tế. OS-user scope không phải mã hóa tách business account; SQLite không mặc định mã hóa. Kiểm tra ACL/keyring adapter trên OS tương ứng và mô tả giới hạn khi không có keyring.

Exact identity gồm deploymentEpoch, actorUserId, protocol, operationId và fingerprint theo contract. Không dùng profile display name thay deployment identity. Không tự thêm tenant/org/DeploymentId selector vào contract chưa có.

`COMMITTED` chỉ settle identity khớp. Exact certified `NOT_EXECUTED` mới cho phép lấy lại baseline có quyền hiện tại và để người dùng tạo ý định gửi mới. `404`, missing, `409`, `5xx`, expired hoặc recovery unavailable không chứng minh rollback. WEB6 read-only eligibility, mặc định tắt, không cấp quyền gửi lại.

Test giữ pending protocol readback cũ khi thêm master-write-v1, bao gồm các Catalog/Security kind được negotiate. Contract baseline có 12 Catalog và 12 typed Security kind; chỉ claim các kind đã triển khai và kiểm chứng. Không chấp nhận response có kind/protocol/actor/fingerprint khác; không tự downgrade vì server thiếu capability hoặc catalogConcurrency.

## HTTPS + SQL integration

Fixture phải ghi backend commit, package/artifact hash, cấu hình feature/capability, schema/migration, SQL version và synthetic seed identity. Gọi HTTPS có kiểm chứng certificate; không đưa `DangerousAcceptAnyServerCertificateValidator` vào mã production để làm test xanh.

Backend harness có thể đọc SQL để xác nhận số write thực tế, transaction và inventory/cost authoritative. Desktop chỉ dùng API. Không thêm SQL Server package/connection string vào client; không lấy assertion từ chính giá trị mà client vừa tự tính.

Các luồng có giá trị gồm: hai editor với rowversion cũ; quyền bị thu hồi sau read; logout giữa refresh; response sau đổi actor; commit nhưng mất response; recovery unavailable; post tạo tác động tồn kho/giá vốn đúng một lần. Seed riêng cho mỗi case, teardown có phạm vi, không dùng production endpoint.

Nếu integration chưa có backend artifact hoặc môi trường cần thiết, ghi `NOT_RUN`/`BLOCKED` cùng thiếu hụt cụ thể. Mock contract vẫn có thể PASS ở lớp C nhưng không nâng thành I.

## Native UI, in và platform

Chạy bộ gõ tiếng Việt thật với chuỗi có dấu, sửa giữa từ, selection, backspace, paste và composition chưa commit. Kiểm tra caret, Enter/Escape, focus popup, dock/tab, mở dialog, alt-tab, scaling và đổi màn hình. Ghi tên/version bộ gõ, layout bàn phím, OS build, scale, renderer và desktop session.

Avalonia hướng dẫn Appium cho Windows/macOS; không có cơ sở coi một stable Linux desktop Appium driver đã sẵn dùng. Linux có thể dùng automation phù hợp hoặc checklist native có ghi nhận thao tác; thiếu driver không cho phép bỏ scenario. Xem [hướng dẫn Appium](https://docs.avaloniaui.net/docs/testing/ui-testing-with-appium).

In cần phân biệt: PDF render đúng, mở bằng viewer OS, dialog/driver hoạt động và giấy thật đúng. Lưu tên printer/driver, A4/A5, portrait/landscape, margin, font tiếng Việt và kiểm tra page break. Không gắn PASS in vật lý cho PDF screenshot; chỉ ghi phần đã chạy.

Theo [hỗ trợ platform của Avalonia](https://docs.avaloniaui.net/docs/supported-platforms), X11 và native Wayland là đường chạy khác nhau. Ghi `X11`, `XWayland` hoặc `native Wayland`; X11 PASS không bao hàm Wayland. Hỗ trợ framework cũng không thay kết quả kiểm chứng ứng dụng này.

## Evidence đủ để review

Mỗi lần chạy có record gắn scenario ID, increment, thời điểm UTC và đúng source/artifact được chạy. Mẫu dưới đây là schema hướng dẫn tương lai, không phải kết quả đã có:

```text
scenario_ids: [G-AD-...]
client_commit: <full SHA>; dirty_tree: <no | diff artifact + hash>
backend_commit: <full SHA | not applicable>
client_artifact: <name + SHA256>; backend_artifact: <name + SHA256 | n/a>
sdk: <actual>; runner: <actual version>; command: <exact>
os_build: <actual>; rid: <actual>; desktop_session: <actual | n/a>
machine_kind: <physical | VM | CI headless>; input_or_printer: <actual | n/a>
discovered: <actual>; executed: <actual>; passed: <actual>; failed: <actual>
skipped: <actual>; skip_details: <test IDs + reported reason>
result: <PASS | FAIL | NOT_RUN | BLOCKED | SKIPPED>
attachments: <report/log/native checklist hashes or durable artifact links>
limits: <unrun scope and concrete remaining risk>
```

Ghi số liệu từ report thật theo semantics của runner; không tự ép `executed` bằng một công thức không đúng runner. Nếu selection được yêu cầu nhưng discovery bằng 0, lệnh không chạy test hoặc report không tạo được, gate thất bại. Không dùng exit code 0 riêng lẻ làm bằng chứng.

Chỉ ghi `SKIPPED` khi test thực sự được runner skip, kèm ID và lý do. Môi trường chưa chạy là `NOT_RUN`, yêu cầu B chưa phát sinh là `NOT_REQUESTED`. Required scenario bị skip vẫn chưa đạt; giải quyết thiếu hụt hoặc thu hẹp claim công khai, không đổi nhãn thành PASS.

Không ghi token/cookie/password/request body vào report. Thu thập correlation/operation identity tối thiểu và redaction phù hợp; screenshot dùng dữ liệu synthetic. Lưu evidence được viện dẫn đủ lâu theo chính sách artifact, không chỉ giữ đường dẫn máy cá nhân.

## Gate và cách đóng increment

1. Đọc scenario của increment, chọn các lớp cần cho thay đổi và chỉ rõ phần chưa triển khai.
2. Chạy focused tests; với fix có rủi ro, có regression test thể hiện hành vi lỗi và hành vi sửa. Không viết assertion phản chiếu từng dòng implementation.
3. Kiểm tra discovery, actual skips, failures và log; lưu bằng chứng đúng HEAD hoặc ghi rõ diff đã chạy.
4. Chạy thêm integration/native/package khi thay đổi chạm ranh giới đó; không mở rộng vô hạn khi rủi ro đã được kiểm chứng đủ.
5. Review dependency, secret handling, recovery và license theo phạm vi; một người có thể thực hiện nhiều vai trò, không tự đặt gate hai người.
6. Cập nhật roadmap bằng kết quả thực. Native scenario chưa chạy phải còn hiển thị; AD-07B chỉ tổng hợp evidence, không tạo PASS thay môi trường chưa có.

Thay commit sau lần chạy cần đánh giá phần bị ảnh hưởng và chạy lại gate tương ứng. Không dùng evidence từ source khác mà không giải thích phạm vi còn hợp lệ. Performance chỉ có kết luận khi có đo, cấu hình máy, workload và baseline; không mặc định một mức ms, FPS hoặc RAM là đã đạt.

## Nguồn và phạm vi đối chiếu

- [Backend baseline được pin](https://github.com/chung6a8m/MyDmsVn-Vps/tree/69a50c73468fc4536fc203503412c89548d4a14b): nguồn contract, không phải acceptance của desktop.
- [NativeRouteContract tại baseline](https://github.com/chung6a8m/MyDmsVn-Vps/blob/69a50c73468fc4536fc203503412c89548d4a14b/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs): đối chiếu method/path với corpus frozen.
- [Master-write recovery tại baseline](https://github.com/chung6a8m/MyDmsVn-Vps/blob/69a50c73468fc4536fc203503412c89548d4a14b/docs/runbooks/master-write-recovery.md): đối chiếu semantics; không kế thừa quy trình vận hành backend.
- [Microsoft.Data.Sqlite và encryption](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/encryption): không giả định SQLite draft được mã hóa mặc định.
