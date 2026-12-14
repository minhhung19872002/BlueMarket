# Vận hành — Chợ Tết Công đoàn 2027

Tài liệu cho đơn vị vận hành (spec mục 10, 13.6). Cài đặt và chạy bằng Docker Compose, biến môi trường, sao lưu trên
một máy: [04-cai-dat-van-hanh.md](04-cai-dat-van-hanh.md). Tài liệu này nói thêm về Kubernetes, chuyển giữa profile
**Cao điểm** và **Thường**, giám sát và cảnh báo, sao lưu khi chạy trên cloud, chuyển sang trung tâm dữ liệu dự phòng (DR)
và xử lý sự cố.

Kiến trúc: [KIEN_TRUC.md](KIEN_TRUC.md). An toàn thông tin: [ATTT_CAP_DO_2.md](ATTT_CAP_DO_2.md).

## 1. Triển khai lên Kubernetes (Helm)

Chart nằm ở `deploy/helm/chotet`. PostgreSQL (FEP ở production), Redis và kho tệp S3 dùng dịch vụ quản lý của nhà cung
cấp cloud, nối qua mạng riêng. Chart chạy API, ba SPA (người mua, người bán, quản trị), gateway Nginx, Meilisearch và
dịch vụ tìm kiếm theo ảnh.

1. Tạo namespace và Secret. Bí mật không bao giờ nằm trong tệp values:
   ```bash
   kubectl create namespace chotet
   kubectl -n chotet create secret generic chotet-secrets \
     --from-literal=SH_DB_PASSWORD=... --from-literal=SH_JWT_SECRET=... --from-literal=SH_DATA_KEY=... \
     --from-literal=SH_MINIO_ACCESS_KEY=... --from-literal=SH_MINIO_SECRET_KEY=... \
     --from-literal=SH_MEILI_MASTER_KEY=... --from-literal=SH_IMAGE_SEARCH_KEY=... --from-literal=SH_SMTP_PASSWORD=...
   kubectl -n chotet create secret tls chotet-tls --cert=fullchain.pem --key=privkey.pem
   ```
   Khoá API SMS, cổng thanh toán và captcha được nhập trên giao diện Quản trị → Cấu hình hệ thống. Chúng được lưu mã hoá
   AES-256 (ATTT 4.4).
2. Chép `deploy/helm/chotet/values.yaml` thành tệp riêng của môi trường (ví dụ `values-prod.yaml`, **không** commit nếu
   có địa chỉ nội bộ). Đặt `imageRegistry`, `imageTag`, `config.SH_DB_HOST`, `SH_REDIS_URL`, `SH_MINIO_ENDPOINT`,
   `SH_MEDIA_PUBLIC_URL`, `ingress.host`, và `api.backups.storageClass` (lớp lưu trữ ReadWriteMany).
3. Cài đặt hoặc cập nhật. Gateway dùng **đúng tệp** của bản Compose, nhận qua `--set-file`, không có bản sao:
   ```bash
   helm upgrade --install chotet deploy/helm/chotet -n chotet \
     -f deploy/helm/chotet/values.yaml -f values-prod.yaml -f deploy/helm/chotet/values-normal.yaml \
     --set-file gateway.conf=deploy/nginx/gateway.conf --set-file gateway.mainConf=deploy/nginx/nginx.conf \
     --set-file gateway.securityHeaders=deploy/nginx/security-headers.inc
   kubectl -n chotet rollout status deploy/api
   ```
4. Migration CSDL và dữ liệu khởi tạo chạy khi API khởi động, dưới một *advisory lock* của PostgreSQL: chỉ một bản chạy
   migration, các bản khác chờ (`startupProbe` cho phép tới 10 phút). Không cần Job migration riêng.
5. Quay lui: `helm rollback chotet <revision>`. Danh sách revision: `helm history chotet -n chotet`.

| Thành phần | Kiểu | Ghi chú |
|---|---|---|
| `api` | Deployment + HPA + PDB | Stateless (JWT, khoá Data Protection và cache trong Redis). Hangfire chạy trên mọi bản, khoá việc bằng PostgreSQL. `/metrics` chỉ mở trong cluster. Chạy bằng user không phải root (UID 1654) |
| `gateway` | Deployment + HPA + PDB | Nginx từ `deploy/nginx/gateway.conf`. Resolver và tên dịch vụ được chart thay sang DNS của cluster |
| `web`, `seller`, `admin` | Deployment + PDB | Tệp tĩnh |
| `meilisearch` | StatefulSet | Chỉ mục tìm kiếm. Mất dữ liệu cũng không sao: API tự dựng lại khi số tài liệu lệch với CSDL |
| `image-search` | StatefulSet (1 bản) | CLIP + FAISS, chỉ mục trên PVC. Dựng lại: `POST /api/admin/search/image-reindex` bằng tài khoản quản trị (chưa có nút trên giao diện) |
| `api-backups` | PVC ReadWriteMany | Bản sao lưu `sys.backup` và tệp xuất bàn giao. Bản API nào cũng tải về được |

## 1b. Môi trường demo `bluemarket.bluestar.com.vn` (VM dùng chung)

- Triển khai **tự động khi CI xanh** trên một lần push vào `chotet-congdoan-2027` (không bước duyệt — chủ repo quyết định 14/12/2026);
  deploy đúng commit CI vừa thử. CI đỏ, bị huỷ hoặc là pull request thì không deploy. Vẫn chạy tay được: Actions → **Deploy** →
  Run workflow (`gh workflow run deploy.yml --ref chotet-congdoan-2027`).
- Image `api`, `web`, `seller`, `admin` **build trên GitHub Actions**, đẩy lên `ghcr.io/minhhung19872002/bluemarket-<svc>:<sha>`.
  VM **không build** (máy dùng chung, thiếu RAM): chỉ kéo image, gắn lại tên `bluemarket/<svc>:latest`, rồi `up -d --no-build`.
- Phía VM là `deploy/vm/bluemarket-deploy.sh`, cài **bản sao** ở `~/apps/bluemarket-deploy.sh`; khoá deploy trong
  `~/.ssh/authorized_keys` bị ghim vào bản sao đó (`restrict,command=…`), chỉ nhận `<sha> pull`. Sửa script trong repo thì
  phải chép lại bản sao lên VM — commit không đổi được lệnh khoá chạy.
- Mỗi lần: lấy `docker-compose.yml` + `deploy/` của đúng commit, kéo image (lỗi thì dừng, site chưa đổi gì), **sao lưu CSDL**
  `~/apps/bluemarket/backups/predeploy-<sha>-<giờ>.dump` (giữ 5 bản gần nhất), đổi tệp + image, khởi động lại
  api / web / seller / admin / nginx, chờ `/health/ready`. Giữ nguyên `.env`, `seed-accounts.txt`, mọi volume (dữ liệu demo).
- Quay lại bản trước: `deploy.previous/` (thư mục `deploy/` cũ, `docker-compose.yml.base` là tệp compose cũ) và bản dump trước
  triển khai; hoặc chạy lại workflow Deploy trên commit cũ.
- Secret của environment `production` (chỉ nhánh `chotet-congdoan-2027`): `SSH_HOST`, `SSH_USER`, `SSH_PRIVATE_KEY`, `SSH_KNOWN_HOSTS`.

## 2. Profile Cao điểm / Thường

HSMT yêu cầu "tùy chỉnh số node tối thiểu / tối đa khi scale". Mỗi profile là một tệp values:

| | Thường (`values-normal.yaml`) | Cao điểm (`values-peak.yaml`) |
|---|---|---|
| API | 2 → 4 bản (HPA CPU 65 %) | 6 → 12 bản (HPA CPU 60 %), PDB tối thiểu 4 |
| Gateway | 2 → 4 | 4 → 8 |
| Người mua (web) | 2 | 4 |
| Pool kết nối / bản API | 60 | 40 (12 × 40 = 480 kết nối) |

Chuyển profile, khoảng **2 tuần trước** khi mở bán và sau khi kết thúc tháng cao điểm:
```bash
helm upgrade chotet deploy/helm/chotet -n chotet --reuse-values -f deploy/helm/chotet/values-peak.yaml \
  --set-file gateway.conf=deploy/nginx/gateway.conf --set-file gateway.mainConf=deploy/nginx/nginx.conf --set-file gateway.securityHeaders=deploy/nginx/security-headers.inc
kubectl -n chotet get hpa
```
Trước khi bật Cao điểm, kiểm tra ba điều:
- `max_connections` của CSDL (hoặc PgBouncer) lớn hơn số bản API tối đa × `SH_DB_MAX_POOL` + 20.
- Node pool của cluster tự giãn (cluster autoscaler) đủ cho 12 bản API (12 × 2 CPU giới hạn).
- Gói SMS còn đủ tin: xem Quản trị → Giám sát SMS.

Nếu Compose chạy trên VM thay vì K8s: `docker compose ... up -d --scale api=N` (gateway tự cân bằng theo DNS của Docker).
Khi đó: bỏ cổng host của `api` (chỉ đi qua gateway), đặt `SH_DB_MAX_POOL` sao cho N × pool < `max_connections` của Postgres
(200 trong compose — vượt thì DB từ chối kết nối, API trả 500), và bật `SH_OUTPUT_CACHE_SECONDS=30` như production.

## 3. Kiểm thử tải (k6)

| Kịch bản | Tệp | Mục tiêu |
|---|---|---|
| Cao điểm (spec 2.5): trang chủ, tìm kiếm, chi tiết, thêm giỏ, đặt hàng, gửi OTP | `e2e/load/peak.js` | 500 đọc/s, OTP 50–200/s; lỗi < 1 %, p95 đọc < 500 ms, giỏ < 800 ms, đặt hàng < 3 s, OTP < 1 s |
| Flash Sale 1.000 người cùng lúc | `e2e/load/flash-sale.js` | Không bán vượt, p95 đặt hàng < 3 s |
| Danh mục 1 triệu sản phẩm | `e2e/load/perf.js` | Tìm kiếm < 500 ms, sản phẩm / danh mục < 300 ms |

Cách chạy và các biến (`READ_RPS`, `OTP_RPS`, `ORDER_RPS`, `USERS`, `DURATION`) ghi ở đầu mỗi tệp. Chạy k6 **bên trong
mạng của stack** để mọi người dùng ảo không bị gom chung một IP ở gateway, và mở Grafana trong lúc chạy. Không chạy tải
lên môi trường production đang bán.

**Kết quả đo (09/12/2026, docker-compose trên một máy 16 luồng, 2 bản API sau gateway, cache như production):**

| Lượt | Thông lượng | p95 đọc | p95 giỏ | p95 đặt hàng | p95 OTP | Lỗi |
|---|---|---|---|---|---|---|
| Tải mặc định spec (500 đọc/s, OTP 50/s), 2 phút | 547 req/s | 5,7 ms | 42 ms | 126 ms | 16 ms | 0,03 % |
| Như trên, OTP 200/s, 1 phút | 665 req/s | 8,4 ms | 55 ms | 146 ms | 22 ms | 0,07 % |

Hai điều phát hiện khi đo, đã xử lý: (1) gateway nginx với mặc định 1.024 kết nối / worker hết kết nối ở tải cao và tự trả 500
→ dùng `deploy/nginx/nginx.conf` (16.384); Helm truyền bằng `--set-file gateway.mainConf=deploy/nginx/nginx.conf`.
(2) Tắt output cache (mặc định của stack dev) thì mọi lượt đọc chạm Postgres — một bản API chỉ ~180 req/s, CSDL ăn ~10 lõi CPU.

## 4. Giám sát và cảnh báo

- Compose: `docker compose -f docker-compose.yml -f docker-compose.monitoring.yml up -d`. Grafana ở `127.0.0.1:13000`,
  mật khẩu đặt trong `SH_GRAFANA_PASSWORD`. Prometheus ở `127.0.0.1:19090`.
- Kubernetes: dùng Prometheus / Grafana / Loki của cluster. Có Prometheus Operator thì bật `serviceMonitor.enabled`, nếu
  không thì Prometheus đọc các annotation `prometheus.io/*` của pod API. Nạp `deploy/monitoring/alerts.yml` làm
  PrometheusRule và import dashboard `deploy/monitoring/grafana/dashboards/chotet-overview.json`.
- Log có cấu trúc: đặt `SH_LOKI_URL` (Serilog → Loki, nhãn `app=chotet-api`). Trace: đặt `SH_OTLP_ENDPOINT` (OpenTelemetry → Tempo / Jaeger).

Dashboard **"Chợ Tết Công đoàn — Tổng quan vận hành"** gồm: RPS, độ trễ p95 / p99, lỗi 5xx, đơn hàng / phút theo hình
thức thanh toán, OTP / phút (phát hành và bị chặn), độ trễ gửi SMS p95, kết nối PostgreSQL, các endpoint chậm nhất, log lỗi.

Số đo nghiệp vụ trên `/metrics`. Không dùng số điện thoại hay IP làm nhãn:

| Số đo | Ý nghĩa |
|---|---|
| `http_request_duration_seconds` | Thời gian, mã trạng thái theo endpoint |
| `shophub_orders_placed_total{payment}` | Đơn đã đặt |
| `shophub_otp_issued_total{purpose}` / `shophub_otp_rejected_total{reason}` | OTP phát hành / bị hạn mức chặn |
| `shophub_sms_sent_total{purpose,outcome}`, `shophub_sms_send_seconds` | Tin SMS gửi đi, độ trễ gửi tới nhà mạng |
| `npgsql_db_client_connections_*` | Pool kết nối CSDL |

### 4.1 Nhật ký CSDL, máy chủ và tài khoản vận hành (HSMT 3.1)

HSMT: đơn vị vận hành không được truy cập dữ liệu của TLĐ; TLĐ tra cứu được log máy chủ, CSDL, phần mềm.

**Tài khoản CSDL cho người vận hành** — mỗi người một tài khoản, không dùng tài khoản của ứng dụng (`SH_DB_USER`):

```bash
psql "host=<db> dbname=chotet user=postgres" -v ops_user=nguyenvana -v ops_password='<≥ 16 ký tự>' \
     -v app_user=chotet -f deploy/db/create-ops-user.sql
```

- Quyền: `LOGIN`, `CONNECT`, `pg_monitor` (xem `pg_stat_activity`, `pg_stat_statements`), `pg_signal_backend` (huỷ câu
  truy vấn treo). **Không** có quyền gì trên các schema nghiệp vụ. Chạy lại = đổi mật khẩu.
- Có extension `pgaudit` (`shared_preload_libraries = 'pgaudit'`): người vận hành `pgaudit.log = 'read, write, ddl, role'`
  kèm tham số; tài khoản ứng dụng `none` (đã có nhật ký phần mềm). Không có pgaudit: dự phòng
  `ALTER ROLE … SET log_statement = 'all'`. Kiểm tra bằng `deploy/db/check-compat.sql`.
- Máy chủ CSDL cần `log_line_prefix` có `user=%u` (compose đã đặt `%m [%p] user=%u db=%d app=%a client=%h`),
  `log_connections`, `log_disconnections`, `log_statement=ddl`. FEP / CSDL dịch vụ: đặt các tham số này ở nhà cung cấp và
  cho log đẩy về Loki với nhãn `source="db"`.
- Mật khẩu `postgres` (superuser) do TLĐ giữ; người vận hành chỉ dùng tài khoản riêng.

**Gom log (Grafana Alloy)** — `docker-compose.monitoring.yml` có service `alloy` (`deploy/monitoring/alloy/config.alloy`):
log container `postgres` → `source=db`, `gateway`/`nginx` → `source=gateway`, `worker`/`image-search` → `source=app`;
journal `sshd`/`sudo`/`su`/`systemd-logind` và `/var/log/auth.log` → `source=host`. API tự đẩy (`source=app`). Alloy che
`token=`, `ticket=`, `otp=`, `password=` và số điện thoại trước khi gửi. Kubernetes: `--set logCollector.enabled=true`
(DaemonSet, `logCollector.lokiPushUrl`) và đặt `config.SH_LOKI_URL`. Nginx không ghi query string, kể cả trong referer.

**Màn "Nhật ký hệ thống"** đọc Loki ở `SH_LOKI_QUERY_URL` (mặc định `SH_LOKI_URL`); thiếu cả hai thì tab CSDL / Máy chủ
báo "chưa cấu hình".

**Grafana cho TLĐ** — service một lần `grafana-users` tạo / đặt lại tài khoản Viewer `SH_GRAFANA_TLD_USER` (mặc định
`tld`), mật khẩu `SH_GRAFANA_TLD_PASSWORD` (≥ 12 ký tự, trong `.env`), mỗi lần chạy stack giám sát. Viewer chỉ xem
dashboard (`GF_USERS_VIEWERS_CAN_EDIT=false`), gồm dashboard "Chợ Tết Công đoàn — Nhật ký" (`chotet-logs.json`).

**Truy cập khẩn cấp** — kỹ thuật vận hành (`TECH_OPS`) cần xem dữ liệu nghiệp vụ: xin ở `/admin/truy-cap-khan-cap`, TLĐ
duyệt, tối đa 4 giờ, tự hết hạn (job `iam.break-glass-expiry`, lịch `JOB.BREAK_GLASS_EXPIRY_CRON`, mặc định 5 phút; quyền
còn được kiểm tra ở mỗi request nên hết hạn là mất ngay).

## 5. Xử lý sự cố theo cảnh báo

| Cảnh báo | Kiểm tra | Xử lý |
|---|---|---|
| `ApiDown` | `kubectl -n chotet get pods`, `kubectl logs deploy/api` | Pod khởi động lỗi: thường do thiếu biến trong Secret hoặc không nối được CSDL (log ghi rõ). `kubectl rollout undo deploy/api` nếu vừa triển khai |
| `HighErrorRate` | Panel log lỗi (Loki), Quản trị → Nhật ký hệ thống | Lỗi do CSDL thì xem `DbPoolExhausted`. Lỗi do một bản phát hành thì quay lui `helm rollback` |
| `HighLatencyP95` | Panel "Top endpoint chậm", `pg_stat_statements` | Tăng `minReplicas` của API. Truy vấn chậm thì xem kế hoạch truy vấn, đặc biệt các báo cáo chạy giờ cao điểm |
| `DbPoolExhausted` | Panel "Kết nối PostgreSQL", `pg_stat_activity` | Giao dịch treo: huỷ bằng `pg_terminate_backend`. Thiếu kết nối: tăng `max_connections` hoặc đặt PgBouncer, **không** tăng pool từng bản vượt tổng |
| `OtpAbuseSuspected` | Quản trị → Giám sát SMS (tra theo SĐT), Nhật ký (IP) | Siết hạn mức OTP / IP ở Chính sách bảo mật, bật captcha nếu đang tắt, chặn IP nguồn ở ingress / WAF (`nginx.ingress.kubernetes.io/denylist-source-range`) |
| `OtpSpike` | Giám sát SMS → số tin còn lại của gói | Báo chủ đầu tư nếu sắp hết gói 600.000 tin. Hoãn chiến dịch SMS hàng loạt |
| `SmsFailures`, `SmsSlow` | Giám sát SMS → trạng thái theo nhà cung cấp | Chuyển nhà cung cấp dự phòng ở Cấu hình hệ thống → SMS. Báo nhà mạng |

Các lệnh chẩn đoán khác (hàng đợi outbox, việc nền, Meilisearch): mục "Chẩn đoán" trong [04](04-cai-dat-van-hanh.md#chẩn-đoán).

## 6. Sao lưu

| Dữ liệu | Cách sao lưu | Giữ |
|---|---|---|
| CSDL (FEP / PostgreSQL quản lý) | Snapshot hằng ngày và lưu WAL liên tục (khôi phục về một thời điểm, PITR) của dịch vụ CSDL, cấu hình bên nhà cung cấp | Theo hợp đồng, tối thiểu 30 ngày |
| CSDL (bản logic) | Việc nền `sys.backup`: `pg_dump -Fc` lúc 02:30 vào PVC `api-backups`, kiểm tra bằng `pg_restore --list` | 14 bản (`BACKUP.KEEP_COUNT`) |
| Ảnh, hồ sơ pháp lý (S3 / MinIO) | Bật versioning và sao chép sang vùng / trung tâm dữ liệu dự phòng. Trên VM: dịch vụ `backup-files` (`mc mirror`) | Theo hợp đồng |
| Chỉ mục Meilisearch, FAISS | Không cần sao lưu: dựng lại từ CSDL | — |
| Secret, values của môi trường | Kho bí mật của đơn vị vận hành (không đặt trong git) | — |

Chép thư mục `api-backups` ra ngoài cluster hằng ngày, chẳng hạn bằng một CronJob `rclone` hoặc `mc mirror` sang kho
khác vùng. Bản sao lưu nằm cùng chỗ với dữ liệu thì không chống được sự cố hạ tầng.

Diễn tập khôi phục **mỗi tháng** và trước mùa cao điểm. Dùng `deploy/scripts/backup-drill.sh` (Compose) hoặc khôi phục
một bản dump vào CSDL tạm rồi so số đơn, số tài khoản, tổng tiền:
```bash
kubectl -n chotet cp api-<pod>:/backups/db/<tệp>.dump ./drill.dump
pg_restore --list drill.dump > /dev/null && createdb -h <db> chotet_drill && pg_restore -h <db> -d chotet_drill --no-owner drill.dump
```

## 7. Chuyển sang trung tâm dữ liệu dự phòng (DR runbook)

Mục tiêu đề xuất: **RPO ≤ 15 phút** (WAL được chuyển liên tục), **RTO ≤ 2 giờ**. Chờ chủ đầu tư xác nhận (Q33).

Chuẩn bị sẵn ở trung tâm dự phòng:
- Bản sao CSDL nhận WAL (standby).
- Bucket S3 sao chép liên tục.
- Cluster K8s đã cài chart với `api.autoscaling.minReplicas: 0`, hoặc chưa cài chart nhưng đã có Secret và values.
- Image ở registry mà cả hai nơi đều truy cập được.

Các bước khi trung tâm chính mất hẳn:
1. **Quyết định chuyển**: trưởng ca vận hành báo TLĐ, ghi lại thời điểm. Nếu trung tâm chính chỉ lỗi một phần, ưu tiên
   khắc phục tại chỗ.
2. **Ngăn ghi hai nơi**: nếu còn truy cập được trung tâm chính, scale API ở đó về 0 (`kubectl scale deploy/api --replicas=0`).
3. **Nâng CSDL dự phòng** thành primary (`pg_promote()` hoặc thao tác "promote" của dịch vụ CSDL). Ghi lại LSN / thời điểm
   cuối cùng nhận được để báo mức mất dữ liệu.
4. **Trỏ cấu hình**: ở values của trung tâm dự phòng, đặt `SH_DB_HOST`, `SH_REDIS_URL` (Redis mới, rỗng cũng được: chỉ
   chứa cache, phiên SignalR, bộ đếm) và `SH_MINIO_ENDPOINT` của bucket bản sao. Chạy `helm upgrade --install` với profile phù hợp.
5. **Chờ sẵn sàng**: `kubectl rollout status deploy/api`, sau đó gọi `/health/ready` qua gateway. Meilisearch và chỉ mục ảnh tự dựng lại.
6. **Chuyển DNS** của tên miền sang IP ingress của trung tâm dự phòng (TTL nên để 300 s từ trước).
7. **Kiểm tra nghiệp vụ**:
   - Đăng nhập được, gửi được OTP (tin về máy thật).
   - Đặt một đơn COD thử rồi huỷ.
   - Quản trị xem được đơn mới nhất trước sự cố.
   - Nhận đủ tồn kho Flash Sale (bộ đếm trong Redis được nạp lại từ CSDL).
8. **Thông báo** cho đoàn viên và người bán (banner trang chủ, SMS tuỳ mức độ) nếu có khoảng thời gian dữ liệu bị mất.
   Đối soát các đơn và giao dịch e-voucher trong khoảng đó bằng nhật ký SMS và nhật ký hệ thống.
9. **Quay về**: dựng lại trung tâm chính làm standby của trung tâm dự phòng, rồi chuyển ngược vào giờ thấp điểm, theo
   các bước 2–7.

## 8. Danh sách kiểm tra trước tháng cao điểm

- [ ] Đã bật profile Cao điểm, HPA ở mức tối thiểu 6 bản API. Cluster autoscaler đã thử giãn được.
- [ ] Đã chạy `e2e/load/peak.js` trên môi trường staging cùng cấu hình và đạt các ngưỡng ở mục 3.
- [ ] Diễn tập khôi phục trong tháng đạt (số liệu khớp).
- [ ] Prometheus nhận dữ liệu và Alertmanager gửi được tin thử tới kênh trực.
- [ ] Gói SMS còn đủ tin cho dự báo, nhà cung cấp dự phòng đã cấu hình và đã thử.
- [ ] Captcha đang bật, hạn mức OTP theo SĐT / IP / toàn hệ thống đúng chính sách.
- [ ] Danh sách IP quản trị (ATTT 2.2) đúng nhân sự trực.
- [ ] Lịch trực 24/7 và đầu mối liên hệ của nhà cung cấp cloud, nhà mạng SMS, TLĐ đã cập nhật.
- [ ] Đã kiểm tra lại các mục ở [09-kiem-tra-truoc-mo-ban.md](09-kiem-tra-truoc-mo-ban.md).
