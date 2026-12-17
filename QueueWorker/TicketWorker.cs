using RabbitMQ.Client;

public class TicketWorker(Clinic clinic, IConfiguration config, ILogger<TicketWorker> log) : Broker(config, log)
{
    protected override Task Run(IChannel channel, CancellationToken stop) =>
        Listen(channel, Requests, Assign, stop);

    Task Assign(Message msg)
    {
        using var db = clinic.Open();
        using var tx = db.BeginTransaction();
        // Tin gửi lại hoặc lịch đã hủy không còn Pending nên không cấp số lần hai.
        int changed = db.Run("""
            UPDATE Appointments SET Status='Waiting',
                Ticket=(SELECT coalesce(max(Ticket),0)+1 FROM Appointments WHERE DoctorId=$p0)
            WHERE DoctorId=$p0 AND Id=$p1 AND Status='Pending'
            """, msg.DoctorId, msg.AppointmentId);
        if (changed == 1)
            db.Enqueue("queue.assigned", msg.AppointmentId, msg.DoctorId);
        tx.Commit();
        return Task.CompletedTask;
    }
}
