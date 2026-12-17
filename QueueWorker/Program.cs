var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<Clinic>();
builder.Services.AddHostedService<TicketWorker>();
await builder.Build().RunAsync();
