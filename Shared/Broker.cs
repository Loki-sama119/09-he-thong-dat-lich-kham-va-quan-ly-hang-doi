using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text.Json;

public record Message(long Id, string Kind, string AppointmentId, int DoctorId);

public abstract class Broker(IConfiguration config, ILogger log) : BackgroundService
{
    protected const string Exchange = "clinic";
    protected const string Requests = "tickets";
    protected const string Events = "notifications";

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var factory = new ConnectionFactory {
                    Uri = new Uri(config["BrokerUri"]!), AutomaticRecoveryEnabled = false
                };
                await using var connection = await factory.CreateConnectionAsync(stop);
                await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), stop);
                await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true);
                // Khai báo cả hai binding trước lần gửi đầu tiên, kể cả khi consumer chưa chạy.
                foreach (var (name, key) in new[] { (Requests, "ticket.request"), (Events, "queue.*") })
                {
                    await channel.QueueDeclareAsync(name, true, false, false);
                    await channel.QueueBindAsync(name, Exchange, key);
                }
                log.LogInformation("Đã kết nối RabbitMQ");
                await Run(channel, stop);
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                log.LogWarning(ex, "Kết nối lại sau 3 giây");
                await Task.Delay(3000, stop);
            }
        }
    }

    protected abstract Task Run(IChannel channel, CancellationToken stop);

    protected async Task Listen(IChannel channel, string queue, Func<Message,Task> handle, CancellationToken stop)
    {
        await channel.BasicQosAsync(0, 1, false);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, e) =>
        {
            try
            {
                var message = JsonSerializer.Deserialize<Message>(e.Body.Span) ?? throw new JsonException();
                await handle(message);
                log.LogInformation("Xử lý {Kind} #{Id} cho bác sĩ {Doctor}", message.Kind, message.Id, message.DoctorId);
                await channel.BasicAckAsync(e.DeliveryTag, false);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Không xử lý được tin");
                await Task.Delay(1000, stop);
                await channel.BasicNackAsync(e.DeliveryTag, false, ex is not JsonException);
            }
        };
        await channel.BasicConsumeAsync(queue, false, consumer);
        while (channel.IsOpen) await Task.Delay(1000, stop);
    }
}
