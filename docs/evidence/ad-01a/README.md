# AD-01A — Hồ sơ runtime foundation

[Blueprint](../../roadmap/implementation-roadmap.md#ad-01a--runtime-foundations) · [Quyết định Owner](../../decisions/OWN-AD-01.md) · [Gate local và publish](../../development/build-and-release.md#ad-01a--runtime-shell) · [Workflow AD-01A](../../../.github/workflows/ad-01a-runtime.yml).

AD-01A gồm shell tiếng Việt dùng Fluent Compact và Dock, DI theo scope cửa sổ, hủy công việc lúc đóng, đường dẫn dữ liệu theo OS và chẩn đoán bằng mã sự kiện cố định. Core, Api và LocalStorage giữ ranh giới của các increment tiếp theo. Backend pin, corpus và phạm vi AD-00D giữ nguyên.

| Gate | Bằng chứng |
| --- | --- |
| G-AD-01A-01 | Gate project graph ở Release, Headless kiểm Dock có nội dung thực, Ctrl+1/Ctrl+2, theme và huỷ callback khi cửa sổ đóng. |
| G-AD-01A-02 | CI build và publish self-contained, chạy gói ngoài checkout trên từng RID. Receipt ghi mở cửa sổ, nội dung Dock, đóng, cancellation, source revision, SHA-256 DLL, RID và runtime. |
| G-AD-01A-03 | Platform unit kiểm thư mục user tách install và theo vai trò, mã log allowlist và hành vi khi ổ đĩa hoặc quyền ngăn ghi. Keyring và write barrier có increment sở hữu riêng. |

CI upload report đã làm sạch, receipt và archive smoke theo SHA tại tab Checks của PR. Các lượt smoke kiểm startup/shutdown, còn thao tác bàn phím và theme được xác nhận ở lớp Headless. Artifact smoke chưa qua installer, signing hoặc Product Trial B.

[Kiểm chứng local Windows x64 tại `b12a54ac5be739aab61629c6d3d56d96b8949c47`](runs/b12a54ac5be739aab61629c6d3d56d96b8949c47/win-x64/README.md) gồm lệnh, xUnit XML, receipt, package hashes và notices index.
