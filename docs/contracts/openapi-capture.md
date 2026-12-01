# Capture OpenAPI từ backend Development

Trạng thái hiện tại là `NOT_CAPTURED`. Checkout có inventory từ [source đã pin](../../contracts/captures/routes/native-route-inventory.json). Để xác nhận live, cần một origin HTTPS Development dùng dữ liệu synthetic, certificate được máy capture tin cậy và evidence xác định build đang phục vụ chính origin đó.

## Chuẩn bị evidence

Lấy `artifacts/source/backend-build.json` từ quy trình build/khởi động của instance. Người chuẩn bị instance đối chiếu digest của artifact đang chạy và commit nguồn với lock. Script chỉ kiểm tính nhất quán của evidence được cung cấp. Không suy ra build identity từ việc endpoint trả 200.

| Field | Giá trị cần có |
| --- | --- |
| `origin` | HTTPS origin của instance, kể cả port riêng |
| `environment`, `syntheticData` | `Development` và boolean `true` |
| `backendCommit` | Full SHA của build, khớp source lock |
| `artifactSha256` | 64 chữ số hex thường của artifact thực tế |
| `flags` | Object chứa các boolean đã quan sát từ cấu hình build đang chạy. Tên được phép là `desktopApiEnabled`, `web4Enabled`, `web5Enabled`, `web6Enabled`, `masterWriteRequired`, `catalogRowversion`. |

## Capture và review

Chạy ở root. Thay origin ví dụ bằng origin ghi trong evidence. Tool dùng GET với TLS verification, từ chối redirect và chỉ ghi vào thư mục capture mới.

```sh
python tools/capture-openapi.py --base-url https://localhost:7243 --backend-evidence artifacts/source/backend-build.json --output contracts/captures/openapi
python tools/verify-route-inventory.py --source contracts/backend/src/MyDmsVn.Server.AspNetCoreHost/Composition/NativeRouteContract.cs --openapi contracts/captures/openapi/v1-native.json --expected-count 57
```

Đối chiếu 57 cặp trên v1/v2/v3 cùng thứ tự route khai báo trong inventory nguồn. Khi có chênh lệch, kiểm tra profile và build. Review nội dung schema trước khi commit. Sau khi đối chiếu đạt, commit document nguyên bytes cùng `capture-manifest.json` và cập nhật `openApi` trong source lock. Đặt `status=CAPTURED`, lấy `capturedAt` và `sha256` từ manifest, dùng `artifactSha256` cho `backendArtifact` và đặt `localPath=contracts/captures/openapi/v1-native.json`. CI xác minh lại hash và tập method/path từ checkout.
