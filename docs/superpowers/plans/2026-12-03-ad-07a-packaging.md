# Kế hoạch triển khai AD-07A

> Dùng blueprint đã duyệt và gate trong tài liệu build/release.

Mục tiêu là tạo candidate self-contained theo RID, kiểm chứng cài thủ công, nâng cấp và giữ dữ liệu. Baseline là main `13dfb93b9a31f6c512b6b18d17980010ff0fdb49`. Giữ SDK, backend pin, schema lưu trữ và ranh giới OS owner hiện có.

1. `build/packaging/` xác minh manifest, notices và SHA256. Kiểm tra version/RID, launch native từ archive đã giải nén và phân tách thư mục cài với dữ liệu. Lặp lại với hai binary trên cùng fixture layout. Dừng giữa lúc chuẩn bị candidate, kiểm binary cũ vẫn mở được, sau đó cài candidate từ archive đầy đủ và kiểm dữ liệu khi gỡ thư mục chương trình.
2. Tests platform tái hiện snapshot draft/raw text/layout/pending v1. Kiểm migration, rollback và origin fence, kết hợp các test process kill, storage fault và readback contract hiện có. Ghi nguồn fixture và giới hạn khi không có backend live.
3. Workflow tạo artifact riêng cho ba RID. Tách build, kiểm chứng và upload candidate. Viết hướng dẫn xác minh hash, nâng cấp thủ công, xử lý PendingUnknown và khôi phục. Quyết định AD-07A dùng thư mục theo phiên bản. Installer hệ điều hành, updater và signing được theo dõi riêng.
4. Review diff, chạy validator, contract, runtime/Headless, migration và smoke trên HEAD cuối. Mở PR kèm dossier, ghi các trạng thái theo đúng scope và không merge.

[Blueprint](../../roadmap/implementation-roadmap.md#ad-07a--package-và-upgrade) · [Gate](../../development/build-and-release.md#upgrade-rollback-và-updater)
