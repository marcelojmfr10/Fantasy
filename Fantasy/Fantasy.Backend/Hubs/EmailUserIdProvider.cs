using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace Fantasy.Backend.Hubs;

/// <summary>
/// El token identifica al usuario por correo (ClaimTypes.Name), no por Id.
/// </summary>
public class EmailUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User?.FindFirst(ClaimTypes.Name)?.Value;
}
