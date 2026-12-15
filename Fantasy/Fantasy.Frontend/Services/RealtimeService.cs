using Fantasy.Frontend.AuthenticationProviders;
using Fantasy.Frontend.Helpers;
using Fantasy.Shared.Realtime;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;

namespace Fantasy.Frontend.Services;

public sealed class RealtimeService : IRealtimeService, IAsyncDisposable
{
    private readonly IJSRuntime _jsRuntime;
    private readonly AuthenticationStateProvider _authenticationStateProvider;
    private readonly Uri _hubUrl;

    // Varias páginas pueden mirar el mismo grupo: se cuenta cuántas.
    private readonly Dictionary<int, int> _groups = [];

    private HubConnection? _connection;

    public RealtimeService(IJSRuntime jsRuntime, AuthenticationStateProvider authenticationStateProvider, HttpClient httpClient)
    {
        _jsRuntime = jsRuntime;
        _authenticationStateProvider = authenticationStateProvider;
        _hubUrl = new Uri(httpClient.BaseAddress!, HubEvents.Path.TrimStart('/'));
        _authenticationStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    public event Func<int, Task>? MembersChanged;

    public event Func<int, int, Task>? MatchChanged;

    public event Func<Task>? GroupsChanged;

    public event Func<Task>? Reconnected;

    public Task StartAsync()
    {
        if (_connection == null)
        {
            _connection = BuildConnection();
            // No se espera: la página no debe depender de que el hub responda.
            _ = ConnectAsync(_connection, notify: false);
        }
        return Task.CompletedTask;
    }

    public async Task SubscribeGroupAsync(int groupId)
    {
        _groups[groupId] = _groups.GetValueOrDefault(groupId) + 1;
        await StartAsync();
        if (_groups[groupId] == 1)
        {
            await InvokeAsync(HubEvents.SubscribeGroup, groupId);
        }
    }

    public async Task UnsubscribeGroupAsync(int groupId)
    {
        if (!_groups.TryGetValue(groupId, out var count))
        {
            return;
        }

        if (count > 1)
        {
            _groups[groupId] = count - 1;
            return;
        }

        _groups.Remove(groupId);
        await InvokeAsync(HubEvents.UnsubscribeGroup, groupId);
    }

    public async ValueTask DisposeAsync()
    {
        _authenticationStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;
        await StopAsync();
    }

    private HubConnection BuildConnection()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(_hubUrl, options => options.AccessTokenProvider = GetTokenAsync)
            .WithAutomaticReconnect(new RetryForever())
            .Build();

        connection.On<int>(HubEvents.MembersChanged, groupId => RaiseAsync(MembersChanged, x => x(groupId)));
        connection.On<int, int>(HubEvents.MatchChanged,
            (tournamentId, matchId) => RaiseAsync(MatchChanged, x => x(tournamentId, matchId)));
        connection.On(HubEvents.GroupsChanged, () => RaiseAsync(GroupsChanged, x => x()));
        connection.Reconnected += async _ =>
        {
            await JoinGroupsAsync();
            await RaiseAsync(Reconnected, x => x());
        };
        connection.Closed += _ => connection == _connection ? ConnectAsync(connection, notify: true) : Task.CompletedTask;

        return connection;
    }

    private async Task ConnectAsync(HubConnection connection, bool notify)
    {
        var attempt = 0L;
        while (connection == _connection)
        {
            try
            {
                await connection.StartAsync();
                await JoinGroupsAsync();
                if (notify || attempt > 0)
                {
                    await RaiseAsync(Reconnected, x => x());
                }
                return;
            }
            catch (Exception exception)
            {
                Console.WriteLine($"SignalR: {exception.Message}");
                await Task.Delay(RetryForever.Delay(attempt++));
            }
        }
    }

    private async Task StopAsync()
    {
        var connection = _connection;
        _connection = null;
        if (connection != null)
        {
            await connection.DisposeAsync();
        }
    }

    // El token viaja al conectar: tras iniciar o cerrar sesión hay que reconectar.
    private async void OnAuthenticationStateChanged(Task<AuthenticationState> task)
    {
        if (_connection == null)
        {
            return;
        }

        await StopAsync();
        await StartAsync();
    }

    private async Task<string?> GetTokenAsync()
    {
        var token = await _jsRuntime.GetLocalStorage(AuthenticationProviderJWT.TokenKey);
        return token?.ToString();
    }

    private async Task JoinGroupsAsync()
    {
        foreach (var groupId in _groups.Keys.ToList())
        {
            await InvokeAsync(HubEvents.SubscribeGroup, groupId);
        }
    }

    private async Task InvokeAsync(string method, int groupId)
    {
        // Si no hay conexión, JoinGroupsAsync lo hará al conectar.
        if (_connection?.State != HubConnectionState.Connected)
        {
            return;
        }

        try
        {
            await _connection.InvokeAsync(method, groupId);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"SignalR: {exception.Message}");
        }
    }

    // Un suscriptor que falla no debe dejar sin aviso a los demás.
    private static async Task RaiseAsync<T>(T? handlers, Func<T, Task> invoke) where T : Delegate
    {
        foreach (var handler in handlers?.GetInvocationList() ?? [])
        {
            try
            {
                await invoke((T)handler);
            }
            catch (Exception exception)
            {
                Console.WriteLine($"SignalR: {exception.Message}");
            }
        }
    }

    // La política por defecto se rinde a los 4 intentos; un móvil en reposo tarda más.
    private sealed class RetryForever : IRetryPolicy
    {
        public static TimeSpan Delay(long attempt) => TimeSpan.FromSeconds(Math.Min(30, attempt * 3 + 1));

        public TimeSpan? NextRetryDelay(RetryContext retryContext) => Delay(retryContext.PreviousRetryCount);
    }
}
