# AD-DEV-01 — Parity pin Backend có Windows Native audit

Owner giao nâng pin và kiểm chứng live trên cùng [PR #23](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23). Product dùng commit merge VPS-DEV-01 `2f7dcb5519c3eea231dc6d703a6630a061e51b96`, tree `f4e22c9a659afacd56a8368bde79c013cc67f60f`. Provider dùng cùng full SHA từ checkout Git sạch riêng. Pin cũ `69a50c73468fc4536fc203503412c89548d4a14b` là tổ tiên của candidate. [Backend compare](https://github.com/chung6a8m/MyDmsVn-Vps/compare/69a50c73468fc4536fc203503412c89548d4a14b...2f7dcb5519c3eea231dc6d703a6630a061e51b96) · [Backend PR #80](https://github.com/chung6a8m/MyDmsVn-Vps/pull/80)

## Parity

- Toàn bộ 11 tham chiếu trong source lock và 187 blob allowlist khớp Git blob ID, SHA-256, độ dài, path và bytes cục bộ. Inventory license giữ nguyên. Commit này đổi import provenance. Bundle SHA-256 `d3bdf2608edf3e8e453aa08f9541d74edfecd7a9efb398b6d7c314da3760955c`.
- Product diff `src/` và `deployment/` có 10 file. Host thay audit config/sink, capability và publication guard. CLI migrator thêm admission cho fixture TCP loopback và giữ guard cho luồng Verified. Route/API registration, DTO, SQL migration scripts và dependency lock của Host giữ cùng blob.
- SQL-free Kestrel HTTPS từ exact candidate trả Development 200, Production 404. Đối chiếu 57/57 method/path và raw OpenAPI trùng từng byte với baseline Version AD-11. Các receipt theo pin nằm trong [contracts/captures](../../contracts/openapi-capture.md).
- Verified SQL TLS của instance laptop bị từ chối ở certificate chain, trước SQL SELECT. Owner phê duyệt `EncryptedLoopback` cho fixture Integration mới. Tạo ba login riêng sau khi đối chiếu SQL 2017 Developer 14.0.2160.6 và TCP loopback trên instance đã cấu hình. [Quyết định và phạm vi](../../decisions/OWN-AD-04.md#ngoại-lệ-integration-ad-dev-01-được-owner-duyệt)
