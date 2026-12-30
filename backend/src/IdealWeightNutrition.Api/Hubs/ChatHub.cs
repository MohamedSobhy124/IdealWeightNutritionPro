using System.Security.Claims;
using IdealWeightNutrition.Api.Services;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace IdealWeightNutrition.Api.Hubs;

/// <summary>
/// Shows chats live. Messages themselves are sent through the API, which checks and limits them; here the
/// two sides only join, and say that they are typing or which page is open.
/// </summary>
[AllowAnonymous]
public sealed class ChatHub(IChatService chats, ChatPresence presence) : Hub
{
    public const string StaffGroup = "chat-staff";
    private const string LastSignal = "last-signal";
    private const string Joins = "joins";
    private const string Name = "name";
    private const int MaxJoins = 30;

    public static string ChatGroup(int conversationId) => $"chat-{conversationId}";

    /// <summary>False for anyone who is not staff.</summary>
    public async Task<bool> JoinAsStaff()
    {
        if (!IsStaff || !MayJoin())
            return false;
        Context.Items[Name] = await chats.StaffNameAsync(UserId!, Context.ConnectionAborted);
        await Groups.AddToGroupAsync(Context.ConnectionId, StaffGroup);
        if (presence.AddStaff(Context.ConnectionId))
            await Clients.All.SendAsync("staffOnline", true);
        return true;
    }

    /// <summary>Opens the caller's own chat, found by their account or their secret key. False when there is none.</summary>
    public async Task<bool> JoinAsCustomer(string? guestKey, string? page)
    {
        if (!MayJoin())
            return false;
        var id = await chats.FindOwnIdAsync(new ChatCustomer(UserId, guestKey), Context.ConnectionAborted);
        var previous = presence.ConversationOf(Context.ConnectionId);
        if (previous is { } old && old != id)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, ChatGroup(old));
        if (id is not { } own)
            return false;
        await Groups.AddToGroupAsync(Context.ConnectionId, ChatGroup(own));
        presence.AddCustomer(Context.ConnectionId, own, page);
        await TellStaffAsync(own);
        return true;
    }

    public async Task Viewing(string? page)
    {
        if (presence.ConversationOf(Context.ConnectionId) is not { } own)
            return;
        // The newest page is always kept; telling staff about it is limited.
        presence.AddCustomer(Context.ConnectionId, own, page);
        if (MaySignal())
            await TellStaffAsync(own);
    }

    /// <summary>The number of the chat counts for staff only; a customer has just their own.</summary>
    public async Task Typing(int conversationId)
    {
        if (!MaySignal())
            return;
        if (presence.IsStaff(Context.ConnectionId))
        {
            var name = Context.Items[Name] as string;
            await Clients.OthersInGroup(ChatGroup(conversationId)).SendAsync("typing", conversationId, true, name);
            await Clients.OthersInGroup(StaffGroup).SendAsync("typing", conversationId, true, name);
        }
        else if (presence.ConversationOf(Context.ConnectionId) is { } own)
        {
            await Clients.Group(StaffGroup).SendAsync("typing", own, false, null);
        }
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var own = presence.ConversationOf(Context.ConnectionId);
        if (presence.Remove(Context.ConnectionId))
            await Clients.All.SendAsync("staffOnline", false);
        if (own is { } id)
            await TellStaffAsync(id);
        await base.OnDisconnectedAsync(exception);
    }

    private Task TellStaffAsync(int id) =>
        Clients.Group(StaffGroup).SendAsync("presence", id, presence.CustomerOnline(id), presence.CustomerPage(id));

    private string? UserId => Context.User?.Identity?.IsAuthenticated == true
        ? Context.User.FindFirstValue(ClaimTypes.NameIdentifier)
        : null;

    private bool IsStaff => UserId is not null && (Context.User!.IsInRole(Roles.Admin) || Context.User.IsInRole(Roles.Employee));

    /// <summary>Joining reads the database, so one connection may do it only so often. The shop's pages need two or three.</summary>
    private bool MayJoin()
    {
        var count = Context.Items.TryGetValue(Joins, out var value) ? (int)value! : 0;
        Context.Items[Joins] = count + 1;
        return count < MaxJoins;
    }

    private bool MaySignal()
    {
        var now = Environment.TickCount64;
        if (Context.Items.TryGetValue(LastSignal, out var last) && now - (long)last! < 500)
            return false;
        Context.Items[LastSignal] = now;
        return true;
    }
}
