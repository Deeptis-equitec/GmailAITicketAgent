using GmailAiTicketAgent.Services;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSingleton<GmailServiceClient>();
builder.Services.AddSingleton<AiService>();
builder.Services.AddSingleton<TicketRepository>();
builder.Services.AddHostedService<Worker>();

builder.Build().Run();
