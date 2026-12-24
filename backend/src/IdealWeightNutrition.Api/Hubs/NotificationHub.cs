using IdealWeightNutrition.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace IdealWeightNutrition.Api.Hubs;

[Authorize]
public sealed class NotificationHub : Hub
{
    public const string AdminGroup = "Admins";

    public override async Task OnConnectedAsync()
    {
        await JoinAdminGroup();
        await base.OnConnectedAsync();
    }

    /// <summary>Every signed-in page calls this; for anyone but an administrator it does nothing.</summary>
    public Task JoinAdminGroup() =>
        Context.User?.IsInRole(Roles.Admin) == true
            ? Groups.AddToGroupAsync(Context.ConnectionId, AdminGroup)
            : Task.CompletedTask;

    public Task LeaveAdminGroup() =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, AdminGroup);
}
