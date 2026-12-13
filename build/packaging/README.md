# Gói cài thủ công AD-07A

Workflow [AD-07A package candidates](../../.github/workflows/ad-07a-packaging.yml) tạo candidate self-contained cho `win-x64`, `linux-x64`, `osx-arm64`. Kết quả có archive `.tar.gz`, SHA256 và `candidate.json`. Tải artifact đúng commit/RID từ Checks của PR hoặc workflow run. CI giữ artifact 14 ngày. Chỉ dùng candidate unsigned để kiểm chứng nội bộ khi có quyền truy cập. Xem [hồ sơ kiểm chứng](../../docs/evidence/ad-07a/README.md) để biết phạm vi từng môi trường đã chạy.

Release publication thường ngày trên laptop dùng [LaptopWinX64](../../docs/development/laptop-release.md) theo [OWN-AD-03](../../docs/decisions/OWN-AD-03.md). Đó là gói framework-dependent cần runtime máy đích; không đưa gói này vào `verify_candidate.py`. Candidate/upgrade trong tài liệu này tiếp tục Default/self-contained; điều kiện gate hiện hữu không thay đổi.

## Cài và mở

1. Đối chiếu `candidate.json` với commit và RID dự định dùng. Tính SHA256 của archive bằng `Get-FileHash -Algorithm SHA256 <archive>` trên Windows, `sha256sum <archive>` trên Linux hoặc `shasum -a 256 <archive>` trên macOS. Đối chiếu với file `.sha256` và manifest từ workflow run đã xác thực. Checksum kiểm tra tính toàn vẹn tải xuống. Candidate hiện được ghi nhận unsigned và macOS chưa notarize.
2. Tạo một thư mục staging trống cạnh thư mục chương trình dự định, ngoài checkout và các đường dẫn dữ liệu bên dưới. Chạy `tar -xf <archive> -C <staging>`. Chỉ khi lệnh thành công, đổi tên staging thành tên thư mục phiên bản mới. Giữ cả thư mục tài nguyên/native cạnh executable. Nếu giải nén dở hoặc hết dung lượng, bỏ thư mục staging dở rồi thử lại vào một thư mục trống khác.
3. Mở `MyDmsVn.AvaloniaDesktop.exe` trên Windows hoặc chạy `./MyDmsVn.AvaloniaDesktop` từ thư mục chương trình trên Linux/macOS. Linux smoke dùng X11 qua Xvfb. Các thư viện hệ thống và desktop session vẫn do hệ điều hành cung cấp. Nhập origin HTTPS của deployment được phép trong màn hình Kết nối.

## Nâng cấp, rollback và gỡ

- Giữ từng phiên bản trong thư mục chương trình riêng. Đóng tất cả phiên bản đang chạy trước khi đổi bản. Nếu có PendingUnknown hoặc kho pending gặp lỗi đọc, giữ phiên bản hiện tại và đối soát qua phiên/actor được phép trước khi chuyển bản. Báo Owner khi chưa xác định được kết quả. Không xóa journal, ghi đè bản gốc, gửi lại mutation hoặc đổi OS account để vượt fence.
- Sao lưu settings, layout, draft và pending sau khi đóng ứng dụng trên cùng OS account. Xác nhận không có writer khác. Nếu còn WAL, journal hoặc lỗi lưu trữ, giữ nguyên toàn bộ tập tin và dùng quy trình backup SQLite nhất quán trước khi tiếp tục. Giữ backup riêng tư. Credential/keyring theo vòng đời OS.
- Cài bản mới vào thư mục trống theo các bước trên, sau đó mở bản mới bằng thao tác thủ công. Phiên bản này giữ schema hiện hành từ baseline `13dfb93b9a31f6c512b6b18d17980010ff0fdb49`. Nếu gặp lỗi sau khi dùng bản mới, dừng ghi và giữ cả snapshot trước nâng cấp lẫn dữ liệu hiện tại. Rollback bằng binary cũ chỉ khi tương thích schema/protocol đã được chứng minh và không có ghi chưa đối soát. Snapshot cũ không thể xác định kết quả của mutation đã gửi sau khi sao lưu.
- Gỡ bằng cách đóng ứng dụng và xóa đúng thư mục chương trình đã giải nén. Settings, draft và journal nằm riêng theo OS account. Khởi chạy giữa các phiên bản không có dịch vụ updater, restart tự động hay lời gọi ghi nghiệp vụ từ quy trình cài đặt.

| OS | Vị trí dữ liệu |
| --- | --- |
| Windows | `%LOCALAPPDATA%\MyDmsVn\{settings,drafts,pending,logs}` |
| Linux | Settings trong `$XDG_CONFIG_HOME/MyDmsVn/settings`, draft trong `$XDG_DATA_HOME/MyDmsVn/drafts`, log trong `$XDG_STATE_HOME/MyDmsVn/logs`. Mặc định là `~/.config`, `~/.local/share`, `~/.local/state`. Pending luôn theo home của OS account tại `~/.local/share/MyDmsVn/pending`. |
| macOS | Settings, draft và pending dưới `~/Library/Application Support/MyDmsVn/`. Pending theo home của OS account. Logs trong `~/Library/Logs/MyDmsVn/`. |

## Tạo và kiểm chứng candidate

Xem các bước locked restore/publish trong [workflow](../../.github/workflows/ad-07a-packaging.yml). Dùng checkout sạch và output publish mới theo SHA/RID. Truyền cùng `-p:Version=1.1.0-ad07a.1` cho cả locked restore và publish của candidate để version trong assets, manifest và assembly khớp nhau. Baseline lấy bằng `git archive` ở SHA đã ghim, với `SourceRevisionId` giữ provenance. Chạy script notices cho cả hai publish, thêm `--inventory` cho candidate. Sau đó:

```text
python build/packaging/verify_candidate.py --package <publish> --previous-package <baseline-publish> --output <candidate-output-mới> --rid <RID> --commit <full-client-sha> --previous-commit 13dfb93b9a31f6c512b6b18d17980010ff0fdb49
```

Package verifier build StateProbe từ Core của baseline và nạp hook bằng chính apphost của từng archive đã giải nén. Baseline tạo draft và pending tổng hợp qua runtime composition. Mỗi lần mở lại kiểm đúng raw content, scope, exact pending identity và fence cùng origin, đồng thời đếm 0 HTTP RequestStart. Report so sánh SHA256 hai database qua các bước cài dở, đổi binary và gỡ. Artifact CI lưu receipt theo stage dưới `receipts/`. Hook và fixture chỉ chạy trong quy trình kiểm chứng, archive chương trình chứa binary nguyên vẹn.

Trên Linux, dùng `xvfb-run -a` hoặc phiên X11 tương ứng. Kiểm tra dung lượng checkout và TEMP trước khi publish. Report ghi dung lượng trước đóng gói, kích thước archive và cây cài, không cam kết một mức trống tối thiểu cho mọi máy. Archive gồm notice, inventory NuGet từ RID đã resolve và notices font/PDF đã nhúng. Manifest kiểm hash theo file, full SHA nguồn, backend pin, SDK, runtime và lockfiles. Ký số, notarize và publication cần bước riêng đã được Owner cho phép. [Gate build/release](../../docs/development/build-and-release.md#upgrade-rollback-và-updater) · [Inventory font và PDF](../../src/MyDmsVn.Client.Platform/Printing/README.md)

## Kiểm chứng rollback Membership AD-11

CI chạy thêm cùng apphost trên package tiền AD-11 từ exact source `2dd1bb9b6aa41d810b9a763fa278d21a933d5194`, build Default với SDK 10.0.404 và locked restore. Truyền `--membership-previous-package <pre-ad11-publish> --membership-previous-commit 2dd1bb9b6aa41d810b9a763fa278d21a933d5194` cùng các tham số ở trên. Hai fixture nằm trong hai thư mục dữ liệu riêng.

- Candidate reserve Membership với role ID qua production pending store. Binary tiền AD-11 mở chính SQLite journal đó, đọc exact wire identity và kiểm reservation từ actor khác vẫn bị chặn. Mở lại candidate, kiểm đúng role ID. Verifier đọc SQLite chỉ đọc để kiểm cột bổ sung, row và schema 2 ở cả ba mốc.
- Binary tiền AD-11 reserve Membership legacy, sau đó candidate mở journal và kiểm role ID rỗng cùng origin fence. Cột mới chỉ xuất hiện khi có reservation Membership mới thành công. Cả hai fixture đối chiếu hash database và 0 HTTP RequestStart ở mỗi lượt mở lại. Report `membershipRollback` và các receipt tương ứng nằm trong artifact CI.

Phép kiểm package là offline. Với Membership pending thật, ưu tiên đối soát trước upgrade hoặc rollback khi có thể. Nếu cần nâng bản để đối soát, đóng mọi phiên đang chạy, sao lưu nhất quán và giữ nguyên journal hiện hành theo cùng OS account, canonical origin và actor được cấp quyền. Dùng client hỗ trợ certificate để đọc kết quả exact. Pending Membership legacy thiếu role ID vẫn có thể settle khi server trả exact COMMITTED. Nếu server trả Security conflict nhưng journal thiếu role ID đáng tin cậy, giữ fence và gửi Owner thông tin tối thiểu gồm origin, actor, operation UUID, protocol và trạng thái đã quan sát qua kênh hỗ trợ được phép. Owner có thể đối chiếu bằng [runbook backend tại pin](https://github.com/chung6a8m/MyDmsVn-Vps/blob/69a50c73468fc4536fc203503412c89548d4a14b/docs/runbooks/master-write-recovery.md) và phê duyệt đường xử lý thích hợp. Không xóa journal, tự điền role ID, khôi phục snapshot cũ đè lên dữ liệu hiện tại hoặc gửi lại để vượt fence.
