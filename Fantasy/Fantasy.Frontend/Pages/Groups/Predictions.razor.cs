using Fantasy.Frontend.Helpers;
using Fantasy.Frontend.Repositories;
using Fantasy.Frontend.Services;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace Fantasy.Frontend.Pages.Groups;

[Authorize(Roles = "Admin, User")]
public partial class Predictions : IDisposable
{
    private readonly LockTimer lockTimer = new();
    private List<Prediction>? predictions;
    private MudTable<Prediction> table = new();
    private readonly int[] pageSizeOptions = { 10, 25, 50, 100 };
    private int totalRecords = 0;
    private bool loading = true;
    private const string baseUrlMatch = "api/predictions";
    private string infoFormat = "{first_item}-{last_item} de {all_items}";
    private bool userEnabledForGroup;
    private string username = string.Empty;

    [Parameter] public int GroupId { get; set; }
    [Parameter] public int TournamentId { get; set; }

    [Inject] private IRealtimeService Realtime { get; set; } = null!;

    [Inject] private IRepository Repository { get; set; } = null!;
    [Inject] private IDialogService DialogService { get; set; } = null!;
    [Inject] private ISnackbar Snackbar { get; set; } = null!;
    [Inject] private NavigationManager NavigationManager { get; set; } = null!;
    [Inject] private IStringLocalizer<Literals> Localizer { get; set; } = null!;

    [Parameter, SupplyParameterFromQuery] public string Filter { get; set; } = string.Empty;
    [Inject] private AuthenticationStateProvider AuthenticationStateProvider { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        Realtime.MatchChanged += OnMatchChangedAsync;
        Realtime.MembersChanged += OnMembersChangedAsync;
        Realtime.Reconnected += OnReconnectedAsync;

        await LoadUserNameAsync();
        await Task.WhenAll(LoadAsync(), CheckUserEnabledAsync());
    }

    private Task OnMatchChangedAsync(int tournamentId, int matchId) =>
        tournamentId == TournamentId ? InvokeAsync(ReloadAsync) : Task.CompletedTask;

    private Task OnMembersChangedAsync(int groupId) =>
        groupId == GroupId ? InvokeAsync(RefreshUserEnabledAsync) : Task.CompletedTask;

    private Task OnReconnectedAsync() => InvokeAsync(async () =>
    {
        await RefreshUserEnabledAsync();
        await ReloadAsync();
    });

    private async Task ReloadAsync()
    {
        if (loading)
        {
            return;
        }

        // Un partido nuevo todavía no tiene pronóstico.
        await Repository.GetAsync($"api/groups/CheckPredictionsForAllMatches/{GroupId}");
        await LoadAsync();
        await table.ReloadServerData();
        StateHasChanged();
    }

    private async Task RefreshUserEnabledAsync()
    {
        var wasEnabled = userEnabledForGroup;
        await CheckUserEnabledAsync();
        if (!wasEnabled && userEnabledForGroup)
        {
            Snackbar.Add(Localizer["UserActivatedInGroup"], Severity.Success);
        }
        StateHasChanged();
    }

    private void ScheduleLock(List<Prediction> items)
    {
        var dates = items
            .Where(x => x.Match.GoalsLocal == null && x.Match.GoalsVisitor == null)
            .Select(x => x.Match.Date)
            .ToList();
        lockTimer.Schedule(dates, () => InvokeAsync(() =>
        {
            StateHasChanged();
            ScheduleLock(items);
        }));
    }

    public void Dispose()
    {
        Realtime.MatchChanged -= OnMatchChangedAsync;
        Realtime.MembersChanged -= OnMembersChangedAsync;
        Realtime.Reconnected -= OnReconnectedAsync;
        lockTimer.Dispose();
    }

    private async Task CheckUserEnabledAsync()
    {
        var responseHttp = await Repository.GetAsync<UserGroup>($"api/userGroups/{GroupId}/{username}");

        if (responseHttp.Error)
        {
            if (responseHttp.HttpResponseMessage.StatusCode != System.Net.HttpStatusCode.NotFound)
            {
                var messageError = await responseHttp.GetErrorMessageAsync();
                Snackbar.Add(messageError, Severity.Error);
            }
            return;
        }
        userEnabledForGroup = responseHttp.Response?.IsActive ?? false;
    }

    private async Task LoadUserNameAsync()
    {
        var authState = await AuthenticationStateProvider.GetAuthenticationStateAsync();
        var user = authState.User;

        if (user.Identity != null && user.Identity.IsAuthenticated)
        {
            username = user.Identity.Name!;
        }
    }

    private async Task LoadAsync()
    {
        await LoadTotalRecords();
    }

    private async Task<bool> LoadTotalRecords()
    {
        var url = $"{baseUrlMatch}/totalRecordsPaginated/?id={GroupId}";
        if (!string.IsNullOrWhiteSpace(Filter))
        {
            url += $"&filter={Uri.EscapeDataString(Filter)}";
        }
        var responseHttp = await Repository.GetAsync<int>(url);
        if (responseHttp.Error)
        {
            var message = await responseHttp.GetErrorMessageAsync();
            Snackbar.Add(Localizer[message!], Severity.Error);
            loading = false;
            return false;
        }
        totalRecords = responseHttp.Response;
        loading = false;
        return true;
    }

    private async Task<TableData<Prediction>> LoadListAsync(TableState state, CancellationToken cancellationToken)
    {
        int page = state.Page + 1;
        int pageSize = state.PageSize;
        var url = $"{baseUrlMatch}/paginated?id={GroupId}&page={page}&recordsnumber={pageSize}";

        if (!string.IsNullOrWhiteSpace(Filter))
        {
            url += $"&filter={Uri.EscapeDataString(Filter)}";
        }

        var responseHttp = await Repository.GetAsync<List<Prediction>>(url);
        if (responseHttp.Error)
        {
            var message = await responseHttp.GetErrorMessageAsync();
            Snackbar.Add(Localizer[message!], Severity.Error);
            return new TableData<Prediction> { Items = [], TotalItems = 0 };
        }
        if (responseHttp.Response == null)
        {
            return new TableData<Prediction> { Items = [], TotalItems = 0 };
        }
        ScheduleLock(responseHttp.Response);
        return new TableData<Prediction>
        {
            Items = responseHttp.Response,
            TotalItems = totalRecords
        };
    }

    private async Task SetFilterValue(string value)
    {
        Filter = value;
        await LoadAsync();
        table.NavigateTo(0);
        await table.ReloadServerData();
    }

    private void ReturnAction()
    {
        NavigationManager.NavigateTo("/groups");
    }

    private async Task EditPredictionAsync(int id)
    {
        var options = new DialogOptions() { CloseOnEscapeKey = true, CloseButton = true };
        var parameters = new DialogParameters
        {
            { "Id", id }
        };
        var dialog = DialogService.Show<PredictionEdit>($"{Localizer["Edit"]} {Localizer["Prediction"]}", parameters, options);

        var result = await dialog.Result;
        if (result!.Canceled)
        {
            await LoadAsync();
            await table.ReloadServerData();
        }

    }

    private async Task WatchPredictionsAsync(Prediction prediction)
    {
        var options = new DialogOptions()
        {
            CloseOnEscapeKey = true,
            CloseButton = true,
            MaxWidth = MaxWidth.Medium,
            FullWidth = true
        };
        var parameters = new DialogParameters
        {
            { "GroupId", prediction.GroupId },
            { "MatchId", prediction.MatchId }
        };
        var dialog = DialogService.Show<WatchPredictions>($"{Localizer["Watch"]} {Localizer["Predictions"]}", parameters, options);

        await dialog.Result;

    }

    private bool CanWatch(Prediction prediction)
    {
        if (prediction.Match.GoalsLocal != null || prediction.Match.GoalsVisitor != null)
        {
            return true;
        }

        return LockTimer.IsLocked(prediction.Match.Date);
    }
}