# Kiến trúc — Chợ Tết Công đoàn 2027

Hệ thống là bản fork của ShopHub (sàn TMĐT đa cửa hàng), mở rộng theo Chương V HSMT. Quyết định kỹ thuật gốc:
[00-quyet-dinh-ky-thuat.md](00-quyet-dinh-ky-thuat.md). Vận hành: [VAN_HANH.md](VAN_HANH.md).

## 1. Thành phần

```mermaid
flowchart LR
  subgraph Clients["Người dùng"]
    B["Trình duyệt<br/>người mua / người bán / quản trị"]
    M["App iOS / Android<br/>(Expo React Native)"]
  end

  subgraph Edge["Biên"]
    ING["Ingress / LB<br/>TLS 1.2+, HSTS"]
    GW["Gateway Nginx<br/>định tuyến, giới hạn tốc độ,<br/>security headers, gzip"]
  end

  subgraph App["Ứng dụng (Kubernetes)"]
    WEB["web — SPA người mua<br/>React + Vite"]
    SEL["seller — SPA người bán"]
    ADM["admin — SPA quản trị + CRM"]
    API["API .NET 8<br/>REST /api, SignalR /hubs,<br/>Hangfire jobs, outbox"]
    MEI["Meilisearch<br/>tìm kiếm sản phẩm"]
    IMG["image-search<br/>FastAPI + CLIP + FAISS"]
  end

  subgraph Data["Dịch vụ dữ liệu (quản lý bởi cloud, mạng riêng)"]
    PG[("PostgreSQL 16 / FEP")]
    RD[("Redis 7")]
    S3[("S3 / MinIO<br/>ảnh, hồ sơ")]
  end

  subgraph Ext["Bên ngoài"]
    SMS["Nhà cung cấp SMS<br/>(eSMS, ... — ISmsProvider)"]
    SMTP["SMTP"]
    FCM["FCM / APNs<br/>(Expo push)"]
    CAP["Captcha<br/>(Turnstile / reCAPTCHA)"]
  end

  subgraph Obs["Giám sát"]
    PROM["Prometheus + Alertmanager"]
    GRA["Grafana"]
    LOKI["Loki"]
  end

  B --> ING --> GW
  M --> ING
  GW -->|"/"| WEB
  GW -->|"/seller"| SEL
  GW -->|"/admin"| ADM
  GW -->|"/api, /hubs"| API
  GW -->|"/s3 (ảnh công khai)"| S3
  API --> PG
  API --> RD
  API --> S3
  API --> MEI
  API --> IMG
  IMG -->|"tải ảnh sản phẩm"| S3
  API --> SMS
  API --> SMTP
  API --> FCM
  API --> CAP
  PROM -->|"/metrics"| API
  API -->|"log"| LOKI
  GRA --> PROM
  GRA --> LOKI
```

| Thành phần | Công nghệ | Vai trò |
|---|---|---|
| API | .NET 8, ASP.NET Core, EF Core 8 + Npgsql, MediatR, FluentValidation | Mọi nghiệp vụ, Clean Architecture: `ShopHub.Domain` → `Application` → `Infrastructure` → `Api` |
| Việc nền | Hangfire (lưu trên PostgreSQL), chạy trong tiến trình API | Import 300.000 đoàn viên, báo cáo, sao lưu, xuất dữ liệu bàn giao, chiến dịch CRM, lập chỉ mục ảnh |
| Outbox | Bảng `sys.outbox` + bộ phát | Gửi SMS / email / push, đồng bộ chỉ mục tìm kiếm *sau khi* giao dịch ghi xong (không mất tin, không gửi khi giao dịch bị huỷ) |
| Realtime | SignalR (backplane Redis) | Chat với shop, thông báo đơn hàng |
| Web | React 18 + TypeScript + Vite, React Query | 3 SPA: người mua (`web`), người bán (`seller`), quản trị (`admin`) |
| Mobile | Expo SDK, Expo Router, React Query | App người mua dùng chung API và kiểu dữ liệu với web (`mobile/`) |
| Tìm kiếm | Meilisearch (dự phòng: PostgreSQL `unaccent` + `pg_trgm`) | Tìm không dấu, sửa lỗi gõ, gợi ý |
| Tìm theo ảnh | Python 3.12, FastAPI, open_clip ViT-B/32, FAISS | Vector lưu trong tệp FAISS, không dùng pgvector (spec 2.4) |
| Cache / khoá / bộ đếm | Redis | Output cache trang công khai, tồn kho Flash Sale (Lua nguyên tử), HyperLogLog lượt truy cập, khoá Data Protection |

## 2. Luồng chính

### Thanh toán bằng e-voucher Công đoàn (UC52, spec 7.1)

```mermaid
sequenceDiagram
  actor DV as Đoàn viên
  participant W as Web / App
  participant A as API
  participant DB as PostgreSQL
  participant O as Outbox
  participant S as Nhà cung cấp SMS
  DV->>W: Chọn e-voucher ở bước thanh toán
  W->>A: POST /api/account/gift-vouchers/otp
  A->>DB: Ghi OTP (băm), kiểm hạn mức SĐT / IP / toàn hệ thống
  A->>O: Xếp tin SMS (cùng giao dịch)
  O->>S: Gửi OTP tới SĐT chủ voucher
  DV->>W: Nhập mã OTP
  W->>A: POST /api/account/gift-vouchers/otp/verify
  A-->>W: Vé xác thực dùng một lần
  W->>A: POST /api/checkout (Idempotency-Key, vé xác thực)
  A->>DB: Kiểm vé, khoá dòng voucher (FOR UPDATE), trừ số dư, tạo đơn theo shop
  A-->>W: Đơn đã đặt, thời gian giao dự kiến
```

Huỷ đơn hoặc trả hàng sẽ hoàn số dư voucher trong cùng giao dịch đổi trạng thái đơn. Khi đoàn viên được mua hộ (UC53),
OTP gửi tới SĐT của chính đoàn viên đó, và đơn ghi rõ người đặt hộ.

### Import 300.000 tài khoản (spec 8)

Tệp tải lên → `ImportJob` (Hangfire) → chia lô 5.000 dòng → **COPY nhị phân** (Npgsql) vào bảng tạm → kiểm trùng
SĐT / CCCD / email trong tệp và với CSDL → merge vào `iam.users` + hồ sơ đoàn viên, trạng thái *Chờ kích hoạt* → tiến độ
realtime và tệp lỗi theo dòng.

## 3. Dữ liệu

- Một CSDL PostgreSQL cho web, app và quản trị, nên dữ liệu đồng bộ ngay. Có nhiều schema: `iam`, `shop`, `catalog`,
  `sales`, `finance`, `promo`, `gift`, `crm`, `engage`, `sys`, … Tên bảng / cột theo snake_case. Mọi thay đổi đi qua migration EF Core.
- Tương thích Fujitsu Enterprise PostgreSQL. Chỉ dùng các extension `pgcrypto`, `pg_trgm`, `unaccent`, `uuid-ossp`,
  `pg_stat_statements`. Kiểm bằng `deploy/db/check-compat.sql`.
- Dữ liệu cá nhân nhạy cảm (CCCD, ngày sinh) được mã hoá ở tầng ứng dụng bằng AES-256 với khoá `SH_DATA_KEY`. Mật khẩu
  băm PBKDF2-HMAC-SHA512. OTP chỉ lưu bản băm.
- Cách ly dữ liệu cửa hàng theo `ShopId`. Phân quyền theo permission, nhóm quyền và quyền lẻ của từng người.

## 4. Mở rộng theo tải (spec 2.5)

- API không giữ trạng thái: JWT, refresh token lưu trong CSDL, cache / khoá / backplane SignalR / khoá Data Protection
  lưu trong Redis. Vì vậy có thể thêm bản API tuỳ ý, HPA tự scale theo CPU và bộ nhớ.
- Khởi động nhiều bản cùng lúc: migration và dữ liệu khởi tạo chạy dưới *advisory lock* của PostgreSQL.
- Đọc nhiều: output cache Redis cho trang công khai (TTL 30–60 s, xoá khi sửa), Meilisearch cho tìm kiếm, ảnh nhiều cỡ (WebP).
- Ghi tranh chấp:
  - Tồn kho Flash Sale trừ nguyên tử bằng Lua trên Redis rồi ghi CSDL trong giao dịch, không bán vượt (đã thử 1.000
    người cùng lúc).
  - Voucher khoá dòng khi dùng.
  - Đặt hàng có Idempotency-Key.
- OTP 50–200/giây: ghi OTP và xếp tin vào outbox trong một giao dịch ngắn, việc gửi SMS chạy bất đồng bộ. Hạn mức theo
  SĐT, IP và toàn hệ thống. Số đo `shophub_otp_*`, `shophub_sms_*` được giám sát.
- Profile **Thường** (2–4 bản API) và **Cao điểm** (6–12 bản): `deploy/helm/chotet/values-{normal,peak}.yaml`.

## 5. Mô hình triển khai hai trung tâm dữ liệu

```mermaid
flowchart TB
  DNS["DNS tên miền<br/>(TTL 300 s)"]
  subgraph DC1["Trung tâm dữ liệu chính"]
    K1["Cluster K8s<br/>chart chotet — profile Cao điểm / Thường"]
    P1[("PostgreSQL / FEP primary")]
    R1[("Redis")]
    S1[("S3 bucket")]
    K1 --> P1
    K1 --> R1
    K1 --> S1
  end
  subgraph DC2["Trung tâm dữ liệu dự phòng"]
    K2["Cluster K8s<br/>chart cài sẵn, 0 bản API"]
    P2[("PostgreSQL standby")]
    R2[("Redis")]
    S2[("S3 bucket bản sao")]
    K2 -.-> P2
    K2 -.-> R2
    K2 -.-> S2
  end
  DNS -->|"bình thường"| K1
  DNS -.->|"khi chuyển DR"| K2
  P1 ==>|"WAL liên tục"| P2
  S1 ==>|"sao chép đối tượng"| S2
```

- CSDL ở trung tâm chính chuyển WAL liên tục sang standby (RPO đề xuất ≤ 15 phút). Bucket S3 sao chép liên tục. Redis
  không cần sao chép: chỉ chứa cache và bộ đếm, dựng lại được.
- Bản sao lưu logic (`pg_dump` hằng đêm) và bản xuất bàn giao được chép ra kho thứ ba khác vùng.
- Các bước chuyển và quay về: [VAN_HANH.md mục 7](VAN_HANH.md#7-chuyển-sang-trung-tâm-dữ-liệu-dự-phòng-dr-runbook).

## 6. An toàn thông tin

Đáp ứng ATTT cấp độ 2 (QĐ 742/QĐ-BTTTT). Bảng ánh xạ yêu cầu → màn hình / code / phép thử: [ATTT_CAP_DO_2.md](ATTT_CAP_DO_2.md). Các điểm chính về kiến trúc:
- TLS ở ingress. Gateway là nơi duy nhất đặt security headers.
- `/metrics` và `/health/ready/details` chỉ trả lời trong mạng nội bộ.
- Danh sách IP được phép quản trị áp dụng ở API và có thể thêm ở ingress.
- Bí mật lấy từ Kubernetes Secret. Khoá của nhà cung cấp (SMS, thanh toán) nhập trên giao diện và lưu mã hoá.
- Nhật ký hệ thống (`AuditLog`) ghi người làm, thời điểm, IP, dữ liệu trước / sau, có che trường nhạy cảm, lưu ≥ 12 tháng.

### 6.1 Luồng nhật ký (HSMT 3.1 — đơn vị vận hành không truy cập dữ liệu TLĐ)

```mermaid
flowchart LR
  subgraph Nguon["Nguồn"]
    API2["API (Serilog)"]
    PG2["PostgreSQL / FEP<br/>pgaudit hoặc log_statement"]
    GW2["Gateway Nginx<br/>(không ghi query string)"]
    HOST["Máy chủ: journal SSH / sudo, auth.log"]
  end
  ALLOY["Grafana Alloy<br/>(che token / OTP / SĐT)"]
  LOKI2["Loki"]
  AUD["iam.audit_logs"]
  ADM2["Admin: Nhật ký hệ thống<br/>(SYS.LOG.VIEW)"]
  GRA2["Grafana — tài khoản Viewer TLĐ<br/>dashboard Nhật ký"]

  API2 -->|"source=app"| LOKI2
  PG2 -->|"source=db"| ALLOY
  GW2 -->|"source=gateway"| ALLOY
  HOST -->|"source=host"| ALLOY
  ALLOY --> LOKI2
  API2 -->|"thao tác, VIEW/EXPORT_PERSONAL_DATA,<br/>BREAK_GLASS_ACCESS"| AUD
  ADM2 -->|"tab Phần mềm"| AUD
  ADM2 -->|"tab CSDL / Máy chủ: API dựng LogQL,<br/>≤ 7 ngày, ≤ 1000 dòng, ghi SEARCH_SYSTEM_LOG"| LOKI2
  GRA2 --> LOKI2
```

- Vai trò `TECH_OPS` (kỹ thuật của đơn vị vận hành) chỉ có quyền vận hành. Cần xem dữ liệu để xử lý sự cố thì xin
  **truy cập khẩn cấp**: TLĐ duyệt, tối đa 4 giờ; quyền tạm được nạp ở mỗi request (`BreakGlassClaimsTransformation`),
  nên thu hồi / hết hạn có hiệu lực ngay; mọi request trong thời hạn ghi `BREAK_GLASS_ACCESS` và báo TLĐ.
- Trong CSDL, người vận hành dùng tài khoản riêng (`deploy/db/create-ops-user.sql`) — không dùng tài khoản của ứng dụng —
  nên mọi câu lệnh của họ được pgaudit / `log_statement` ghi với `user=<tên>`.
- Kubernetes: Alloy chạy DaemonSet (`logCollector.enabled`); CSDL dịch vụ (FEP) lấy log từ nhà cung cấp đẩy về Loki.
