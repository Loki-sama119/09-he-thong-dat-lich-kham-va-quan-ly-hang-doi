# Đề tài 09 · Hệ thống đặt lịch khám và quản lý hàng đợi

Phát triển ứng dụng phân tán · C# / .NET 10

PatientClient gọi AppointmentApi để đặt lịch. QueueWorker nhận yêu cầu qua RabbitMQ và cấp số. NotificationService chuyển sự kiện tới nhóm SignalR của bác sĩ.

Đây là dự án thực hành có sử dụng AI hỗ trợ lập trình và kiểm thử. Chỉ sử dụng dữ liệu giả lập.
