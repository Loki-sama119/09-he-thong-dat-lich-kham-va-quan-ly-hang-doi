using Microsoft.AspNetCore.SignalR;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddHostedService<Notifier>();
var app = builder.Build();
app.MapGet("/health", () => Results.Ok());
app.MapHub<QueueHub>("/hubs/queue");
app.Run();

public class QueueHub : Hub
{
    public Task Watch(int doctorId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, "doctor-" + doctorId);
}

public class Notifier(IHubContext<QueueHub> hub, IConfiguration config, ILogger<Notifier> log) : Broker(config, log)
{
    // Chỉ gửi tín hiệu thay đổi. Client tự tra cứu lịch riêng bằng mã của mình.
    protected override Task Run(IChannel channel, CancellationToken stop) =>
        Listen(channel, Events, msg => hub.Clients.Group("doctor-" + msg.DoctorId)
            .SendAsync("QueueChanged", msg.DoctorId, msg.Kind, stop), stop);
}
