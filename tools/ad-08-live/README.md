# AD-08 — Probe Security qua HTTPS và SQL

> Laptop Dev A: theo [LaptopNative](../../docs/development/laptop-native.md), dùng native SQL fixture/provider ở exact source/tools SHA; không gọi Docker/Compose/WSL/Testcontainers hoặc CI-only bootstrap. Provider VPS-DEV-01 đã có. Pin hiện hành có Windows Native audit. Xem [phạm vi kiểm chứng LaptopNative](../../docs/evidence/ad-dev-01/pin-parity.md). Router hiện chỉ điều phối smoke SalesDraft với fixture schema13-live mới. Lệnh build/run probe bên dưới không phải publication.

Các ví dụ oracle dưới dùng `sqlcmd` ODBC với `-N`, endpoint/database/login lấy từ fixture receipt đã xác minh; đọc [quy tắc SQL TLS](../../docs/development/laptop-native.md#4-sql-native-và-vòng-đời-dữ-liệu), không thêm `-C` hoặc truyền mật khẩu trên command line.

Dùng Host Kestrel Development đúng [backend pin](../../backend-contract.lock.json) với chứng thư đáng tin cậy trên HTTPS localhost và SQL schema18 hoặc schema23 tổng hợp riêng tùy ca. Theo [hướng dẫn chuẩn bị fixture schema18](../ad-03a-live/README.md#chuẩn-bị-fixture-từ-backend-pin). Bật Desktop API, WEB5, master-write-v1 bắt buộc và catalog-rowversion-v1, giữ WEB6 tắt. Host cần HMAC key riêng của fixture để công bố đủ 12 kind Security. Đặt permission cache ở chế độ disabled cho ca thu hồi quyền dưới cùng session. Chạy Host bằng SQL runtime principal hạn chế. Dùng SQL oracle principal riêng chỉ đọc.

| Biến | Giá trị |
| --- | --- |
| AD08_LIVE_FIXTURE | isolated-development-sql |
| AD08_LIVE_ORIGIN | HTTPS localhost với cổng riêng |
| AD08_LIVE_TAG | AD08- và đúng 10 ký tự hex viết hoa mới |
| AD08_LIVE_JOURNAL | Thư mục tuyệt đối mới, dùng chung giữa hai tiến trình dispatch và recover |
| AD08_LIVE_ACTOR_PASSWORD | Mật khẩu thử dùng chung cho bốn tài khoản tổng hợp ở bảng dưới |
| AD08_LIVE_WRITER_PASSWORD | Mật khẩu riêng của writer từ bootstrap nếu khác mật khẩu ba actor Security |
| AD08_LIVE_TARGET_PASSWORD | Mật khẩu thử mới cho tài khoản mà probe tạo, giữ cùng giá trị giữa dispatch và recover |

| Tài khoản bootstrap | Quyền cho kịch bản |
| --- | --- |
| vps106b_ci_read | Security.Permissions.Read để đọc danh mục quyền |
| vps106b_ci_role | Security.Roles.Manage để đọc và sửa vai trò |
| vps106b_ci_user | Security.Users.Manage để đọc và sửa người dùng |
| vps04a_ci_writer | Actor tổng hợp với cả Security.Users.Manage và Security.Roles.Manage để đọc hai revision và sửa membership |

Endpoint check xem quyền của actor hiện tại. Người quản lý một loại vẫn có thể dùng preview/apply theo loại đó. Cấp thêm Security.Permissions.Read khi cần khám phá danh mục quyền. Cần cả hai quyền Manage để load danh sách người dùng và vai trò cho membership trong desktop. Dùng biến môi trường được bảo vệ cho các mật khẩu, HMAC và JWT key.

    dotnet restore tools/ad-08-live --locked-mode --configfile NuGet.config
    dotnet build tools/ad-08-live -c Release --no-restore
    dotnet run --project tools/ad-08-live -c Release --no-build --no-restore -- dispatch
    dotnet run --project tools/ad-08-live -c Release --no-build --no-restore -- recover
    dotnet run --project tools/ad-08-live -c Release --no-build --no-restore -- revoke
    dotnet run --project tools/ad-08-live -c Release --no-build --no-restore -- race

Chạy oracle ở baseline trước dispatch với ExpectedWrites=0, sau dispatch, recover, revoke và race với ExpectedWrites=12. Cấp oracle SELECT trên Users, Roles, UserRoles, UserPermissions, RolePermissions, SecurityAuditEvents, MasterWriteJournal, MasterWriteSecurityResult và MasterWriteTerminalAudit trong fixture. Chỉ lưu kết quả truy vấn tối giản gồm loại operation, ID tổng hợp, revision, trạng thái và số đếm. So tập 12 dòng OPERATION của probe với 12 dòng OUTCOME của oracle theo kind, UUID và result ID. So bytes đầu ra oracle sau dispatch, recover, revoke và race để chứng minh các pha này giữ nguyên journal nghiệp vụ.

    sqlcmd -S "tcp:<configured-host>,<configured-port>" -d "<owned-integration-db>" -U "<fixture-oracle-login>" -N -b -W -h -1 -s "|" -f 65001 -i tools/ad-08-live/oracle.sql -v RunTag="<tag>" ExpectedWrites="12" -o "<oracle-file>"

Probe dispatch dùng cả bốn route đọc và đủ 12 kind. Hai preview đọc revision và danh mục của máy chủ trước khi tạo ý định apply. Ca revision cũ bị từ chối trước dispatch. Handler bỏ ACK của Role.Import và SetPassword sau HTTPS 2xx. Probe kiểm tra hàng pending và bytes SQLite để xác minh dữ liệu import và mật khẩu thử không có trong journal. Pha recover mở pending SetPassword từ tiến trình mới, thử actor khác rồi proof không khớp trước khi đọc chính xác COMMITTED. Tài khoản tổng hợp đăng nhập bằng mật khẩu mới và có hai kết quả kiểm quyền mong đợi ngay sau đối soát.

Ở pha revoke, chờ READY rồi thu hồi đúng grant Security.Roles.Manage của vps106b_ci_role trong SQL fixture bằng tài khoản quản trị fixture. Tạo tệp rỗng permission.revoked trong thư mục journal. Probe dùng tiếp session đang mở và kiểm tra không có HTTP mutation, pending hay vai trò mới. Khôi phục grant trong khối cleanup của lần chạy. Chỉ áp dụng thao tác SQL này cho fixture tổng hợp đã cô lập.

Pha race dùng AD08_LIVE_JOURNAL mới và giữ nguyên tag. Chờ READY rồi dùng tài khoản quản trị fixture để tăng đúng một AssignmentRevision của vai trò tổng hợp khớp ID, tên theo tag và revision trên dòng READY. Tạo tệp rỗng revision.advanced trong thư mục journal mới. Probe kiểm HTTP 409 sau dispatch, giữ pending và không gửi lại. Dùng SQL oracle kiểm UUID trên dòng REJECTED_OPERATION có đúng 0 dòng trong cả MasterWriteJournal và MasterWriteTerminalAudit. Giữ pending thử nghiệm để đối chiếu, rồi thu dọn fixture cô lập sau lần chạy.

## Candidate AD-11 trên schema23

Đoạn preparation sau mô tả CI/hồ sơ AD-11 đã chạy với SQL Server 2022; không là yêu cầu đổi instance laptop hoặc chuỗi migration native. Trên laptop, provider VPS-DEV-01 phải chuẩn bị `schema23-security` theo migration được Backend hỗ trợ và xác minh SQL Server 2017/native thực tế; thiếu adapter thì NOT_RUN. Trong chuỗi CI lịch sử, từ fixture schema13 đã seed, dừng Host rồi chạy migration CLI từ candidate qua các đích schema18, 19, 20, 21, 22 và 23 theo thứ tự. Dùng migration principal SQL riêng với CONTROL trên fixture và visibility theo runbook. Trong lúc migrate để database ở RESTRICTED_USER và bỏ user fixture WITHOUT LOGIN dùng để cấp grants. Sau khi kiểm fingerprint schema23 và hai migration journal, trả MULTI_USER, phục hồi user cấp grants và áp dụng lại các script grants như hướng dẫn AD-03A. Cấu hình thêm `MYDMSVN_PERMISSION_GENERATION_SCHEMA=enabled` và `MYDMSVN_CATALOG_LOOKUP_GENERATION_SCHEMA=schema23` trên Host fixture. [CLI và case schema23](https://github.com/chung6a8m/MyDmsVn-Vps/blob/69a50c73468fc4536fc203503412c89548d4a14b/scripts/test-security-revision-ci.sh)

Chạy `dispatch-revocation` thay cho `dispatch` để giữ phiên HTTPS của tài khoản tổng hợp qua lần SetPassword mất ACK. Probe kiểm access và refresh cũ bị từ chối, actor khác vẫn hoạt động và pending giữ nguyên. Sau đó chạy `recover` để xác nhận exact COMMITTED và đăng nhập bằng mật khẩu mới.

Chạy `race-certified` thay cho `race` với cùng thao tác tăng revision trong fixture. Probe cần HTTP 409, exact `Security.RevisionConflict` certificate, fence giữ đến khi xác nhận tường minh, và zero resend. Xác nhận đọc lại baseline và certificate. Ý định dùng revision cũ tiếp tục bị từ chối trước dispatch.

Với schema23, dùng `oracle.sql` cho các mốc trước `race-certified`. Sau race, đối chiếu UUID và case ID của probe với đúng một terminal audit row có `ReasonCode=Security.RevisionConflict`, zero committed rows cho UUID và 12 committed operations ban đầu giữ nguyên. Lưu số đếm, receipt đã lọc và hash theo [hồ sơ AD-11](../../docs/evidence/ad-11/README.md).

## Xung đột revision của Membership

Trên fixture schema23, cấp thêm đúng `Security.Roles.Manage` cho `vps106b_ci_user`. Actor này phải có `Security.Users.Manage` từ bootstrap và không phải superuser. Dùng tag và thư mục SQLite riêng. Giữ permission cache tắt để quan sát thay đổi grant trong cùng phiên. Dùng tài khoản quản trị cho các thay đổi được yêu cầu bởi marker, và principal SELECT riêng cho oracle.

1. Chạy `membership-dispatch`. Sau hai lần tạo fixture, probe giữ Membership pending trước khi gửi. Khi thấy `READY advance-role` với user ID, role ID và revision, tăng đúng một revision của role có tên theo tag và revision khớp. Giữ nguyên user và quan hệ membership. Tạo `role-revision-advanced` trong thư mục journal. Probe phải nhận HTTP 409 và kết thúc với dòng `MEMBERSHIP`.
2. Chạy `membership-recover` trong tiến trình mới, dùng cùng journal và đặt `AD08_LIVE_EXPECTED_OPERATION` cùng `AD08_LIVE_EXPECTED_ROLE_ID` từ dòng `MEMBERSHIP`. Probe đọc exact certificate và giữ pending. Khi thấy `READY deny-role-read`, thu hồi riêng grant `Security.Roles.Manage` của actor thử, rồi tạo `role-read-denied`. Probe cần thấy GET user 200, GET role 403 và journal giữ nguyên.
3. Khi thấy `READY restore-role-read`, khôi phục grant và tạo `role-read-restored`. Confirmation cần GET 200 cho cả user và role, đọc lại exact certificate, clear đúng pending và ghi nhận 0 HTTP mutation. Khôi phục grant thử khi dọn fixture, kể cả khi probe thất bại.

Dùng [membership oracle](membership-oracle.sql) qua SQL TLS đã xác minh với `RunTag`, `OperationId`, `DecisionId`, `ActorId`, `UserId`, `RoleId`, `UserRevision` và `RoleRevision` từ fixture và hai marker `MEMBERSHIP` / `MEMBERSHIP_CERTIFICATE`. Chạy trước confirmation khi đã có certificate và chạy lại sau recovery. Kết quả phải khớp với 0 committed rows, 1 exact terminal row và 0 membership rows cho cặp thử.
