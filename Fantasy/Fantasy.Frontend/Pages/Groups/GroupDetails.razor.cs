using Fantasy.Frontend.Repositories;
using Fantasy.Frontend.Services;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Resources;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;
using MudBlazor;

namespace Fantasy.Frontend.Pages.Groups;

public partial class GroupDetails : IAsyncDisposable
{
    private Group? group;
    private int? subscribedGroupId;

    [Inject] private IStringLocalizer<Literals> Localizer { get; set; } = null!;
    [Inject] private NavigationManager NavigationManager { get; set; } = null!;
    [Inject] private IRepository Repository { get; set; } = null!;
    [Inject] private ISnackbar Snackbar { get; set; } = null!;
    [Inject] private IRealtimeService Realtime { get; set; } = null!;

    [Parameter] public int GroupId { get; set; }
    [Parameter] public bool IsAnonymouns { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        await SubscribeAsync();
        await CheckPredictionsForAllMatchesAsync();
        await LoadGroupAsync();
    }

    private async Task SubscribeAsync()
    {
        if (subscribedGroupId == GroupId)
        {
            return;
        }

        await UnsubscribeAsync();
        subscribedGroupId = GroupId;
        await Realtime.SubscribeGroupAsync(GroupId);
    }

    private async Task UnsubscribeAsync()
    {
        if (subscribedGroupId is int id)
        {
            subscribedGroupId = null;
            await Realtime.UnsubscribeGroupAsync(id);
        }
    }

    public async ValueTask DisposeAsync() => await UnsubscribeAsync();

    private async Task CheckPredictionsForAllMatchesAsync()
    {
        var responseHttp = await Repository.GetAsync($"api/groups/CheckPredictionsForAllMatches/{GroupId}");
    }

    private async Task LoadGroupAsync()
    {
        var responseHttp = await Repository.GetAsync<Group>($"api/groups/{GroupId}");

        if (responseHttp.Error)
        {
            if (responseHttp.HttpResponseMessage.StatusCode != System.Net.HttpStatusCode.NotFound)
            {
                var messageError = await responseHttp.GetErrorMessageAsync();
                Snackbar.Add(messageError!, Severity.Error);
            }
            NavigationManager.NavigateTo("groups");
            return;
        }
        group = responseHttp.Response;
    }

}