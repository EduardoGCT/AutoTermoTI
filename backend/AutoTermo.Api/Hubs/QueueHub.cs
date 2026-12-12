using Microsoft.AspNetCore.SignalR;

namespace AutoTermo.Api.Hubs;

public sealed class QueueHub : Hub
{
    public async Task JoinTiPanel()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, "ti-panel");
    }

    public async Task JoinTicketGroup(string ticketId)
    {
        if (!string.IsNullOrWhiteSpace(ticketId))
            await Groups.AddToGroupAsync(Context.ConnectionId, $"ticket:{ticketId}");
    }
}
