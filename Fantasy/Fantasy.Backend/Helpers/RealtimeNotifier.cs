using Fantasy.Backend.Hubs;
using Fantasy.Shared.Realtime;
using Microsoft.AspNetCore.SignalR;

namespace Fantasy.Backend.Helpers;

/// <summary>
/// El cambio ya está guardado: si falla el aviso se registra y la petición sigue siendo correcta.
/// </summary>
public class RealtimeNotifier : IRealtimeNotifier
{
    private readonly IHubContext<FantasyHub> _hubContext;
    private readonly ILogger<RealtimeNotifier> _logger;

    public RealtimeNotifier(IHubContext<FantasyHub> hubContext, ILogger<RealtimeNotifier> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    public Task MembersChangedAsync(int groupId) => SendAsync(HubEvents.MembersChanged,
        () => _hubContext.Clients.Group(HubEvents.Group(groupId)).SendAsync(HubEvents.MembersChanged, groupId));

    public Task MatchChangedAsync(int tournamentId, int matchId) => SendAsync(HubEvents.MatchChanged,
        () => _hubContext.Clients.Group(HubEvents.Tournament(tournamentId)).SendAsync(HubEvents.MatchChanged, tournamentId, matchId));

    public Task GroupsChangedAsync(string email) => SendAsync(HubEvents.GroupsChanged,
        () => _hubContext.Clients.User(email).SendAsync(HubEvents.GroupsChanged));

    private async Task SendAsync(string eventName, Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "No se pudo enviar el evento {Event}.", eventName);
        }
    }
}
