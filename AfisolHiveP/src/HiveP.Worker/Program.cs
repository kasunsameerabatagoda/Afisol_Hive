using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using HiveP.Application.Interfaces;
using HiveP.Infrastructure.AI;
using HiveP.Infrastructure.Persistence;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton<InMemoryChatStore>();
builder.Services.AddSingleton<IChatStore>(sp => sp.GetRequiredService<InMemoryChatStore>());
builder.Services.AddSingleton<ITaskStore>(sp => sp.GetRequiredService<InMemoryChatStore>());
builder.Services.AddScoped<IAgentService, BobAgentService>();
var host = builder.Build();
host.Run();
