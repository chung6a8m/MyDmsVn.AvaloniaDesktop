# Nguồn corpus backend

[Lock schema 2](../../backend-contract.lock.json) giữ pin `chung6a8m/MyDmsVn-Vps@2f7dcb5519c3eea231dc6d703a6630a061e51b96`. [Biên nhận nhập schema 1](../../contracts/backend/import-manifest.json) liệt kê 187 blob của tree `f4e22c9a659afacd56a8368bde79c013cc67f60f`. Mỗi dòng ghi repository, commit, source path, imported path, Git blob SHA-1, SHA-256 của bytes và độ dài.

| Nguồn | Số blob | Đối chiếu |
| --- | ---: | --- |
| WEB2 | 34 | Danh sách fixture trong manifest và blob của pin |
| WEB3 | 38 | 32 fixture hashes và một control hash |
| WEB4 | 48 | Danh sách fixture và 47 artifact hashes |
| WEB5 resolution | 41 | SHA-256 và độ dài của 40 file |
| WEB6 resend eligibility | 17 | Blob của pin. Profile này không có manifest upstream |
| Source và runbook | 9 | Route contract, registration, auth/boundary, master/security protocol, hai file test và recovery runbook |

Bốn file `.gitattributes` upstream được giữ nguyên bytes dưới `contracts/backend/provenance/attributes/<sourcePath>.upstream`. Mapping này ngăn Git áp dụng thiết lập newline upstream lên corpus đã đóng băng. Verifier kiểm tra thuộc tính `text: unset` cho toàn bộ corpus trong repository. Các `sourceBaseline` trong manifest upstream là lịch sử riêng của từng profile. Generator và mã C# upstream chỉ dùng để đọc.

## Kiểm tra trong checkout sạch

Tại root, chạy bằng Python 3.11+ và Git. Việc verify dùng lock và corpus đã commit, không cần bundle hay backend chạy.

```shell
python tools/import-backend-contract.py --verify --lock backend-contract.lock.json --output contracts/backend
python -m unittest discover -s tests/tooling -p test_import_backend_contract.py -v
git check-attr text -- contracts/backend/docs/contracts/web4-v1/fingerprint-vectors.json
```

## Tái lập từ bundle

Bước lấy nguồn có dùng mạng. Dùng thư mục `artifacts/source` mới hoặc một thư mục tạm tương đương. Thay giá trị pin chỉ trong một thay đổi đã review.

```powershell
New-Item -ItemType Directory -Force artifacts/source | Out-Null
git init --bare artifacts/source/backend-objects.git
git -C artifacts/source/backend-objects.git fetch --no-tags https://github.com/chung6a8m/MyDmsVn-Vps.git 2f7dcb5519c3eea231dc6d703a6630a061e51b96:refs/contracts/backend-pin
git -C artifacts/source/backend-objects.git bundle create ../backend-contract.bundle refs/contracts/backend-pin
python tools/import-backend-contract.py --bundle artifacts/source/backend-contract.bundle --lock backend-contract.lock.json --output contracts/backend
```

Importer làm việc offline trong Git database tạm. Nó kiểm tra bundle, full commit, `git fsck --strict`, các bootstrap reference hashes và upstream manifest trước khi đưa thư mục staging vào vị trí đích. Nếu đích đã tồn tại, importer xác minh corpus tại đó và giữ nguyên bytes. Để so một bản khác, dùng đường dẫn output mới. Exit code 2 báo input hoặc corpus bị từ chối.

Bundle dùng cho lần nhập AD-DEV-01 có SHA-256 `d3bdf2608edf3e8e453aa08f9541d74edfecd7a9efb398b6d7c314da3760955c`. [Parity 187 blob](../evidence/ad-dev-01/pin-parity.md). [Lịch sử AD-00A](https://github.com/chung6a8m/MyDmsVn.AvaloniaDesktop/blob/2dd1bb9b6aa41d810b9a763fa278d21a933d5194/docs/contracts/import-provenance.md) giữ provenance lần nhập đầu. Git có thể đóng gói cùng commit thành bundle với bytes khác. Importer in digest của bundle nó vừa đọc. Khi tái lập, nó dùng digest lịch sử từ lock cho trường `bundleSha256` của biên nhận, dựng lại các trường còn lại từ Git objects rồi so khớp SHA-256 của **toàn bộ biên nhận** với lock. Đổi một mapping, blob, độ dài hoặc tree sẽ làm kiểm tra này thất bại.

## Giấy phép tại pin

Giấy phép cấp cho corpus hoặc toàn repository ở pin này có trạng thái `NOT_FOUND`. Trong tree, importer tìm filename có `license`, `licence`, `copying` hoặc `notice` (không phân biệt hoa/thường). Cả bốn kết quả thuộc `vendor/MyDmsVn.WinFormsKit/` và được ghi kèm blob SHA trong `licenseFilesInTree` của biên nhận.

- `THIRD_PARTY_NOTICES.md`
- `licenses/MyDmsVn.BootstrapSourceGrid.LICENSE.txt`
- `licenses/SourceGrid.LICENSE.txt`
- `vendor/sourcegrid/SourceGrid/SourceGrid.License.txt`

Các notice của WinFormsKit/SourceGrid chỉ áp dụng theo phạm vi của chúng. Quyền phân phối lại corpus cần được xác định riêng trước khi đóng gói để phân phối. Inventory bốn license blob ở AD-11 khớp AD-00A.
