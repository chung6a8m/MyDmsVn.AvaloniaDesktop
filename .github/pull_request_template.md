## Mục tiêu và phạm vi

- Increment / issue:
- Vì sao cần thay đổi:
- Hành vi hoặc tài liệu thay đổi:
- Phần ngoài phạm vi / còn phụ thuộc:

## Baseline

- Base commit / HEAD đã kiểm tra:
- Backend source pin / artifact nếu có integration:
- Package / RID / OS thực tế nếu có binary:

## Kiểm chứng thực tế

| Lệnh hoặc tình huống | Môi trường / commit | Kết quả và số test thật | Evidence |
| --- | --- | --- | --- |
| `python tools/verify_repository.py` | | | |
| `git diff --check` | | | |

Thêm các gate áp dụng theo test policy. Ghi rõ NOT RUN / SKIPPED và lý do; 0 tests không phải PASS. Headless không chứng minh native IME/printing, source pin không chứng minh live HTTPS. Không kế thừa kết quả VPS cho client.

## LaptopNative nếu lượt này chạy trên laptop

- Execution mode / task (build, publish, SQL-free harness, live) hoặc N/A:
- Client source SHA / Backend product SHA / tools SHA nếu có:
- Publication: profile effective/import proof, Release/RID/SelfContained, lock và artifact hashes; build/harness ghi không áp dụng:
- Native SQL: expected/actual instance, engine/schema/fixture/role đã lọc; Dev/integration/B được tách; gate thiếu prerequisite:
- Commands và negative-routing evidence trong phạm vi runner không gọi Docker/Compose/WSL/Testcontainers; không secrets:
- Stop/Resume/state preservation nếu bị ảnh hưởng; CI Default giữ nguyên; Windows/native SQL chưa chạy ghi NOT_RUN:

## Review và tác động

- Review đã thực hiện / findings đã xử lý / phần còn lại:
- Contract, concurrency, write/recovery và data migration có bị ảnh hưởng không:
- License hoặc native dependency mới, nếu có:
- Hướng dẫn sử dụng / roadmap / acceptance evidence đã cập nhật:

B là NOT REQUESTED trừ khi Owner yêu cầu thử sản phẩm. Không dùng B thay cho gate A đang fail. PR này không tự cho phép mua license, phát hành ứng dụng hoặc deploy backend.
