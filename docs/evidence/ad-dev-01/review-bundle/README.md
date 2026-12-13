# Bundle rà soát độc lập AD-DEV-01

Bundle xử lý [F23-01](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/pull/23#discussion_r4904429494) bằng receipt từ lượt laptop đã chạy Client `33f17261be42dcd067302658034fe65b00f5ff08` và Backend product/tools `2f7dcb5519c3eea231dc6d703a6630a061e51b96`. Kết quả giữ nguyên thời điểm và SHA của lượt chạy gốc. Một lần đọc Oracle bổ sung được ghi riêng.

| Thành phần | Đối chiếu |
| --- | --- |
| [Manifest](manifest.json) | SHA-256 các file xuất và raw receipt gốc, Client source, product pin, tools SHA và Git tree. Source helper dùng LF khi tính hash để đối chiếu từ Git blob hoặc Windows checkout. |
| [Router](router-commands.json) | Command, CWD, exit code và thời gian của các bước trực tiếp có liên quan. Dùng alias đường dẫn cho checkout và private config. |
| [Provider và Oracle](provider-receipts.json) | Build preflight, Host profile/lock/assets, fixture binding và thứ tự đủ 12 case. Report gốc của provider ghi `Oracle` và `OracleAfterRestart` PASS. [Provider tại exact tools SHA](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/scripts/tests/Test-LaptopDevSql.ps1#L119-L137) chỉ ghi PASS sau khi kiểm một dòng khớp. [ObserveSale tại exact tools SHA](https://github.com/chung6a8m/MyDmsVn-Vps/blob/2f7dcb5519c3eea231dc6d703a6630a061e51b96/tools/MyDmsVn.LaptopDev.SqlFixture/Program.cs#L77-L94) xác minh quyền SELECT-only trước truy vấn. |
| [Lifecycle](host-lifecycle.json) | Bốn READY receipt, hai từ provider smoke và hai từ lượt Stop/Resume bổ sung. So sánh cùng DB, thời điểm tạo DB, epoch, origin, publication hash và fixture hash với Integration preflight. Alias các process khác nhau. [Helper Stop/Resume](verify-stop-resume.ps1) chứa kiểm tra launch ownership, Stop cuối, runtime thực và SQL service PID bất biến. |
| [Client state](client-state.json) | Hai smoke receipt của apphost FDD và hai state receipt seed/read. Payload draft và định danh pending dùng hash/alias. So sánh cùng scope, epoch, pending fence, 0 HTTP request và SHA-256 của hai SQLite DB. [Helper state](client-state-lifecycle.py). |

Report gốc chỉ lưu case status cho hai lần đọc Oracle, vì provider dùng kết quả `matchingRows` trong bộ nhớ. [Lượt đọc bổ sung](verify-retained-oracle.ps1) xác minh publication/fixture seal và danh tính DB từ đúng fixture còn giữ, tìm một sale synthetic, rồi chạy `ObserveSale` qua cùng SELECT-only principal. Receipt ghi `matchingRows=1` và exit 0. Lượt bổ sung chỉ đọc fixture, không chạy lại Create/Migrate/Seed hay lifecycle.

Chạy từ repository root để kiểm tra hash bundle, nguồn, command outcomes và các liên kết receipt:

```sh
python docs/evidence/ad-dev-01/review-bundle/verify-bundle.py
```

Các alias được dùng nhất quán giữa provider, Host readiness và Client state. Manifest cũng thay tên file READY chứa launch token bằng alias. Raw input SHA-256 đối chiếu với [receipt đã lọc tại closeout](../native-audit-verification.json). File gốc vẫn nằm ở laptop. Config private, SQL connection strings, token, certificate, seal và SQLite DB nằm ngoài bundle. B NOT_REQUESTED.
