# AD-02A — Kế hoạch triển khai

> **For agentic workers:** Use superpowers:subagent-driven-development or superpowers:executing-plans. Track the following items while implementing the approved blueprint.

Base: `381fa8a53c9413499467ce274e8d31ec5e8d4207`. Backend contract: `4dc014e974ef5fd2c5f2c1e68ae6abe6e92e0125`. [Blueprint](../../roadmap/implementation-roadmap.md#ad-02a--session-và-api-đọc) · [Owner](../../decisions/README.md). Làm việc trên nhánh AD-02A trong checkout hiện tại.

- [x] Core/Session và Api/Session: canonical HTTPS origin, handler và cookie jar theo phiên, bearer trong RAM, login → me → capabilities, refresh single-flight và giới hạn một lần thử lại GET sau 401. Test chuyển actor, hủy tác vụ, logout và phản hồi đến muộn.
- [x] Api/Serialization, Api/Capabilities và Core/Capabilities: giải mã strict auth/envelope, kiểm chứng quyền và context theo contract cố định, từ chối mode/kind/concurrency thiếu. Không dispatch business writes.
- [x] Core/Reads và Api/Reads: query và response có kiểu dựa trên corpus; kiểm tra strict scalar, pagination, search và cancellation.
- [x] UI Connection: nhập origin và thông tin đăng nhập trong RAM, hiển thị phiên và capability, đọc sản phẩm và giữ workspace khi kết nối thay đổi. Kiểm tra Headless.
- [x] Review độc lập, chạy repository/AD-00A/runtime/AD-02A gates, kiểm tra HTTPS/SQL trên backend Development được phép dùng và ghi môi trường cùng kết quả. Mở PR với chứng cứ và phần còn mở, bảo toàn backend pin.
