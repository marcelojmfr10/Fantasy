namespace Fantasy.Frontend.Services;

/// <summary>
/// Avisos del hub. Solo llevan Ids: cada página vuelve a pedir sus datos.
/// </summary>
public interface IRealtimeService
{
    event Func<int, Task>? MembersChanged;

    event Func<int, int, Task>? MatchChanged;

    event Func<Task>? GroupsChanged;

    /// <summary>Se recuperó la conexión: pudo perderse algún aviso.</summary>
    event Func<Task>? Reconnected;

    Task StartAsync();

    Task SubscribeGroupAsync(int groupId);

    Task UnsubscribeGroupAsync(int groupId);
}
