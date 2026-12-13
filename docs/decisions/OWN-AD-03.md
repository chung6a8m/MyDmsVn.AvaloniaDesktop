# OWN-AD-03 — Release publication trên laptop

**Ngày:** 2026-12-12, Asia/Bangkok. **Trạng thái:** APPROVED; AD-10 đã merge và closeout phạm vi A theo Owner acceptance ngày 2026-12-13. Xem [closeout](../evidence/ad-10/README.md#closeout-2026-12-13).

## Quyết định

| Môi trường | Profile | Configuration | RuntimeIdentifier | SelfContained |
| --- | --- | --- | --- | --- |
| Laptop Windows x64 | `LaptopWinX64` | `Release` | `win-x64` | `false` |
| CI | `Default` (không truyền `PublishProfile`) | Cấu hình hiện hữu | Matrix hiện hữu | Cấu hình hiện hữu (`true` ở các bước package) |

Áp dụng cho runtime `src/MyDmsVn.AvaloniaDesktop/` và spike `spikes/ad-00b/GridLookupDock.Spike/` khi tạo Release publication cục bộ. Đây là increment **AD-10** độc lập về tooling; không cần chờ qualification AD-07B hay mở AD-09.

## Cơ sở và giới hạn

Framework-dependent publication không đóng gói .NET runtime vào mỗi thư mục output. RID `win-x64` chọn native assets Windows x64. Máy chạy phải có .NET 10 x64 tương thích; kiểm tra `dotnet --list-runtimes` và startup thực tế. SDK vẫn theo `global.json`, không thay pin trong increment này. Xem [Microsoft: deployment modes](https://learn.microsoft.com/en-us/dotnet/core/deploying/) và [dotnet publish](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-publish).

Runtime và spike đã khai báo ba `RuntimeIdentifiers`; lock của các library tham chiếu chỉ có graph `net10.0`. Giữ nguyên plural RID và lockfiles. Restore dùng cách hiện hữu, không truyền RID toàn cục xuống library; publish chọn RID và dùng graph đã restore. Cải tiến này giảm output publish và các bản sao/archive liên quan, không cam kết giảm NuGet cache hoặc toàn bộ `bin/obj`. Chưa có số đo trên laptop thì ghi `NOT_MEASURED`.

Các workflow, toolchain/package pins, contract corpus và nghiệp vụ giữ nguyên. Không áp profile tự động theo OS, hostname, môi trường CI hay cấu hình Release toàn repository. `Default` là không chọn profile, không phải một file `Default.pubxml` mới.

## Thực thi và bằng chứng

- Hai profile `.pubxml` được chọn tường minh; CLI vẫn truyền `-c Release -r win-x64 --self-contained false` để giá trị hiệu lực rõ ràng.
- Publish vào output mới, riêng theo SHA/lượt chạy. Không tái sử dụng thư mục self-contained cũ vì `dotnet publish` không bảo đảm xóa runtime files còn sót.
- Công cụ notices và runtime smoke có mode `framework-dependent` tường minh. Default tiếp tục là `self-contained`, giữ nguyên kiểm tra CI và AD-07A candidate.
- Evidence laptop ghi profile, deployment mode, SHA, RID, SDK, runtime được yêu cầu và runtime thực chạy, số file/bytes và kết quả scenario thực tế. Không dùng laptop FDD evidence để đóng gate self-contained, upgrade hoặc OS khác.
- `LOCAL VERIFIED` chỉ được ghi cho command/scenario thực sự chạy trên laptop; chưa chạy thì `NOT_RUN`. B vẫn `NOT_REQUESTED` khi chưa có yêu cầu trial sản phẩm riêng.

[Hướng dẫn chạy](../development/laptop-release.md) · [Kế hoạch](../superpowers/plans/2026-12-12-ad-10-laptop-winx64.md) · [Hồ sơ AD-10](../evidence/ad-10/README.md).

## Owner disposition — 2026-12-13

Owner phê duyệt phương án B thay Strict gate cho [PR #20](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20) tại `a505c8884f50bc341a9ff3f4f1e114fb157ab93c`. CI 12/13 PASS; Ubuntu replay backend pin FAIL với NU1903 (`Microsoft.Bcl.Cryptography 10.0.2`). Ngoại lệ một lần giới hạn AD-10 vì dependency nằm ngoài scope tooling, không phải miễn trừ security hay FULL_CI_PASS. CI Default, audit, pins và workflow giữ nguyên. [Owner acceptance](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/20#issuecomment-7664190348) · [Follow-up #21](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/issues/21).
