# OWN-AD-04 — LaptopNative cho A và kiểm chứng Backend

- Ngày: **2026-12-13, Asia/Bangkok**.
- Trạng thái quyết định: **APPROVED**.
- Increment thực thi: **AD-DEV-01**; trạng thái code xem [roadmap](../roadmap/README.md).
- Companion Backend: **VPS-DEV-01 / OWN-VPS-13** trong `chung6a8m/MyDmsVn-Vps`.

## Quyết định của Owner

Owner yêu cầu Codex trên laptop dùng `LaptopWinX64` cho Release publication, không gọi Docker và sử dụng SQL Server đã cài trên laptop cho Dev hằng ngày. Owner đã đồng ý đề xuất LaptopNative và giao tạo **hai PR tài liệu để Codex laptop triển khai code sau**. Lượt hiện tại ghi quyết định, thiết kế, kế hoạch, tiêu chí nghiệm thu và prompt; không xác nhận công cụ hay kiểm chứng native đã hoàn tất.

Quyết định này mở rộng [OWN-AD-03](OWN-AD-03.md) sang toàn bộ vòng A trên laptop, kể cả Backend được checkout/archive riêng khi nâng pin từ repo Client. Quy tắc áp dụng theo nơi thực thi và mục đích thao tác, không phụ thuộc thư mục hiện tại.

## Chính sách bắt buộc

1. **LaptopNative** là chế độ cho Dev A và local verification trên laptop Windows của Owner. Không gọi Docker, Docker Compose, WSL hoặc Testcontainers, kể cả lệnh dò availability; không tự chuyển sang container, LocalDB, instance khác hoặc publish Default khi gặp lỗi.
2. Release publication của runtime/spike và ASP.NET Host phục vụ laptop phải chọn tường minh `LaptopWinX64`, `Configuration=Release`, `RuntimeIdentifier=win-x64`, `SelfContained=false`. Build/test thường và OpenAPI composition harness không phải publication; giữ graph/flags phù hợp của chúng.
3. CI giữ Default, RID/self-contained matrix, workflow và required checks hiện hữu. Candidate self-contained thuộc gate CI/phân phối riêng; chạy ngoài chính sách laptop cần yêu cầu Owner rõ ràng cho tác vụ đó.
4. Backend product SHA lấy từ pin/candidate đã xác định. Host, migrator, SQL scripts và product assemblies đều phải đến từ cùng nguồn đó. Workflow provider có thể dùng **tools SHA riêng đã khóa**, không được làm product pin trôi sang `main` hoặc sửa corpus đóng băng.
5. SQL Server native đã cài trên laptop là hạ tầng cho live Dev/test. SQL Server 2017 Developer là môi trường dự kiến của Owner; preflight phải đọc version/identity thật, schema và quyền trước khi chạy. Không coi evidence SQL Server 2022 trong CI là qualification cho SQL Server 2017.
6. Dùng ba phạm vi dữ liệu riêng: Dev bền vững; integration fixture tổng hợp sở hữu riêng theo lượt/suite; B trial khi Owner yêu cầu. Reset, seed, fault, race và cleanup test chỉ chạm fixture đã xác nhận, không chạm Dev/B hoặc dữ liệu khác trên instance.
7. Start/Stop/Resume không tự migrate, seed hay reset; giữ database, draft và pending. Chỉ dừng đúng Host do workflow sở hữu, không dừng SQL service hoặc kill tiến trình theo tên chung.
8. Giữ HTTPS/SQL TLS được xác minh, principal runtime hạn chế, migration principal riêng và oracle chỉ đọc. Native fixture cần entry point mới được kiểm soát; không giả cờ CI hoặc sửa admission của `provision-isolated-ci`.
9. Thiếu prerequisite thì ghi `BLOCKED`/`NOT_RUN` cho gate bị ảnh hưởng và tiếp tục phần độc lập. Không đổi nhãn skip thành PASS hay tuyên bố `LOCAL VERIFIED` từ static check.

## Ngoại lệ Integration AD-DEV-01 được Owner duyệt

Ngày 2026-12-13, Owner chọn `EncryptedLoopback` riêng cho fixture Integration mới để chạy AD-DEV-01 trên SQL Server 2017 đã cấu hình. Runner yêu cầu opt-in ở lệnh Live và private config. Provider xác nhận mọi kết nối SQL dùng encryption và TCP loopback literal, đúng instance, cổng, DB, principal và ownership. Verified là mặc định cho SQL. Dev, B, CI và production nằm ngoài ngoại lệ Client này. HTTPS vẫn xác thực chứng chỉ. [OWN-VPS-15](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/docs/decisions/OWN-VPS-15.md)

## Phân công hai repo

Backend sở hữu native SQL preparation, Host publication và process lifecycle. Client sở hữu publish runtime/spike, lựa chọn verification task, gọi công cụ Backend bằng nguồn/phiên bản tường minh và tập hợp evidence. Chỉ tooling phát triển được điều phối hai checkout; runtime Client và build/CI thông thường vẫn độc lập với sibling repository và SQL provider.

Thực thi theo [thiết kế LaptopNative](../development/laptop-native.md), [kế hoạch AD-DEV-01](../superpowers/plans/2026-12-13-ad-dev-01-laptop-native.md) và [acceptance](../testing/ad-dev-01-acceptance.md). Prompt bàn giao nằm [tại đây](../development/prompts/ad-dev-01-laptop-implementation.vi.md).

## Trạng thái và giới hạn phê duyệt

Chính sách đã được duyệt. Tại PR tài liệu: tooling mới **NOT_IMPLEMENTED**, code **NOT_STARTED**, Windows/native SQL **NOT_RUN**, B **NOT_REQUESTED**. Những nhãn này mô tả điểm bàn giao; roadmap là nguồn trạng thái sống sau triển khai.

Không đổi kết quả lịch sử AD-10/AD-11 hoặc yêu cầu replay toàn bộ feature suites chỉ vì có tài liệu mới. Việc thực thi code bắt đầu khi Owner giao prompt; merge, deploy, release ứng dụng và thao tác dữ liệu ngoài fixture không được cấp quyền bởi PR tài liệu này.
