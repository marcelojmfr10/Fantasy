namespace Fantasy.Backend.Helpers;

public interface IRealtimeNotifier
{
    Task MembersChangedAsync(int groupId);

    Task MatchChangedAsync(int tournamentId, int matchId);

    Task GroupsChangedAsync(string email);
}
