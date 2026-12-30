using IdealWeightNutrition.Api.Hubs;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Chat;
using Microsoft.AspNetCore.SignalR;

namespace IdealWeightNutrition.Api.Services;

internal sealed class ChatRealtime(IHubContext<ChatHub> hub, ILogger<ChatRealtime> logger) : IChatRealtime
{
    public Task MessageAsync(ChatConversationDto conversation, ChatMessageDto message) => SafelyAsync(async () =>
    {
        await hub.Clients.Group(ChatHub.ChatGroup(conversation.Id)).SendAsync("message", message);
        await hub.Clients.Group(ChatHub.StaffGroup).SendAsync("staffMessage", conversation, message);
    });

    public Task ReadAsync(int conversationId, bool byStaff, int upToId) => SafelyAsync(() =>
        hub.Clients.Groups(ChatHub.ChatGroup(conversationId), ChatHub.StaffGroup).SendAsync("read", conversationId, byStaff, upToId));

    public Task ChangedAsync(ChatConversationDto conversation) => SafelyAsync(async () =>
    {
        await hub.Clients.Group(ChatHub.ChatGroup(conversation.Id)).SendAsync("closed", conversation.IsClosed);
        await hub.Clients.Group(ChatHub.StaffGroup).SendAsync("changed", conversation);
    });

    public Task RemovedAsync(int conversationId) => SafelyAsync(() =>
        hub.Clients.Group(ChatHub.StaffGroup).SendAsync("removed", conversationId));

    /// <summary>The message is stored. Whoever missed the live signal gets it with the next look.</summary>
    private async Task SafelyAsync(Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "A live chat signal could not be sent");
        }
    }
}
