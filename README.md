# Đề tài 09 · Hệ thống đặt lịch khám và quản lý hàng đợi

**Phát triển ứng dụng phân tán** · C# · .NET 10 · SQLite · RabbitMQ · SignalR

[Báo cáo PDF](Bao-cao-09.pdf) · [API](AppointmentApi/Program.cs) · [Worker](QueueWorker/TicketWorker.cs) · [SignalR](NotificationService/Program.cs) · [Client](PatientClient/Program.cs)

Đây là mô hình một buổi khám với hai bác sĩ, mỗi bác sĩ có ba khung giờ. Khung giờ giới hạn chỗ đặt. Nhân viên chủ động gọi theo số đã cấp trong hàng của từng bác sĩ. Dự án có sử dụng AI hỗ trợ viết mã, kiểm thử và soạn tài liệu. Chỉ dùng dữ liệu giả lập.

## Chạy trên máy cá nhân

Cài Docker Desktop ở chế độ Linux containers và Docker Compose v2. Mở terminal tại thư mục chứa docker-compose.yml. Lần đầu cần mạng để tải image và gói NuGet.

```powershell
docker compose up -d --build
docker compose ps
docker compose logs --tail 5 api notify worker
docker compose run --rm --no-deps client
```

Chờ api, worker và notify ghi “Đã kết nối RabbitMQ”. Nếu broker khởi động chậm, các tiến trình tự kết nối lại sau 3 giây. Client chạy bằng lệnh run có bàn phím riêng. Có thể mở thêm terminal và chạy lại dòng cuối.

1. Cửa sổ A chọn **4**, nhập **1** để theo dõi bác sĩ 1.
2. Cửa sổ B chọn **1**, nhập **1**, **11**, tên giả. Giữ mã lịch. A nhận queue.assigned và số người chờ mới. B chọn **2**, Enter để xem số.
3. B đặt thêm một lịch, chọn **3**, Enter rồi **c** để hủy lịch mới. Quan sát queue.cancelled ở A.
4. A chọn **5**, nhập **1**, **c** để gọi số đầu. Lặp lại để kết thúc lượt. Chọn **0** để thoát.

Dùng `docker compose logs -f api worker notify` để theo dõi và `docker compose down` để dừng. Volume vẫn giữ dữ liệu. Có thể đặt COMPOSE_PROJECT_NAME mới để tạo buổi khác sau khi dừng buổi hiện tại.

## Kiến trúc

```mermaid
flowchart LR
  C[PatientClient] -->|REST| A[AppointmentApi]
  A --> D[(SQLite)]
  D -->|Outbox| P[Publisher trong API]
  P -->|ticket.request| R[RabbitMQ]
  R --> W[QueueWorker]
  W --> D
  P -->|queue.*| R
  R --> N[NotificationService]
  N -->|SignalR| C
```

## Giao diện HTTP

| Phương thức | Đường dẫn | Kết quả |
|---|---|---|
|GET|/doctors|Bác sĩ và phòng|
|GET|/doctors/1/slots|Khung giờ còn chỗ|
|POST|/appointments|201 và mã lịch. Body JSON `{"patient":"Demo","slotId":11}`|
|GET|/appointments/{id}|Giờ, số và trạng thái|
|DELETE|/appointments/{id}|204 khi hủy thành công|
|GET|/queues/1|Số đang khám và số người chờ|
|POST|/queues/1/next|204 khi kết thúc hoặc gọi lượt|

Tên trống trả 400, khung giờ không tồn tại trả 404, hết chỗ hoặc hủy sai trạng thái trả 409. Hai dịch vụ HTTP có GET /health để kiểm tra tiến trình. Hub /hubs/queue nhận Watch(doctorId) và phát QueueChanged(doctorId, kind).

## Cấu hình và kiểm thử

Docker Compose cung cấp BrokerUri, ConnectionStrings__Clinic, ApiUrl và HubUrl qua biến môi trường. Có thể đặt API_PORT (5109), HUB_PORT (5209) và MQ_PASSWORD trong .env trước lần khởi tạo volume đầu. Mật khẩu mẫu chỉ dùng nội bộ cho demo. Broker không mở cổng ra máy chủ.

Để build ngoài Docker, dùng .NET SDK 10 và chạy `dotnet build Clinic.slnx`. Để kiểm thử tích hợp dùng Node.js 22 trở lên và Docker. Đoạn PowerShell sau tạo project riêng trên hai cổng trống, có chủ đích tạm dừng worker và RabbitMQ. Chạy trong cửa sổ PowerShell mới.

```powershell
$env:COMPOSE_PROJECT_NAME = "clinic09-test-" + (Get-Date -Format yyyyMMddHHmmss)
$env:API_PORT = "15109"
$env:HUB_PORT = "15209"
docker compose up -d --build
docker compose logs --tail 5 api notify worker
# Chờ cả ba dịch vụ kết nối RabbitMQ
node test.mjs
docker compose down
```

Kịch bản đạt khi có bốn dòng OK. Các volume thử nghiệm được giữ lại sau khi dừng. Không chạy test trực tiếp trên phiên đang trình diễn.

## Đối chiếu bài thực hành

- 1.2 và 2.2 · Minimal API, record, kiểm tra đầu vào, HttpClient.
- 3.2 · AddSignalR, MapHub, HubConnection, On và InvokeAsync.
- 6.2 và 7.2 · RabbitMQ.Client 7.1.2, AsyncEventingBasicConsumer, xác nhận thủ công, topic exchange.
- 8.2 · BackgroundService, Dockerfile từng dịch vụ và mạng Compose.

Chưa phân quyền nhân viên, chưa hỗ trợ lịch nhiều ngày. Một SQLite volume dùng chung trên một Docker host. Không triển khai công khai hoặc nhập thông tin bệnh nhân thật.
