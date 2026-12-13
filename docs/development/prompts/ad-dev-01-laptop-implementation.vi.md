# Prompt giao Codex laptop — AD-DEV-01

Tệp này là prompt cho lượt triển khai code tương lai; tạo PR tài liệu không tự thực thi các lệnh dưới đây. Owner có thể sao chép toàn bộ khối sau vào Codex trên laptop, sau khi đã có provider VPS-DEV-01 ở SHA rõ ràng.

---

Triển khai **AD-DEV-01 — LaptopNative** trong `chung6a8m/MyDmsVn.AvaloniaDesktop` theo quyết định đã duyệt `OWN-AD-04`. Mục tiêu là Dev A và kiểm chứng Backend từ repo Client dùng Windows native, SQL Server trên laptop và profile LaptopWinX64 khi publish Release.

Đọc `AGENTS.md`, `docs/decisions/OWN-AD-04.md`, `docs/roadmap/README.md`, `docs/development/laptop-native.md`, `docs/superpowers/plans/2026-12-13-ad-dev-01-laptop-native.md` và `docs/testing/ad-dev-01-acceptance.md`. Các skill là tùy chọn theo repo; nếu không có, dùng công cụ native và tiếp tục.

## Branch và đầu vào

1. Quan sát HEAD/status/remotes và PR hiện tại. Nếu PR tài liệu nhánh `docs/ad-dev-01-laptop-native` còn mở, triển khai tiếp trên chính branch/PR đó. Nếu đã merge, tạo branch triển khai mới từ main mới nhất. Giữ unrelated work, không force-push.
2. Ghi Client SHA và full Backend product SHA từ `backend-contract.lock.json` hoặc candidate được giao rõ ràng. Không tự nâng pin/SDK/packages/lockfiles, không sửa frozen corpus.
3. Xác định Backend workflow provider của **VPS-DEV-01** tại full tools SHA có source và evidence để review. Provider có thể mới hơn pin nhưng Host, migrator, SQL scripts và product assemblies vẫn phải build từ pin. Không lấy mutable main hoặc product source của tools checkout làm thay thế.
4. Đọc config private chọn đúng SQL Server native của laptop; không in secret. SQL Server 2017 Developer là expectation cần xác minh, không coi là PASS sẵn. Nếu provider chưa có, hoàn thành phần Client độc lập, ghi live dependency BLOCKED và tiếp tục; không dùng container bootstrap thay thế.

## Ràng buộc thực thi

- Mọi tác vụ laptop dùng `ExecutionMode=LaptopNative`. **Không gọi Docker, Docker Compose, WSL hay Testcontainers**, kể cả availability check. Không fallback sang container, LocalDB, instance khác hoặc Default publish.
- Runtime/spike và Host Release publication chọn tường minh `LaptopWinX64`, `Configuration=Release`, `RuntimeIdentifier=win-x64`, `SelfContained=false`. Build/test thường và OpenAPI composition harness giữ graph riêng; không inject profile/RID vào solution/libraries.
- Client locked restore giữ graph hiện hữu không profile/RID; Host restore và publish cùng laptop profile/lock/flags, CWD đúng SDK Host. Không tái dùng assets Default cho laptop `--no-restore`.
- Native SQL integration dùng database synthetic riêng có ownership/identity; Dev bền vững và B trial tách biệt. Không seed/reset/migrate hay fault/race vào Dev/B. Không sửa guard của `provision-isolated-ci`, không giả cờ CI.
- HTTPS và SQL TLS phải được xác minh; runtime principal hạn chế, migration principal riêng, oracle SELECT-only. Không bật certificate bypass hoặc dùng sysadmin để chạy Host.
- Start/Stop/Resume không tự initialize/migrate/reset; giữ database/draft/pending, chỉ dừng đúng Host sở hữu. CI Default, required checks và runtime Client HTTPS-only giữ nguyên.

## Công việc và kiểm chứng

Triển khai từng task trong plan: Client publication wrapper + guard độc lập profile import; task router Build/Publish/OpenApi/Live; adapter provider theo source/tools SHA; sidecar evidence; focused negative tests và cập nhật tài liệu theo code thật.

Chứng minh lỗi thiếu profile/sai RID/FDD, thiếu SQL/certificate, wrong source/tools/DB/schema và receipt lệch bị chặn trước side effect; fake boundary không được chạy lệnh Docker thật. Build/OpenApi phải chạy được mà không yêu cầu SQL. Dùng existing FDD validators và giữ strict capture receipt format; không gắn nhãn Host publish cho SQL-free harness.

Trên laptop, chạy bộ kiểm chứng nhỏ theo impact: một Client FDD/native startup, Host FDD/native SQL preflight/start, một live probe/oracle được provider hỗ trợ và Stop/Resume giữ state. Ghi environment, exact SHAs, effective MSBuild properties/import proof, lock/artifact hashes, SQL engine/schema/fixture/role, actual counts/exit codes và giới hạn. Không replay mọi business suite nếu không có impact.

Thiếu prerequisite thì ghi gate `BLOCKED`/`NOT_RUN`, tiếp tục phần độc lập; không thay skip/0 tests thành PASS. `LOCAL VERIFIED` chỉ dùng cho scenario đã chạy thật trên laptop. B vẫn `NOT_REQUESTED`.

Review diff độc lập, xử lý findings, chạy lại checks bị ảnh hưởng trên code cuối, commit/push và cập nhật PR với evidence đã lọc. Báo full SHA của Client, Backend product và provider, link CI/evidence và phần còn mở. Chưa đủ native acceptance thì không ghi AD-DEV-01 DONE. Không auto-merge, deploy hoặc tạo release ứng dụng.

---

## Thứ tự bàn giao

Thực hiện [VPS-DEV-01 Backend](https://github.com/chung6a8m/MyDmsVn-Vps/blob/docs/vps-dev-01-laptop-native/docs/development/prompts/vps-dev-01-laptop-implementation.vi.md) trước cho native provider. Link branch dùng để đọc prompt; khi chạy phải resolve và ghi full tools SHA. Client publication/routing có thể triển khai độc lập, còn live acceptance cần provider đã kiểm chứng.
