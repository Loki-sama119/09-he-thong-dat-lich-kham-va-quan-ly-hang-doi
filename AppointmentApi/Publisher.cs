using RabbitMQ.Client;
using System.Text.Json;

public class Publisher(Clinic clinic, IConfiguration config, ILogger<Publisher> log) : Broker(config, log)
{
    protected override async Task Run(IChannel channel, CancellationToken stop)
    {
        while (channel.IsOpen)
        {
            List<Message> batch;
            using (var db = clinic.Open())
                batch = db.Read("SELECT Id,Kind,AppointmentId,DoctorId FROM Outbox ORDER BY Id LIMIT 20",
                    r => new Message(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt32(3)));

            foreach (var msg in batch)
            {
                // Chỉ xóa sau khi broker xác nhận đã nhận bản tin bền vững.
                await channel.BasicPublishAsync(Exchange, msg.Kind, true,
                    new BasicProperties { Persistent = true }, JsonSerializer.SerializeToUtf8Bytes(msg), stop);
                using var db = clinic.Open();
                db.Run("DELETE FROM Outbox WHERE Id=$p0", msg.Id);
                log.LogInformation("Gửi {Kind} #{Id}", msg.Kind, msg.Id);
            }
            if (batch.Count == 0) await Task.Delay(300, stop);
        }
    }
}
