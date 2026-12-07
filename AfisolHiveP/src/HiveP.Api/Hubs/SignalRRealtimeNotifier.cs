using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.Domain.Entities;
using Microsoft.AspNetCore.SignalR;

namespace HiveP.Api.Hubs;

public sealed class SignalRRealtimeNotifier : IRealtimeNotifier
{
    private readonly IHubContext<ChatHub> _hub;

    public SignalRRealtimeNotifier(IHubContext<ChatHub> hub) => _hub = hub;

    public async Task NotifyMessageAsync(int chatId, int recipientUserId, MessageDto message, CancellationToken ct = default)
    {
        await _hub.Clients.Group($"chat:{chatId}").SendAsync("ReceiveMessage", message, ct);
        await _hub.Clients.Group($"user:{recipientUserId}").SendAsync("ReceiveChatMessage", message, ct);
    }

    public Task NotifyTaskUpdatedAsync(ProjectTask task, CancellationToken ct = default)
        => _hub.Clients.All.SendAsync("TaskUpdated", task, ct);
}
