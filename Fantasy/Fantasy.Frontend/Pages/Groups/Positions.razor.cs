using Fantasy.Frontend.Repositories;
using Fantasy.Frontend.Services;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace Fantasy.Frontend.Pages.Groups;

[Authorize(Roles = "Admin, User")]
public partial class Positions : IDisposable
{
    private List<PositionDTO>? positions;
    private MudTable<PositionDTO> table = new();
    private readonly int[] pageSizeOptions = { 10, 25, 50, 100 };
    private int totalRecords = 0;
    private bool loading = true;
    private const string baseUrlMatch = "api/predictions";
    private string infoFormat = "{first_item}-{last_item} de {all_items}";

    [Inject] private IRepository Repository { get; set; } = null!;
    [Inject] private IDialogService DialogService { get; set; } = null!;
    [Inject] private ISnackbar Snackbar { get; set; } = null!;
    [Inject] private NavigationManager NavigationManager { get; set; } = null!;
    [Inject] private IStringLocalizer<Literals> Localizer { get; set; } = null!;

    [Parameter, SupplyParameterFromQuery] public string Filter { get; set; } = string.Empty;
    [Parameter] public int GroupId { get; set; }
    [Parameter] public int TournamentId { get; set; }
    [Inject] private IRealtimeService Realtime { get; set; } = null!;
    [Parameter] public bool IsAnonymouns { get; set; }

    protected override async Task OnInitializedAsync()
    {
        Realtime.MatchChanged += OnMatchChangedAsync;
        Realtime.MembersChanged += OnMembersChangedAsync;
        Realtime.Reconnected += OnReconnectedAsync;
        await LoadAsync();
    }

    private Task OnMatchChangedAsync(int tournamentId, int matchId) =>
        tournamentId == TournamentId ? InvokeAsync(ReloadAsync) : Task.CompletedTask;

    private Task OnMembersChangedAsync(int groupId) =>
        groupId == GroupId ? InvokeAsync(ReloadAsync) : Task.CompletedTask;

    private Task OnReconnectedAsync() => InvokeAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        if (loading)
        {
            return;
        }

        await LoadAsync();
        await table.ReloadServerData();
        StateHasChanged();
    }

    public void Dispose()
    {
        Realtime.MatchChanged -= OnMatchChangedAsync;
        Realtime.MembersChanged -= OnMembersChangedAsync;
        Realtime.Reconnected -= OnReconnectedAsync;
    }

    private async Task LoadAsync()
    {
        await LoadTotalRecords();
    }

    private async Task<bool> LoadTotalRecords()
    {
        var url = $"{baseUrlMatch}/totalRecordsForPositionsPaginated/?id={GroupId}";
        if (!string.IsNullOrWhiteSpace(Filter))
        {
            url += $"&filter={Uri.EscapeDataString(Filter)}";
        }
        var responseHttp = await Repository.GetAsync<int>(url);
        if (responseHttp.Error)
        {
            var message = await responseHttp.GetErrorMessageAsync();
            Snackbar.Add(Localizer[message], Severity.Error);
            loading = false;
            return false;
        }
        totalRecords = responseHttp.Response;
        loading = false;
        return true;
    }

    private async Task<TableData<PositionDTO>> LoadListAsync(TableState state, CancellationToken cancellationToken)
    {
        int page = state.Page + 1;
        int pageSize = state.PageSize;
        var url = $"{baseUrlMatch}/positions/?id={GroupId}&page={page}&recordsnumber={pageSize}";

        if (!string.IsNullOrWhiteSpace(Filter))
        {
            url += $"&filter={Uri.EscapeDataString(Filter)}";
        }

        var responseHttp = await Repository.GetAsync<List<PositionDTO>>(url);
        if (responseHttp.Error)
        {
            var message = await responseHttp.GetErrorMessageAsync();
            Snackbar.Add(Localizer[message], Severity.Error);
            return new TableData<PositionDTO> { Items = [], TotalItems = 0 };
        }
        if (responseHttp.Response == null)
        {
            return new TableData<PositionDTO> { Items = [], TotalItems = 0 };
        }
        return new TableData<PositionDTO>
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
        if (IsAnonymouns)
        {
            NavigationManager.NavigateTo("/");
        }
        else
        {
            NavigationManager.NavigateTo("/groups");
        }
    }

    private async Task WatchBalanceAsync(PositionDTO positionDTO)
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
            { "GroupId", GroupId },
            { "Email", positionDTO.User.Email }
        };
        var dialog = DialogService.Show<Balance>(Localizer["PredictionsBalance"], parameters, options);

        await dialog.Result;
    }

}