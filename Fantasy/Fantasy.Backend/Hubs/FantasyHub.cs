using Fantasy.Backend.Data;
using Fantasy.Shared.Realtime;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Fantasy.Backend.Hubs;

/// <summary>
/// Admite anónimos (la vista pública de posiciones se actualiza) porque solo se envían Ids.
/// </summary>
public class FantasyHub : Hub
{
    private readonly DataContext _context;

    public FantasyHub(DataContext context)
    {
        _context = context;
    }

    public async Task SubscribeGroup(int groupId)
    {
        var tournamentId = await GetTournamentIdAsync(groupId);
        if (tournamentId == null)
        {
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, HubEvents.Group(groupId));
        await Groups.AddToGroupAsync(Context.ConnectionId, HubEvents.Tournament(tournamentId.Value));
    }

    // No se sale del torneo: otra suscripción de la misma conexión puede compartirlo.
    public Task UnsubscribeGroup(int groupId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, HubEvents.Group(groupId));

    private Task<int?> GetTournamentIdAsync(int groupId) => _context.Groups
        .AsNoTracking()
        .Where(x => x.Id == groupId)
        .Select(x => (int?)x.TournamentId)
        .FirstOrDefaultAsync();
}
