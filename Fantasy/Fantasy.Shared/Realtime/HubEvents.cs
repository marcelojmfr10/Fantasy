namespace Fantasy.Shared.Realtime;

/// <summary>
/// Contrato del hub. Los eventos solo llevan Ids: el cliente vuelve a pedir los datos por REST.
/// </summary>
public static class HubEvents
{
    public const string Path = "/hubs/fantasy";

    // Métodos que invoca el cliente.
    public const string SubscribeGroup = nameof(SubscribeGroup);
    public const string UnsubscribeGroup = nameof(UnsubscribeGroup);

    // Eventos que emite el servidor.
    public const string MembersChanged = nameof(MembersChanged);
    public const string MatchChanged = nameof(MatchChanged);
    public const string GroupsChanged = nameof(GroupsChanged);

    public static string Group(int groupId) => $"group-{groupId}";

    public static string Tournament(int tournamentId) => $"tournament-{tournamentId}";
}
