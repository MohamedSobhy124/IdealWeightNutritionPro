using FastEndpoints;
using IdealWeightNutrition.Api.Features.Chat;
using IdealWeightNutrition.Api.Http;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Chat;
using IdealWeightNutrition.Contracts.Common;
using AuthPolicies = IdealWeightNutrition.Domain.Constants.Policies;

namespace IdealWeightNutrition.Api.Features.Admin;

public sealed class ListAdminChatsEndpoint(IChatService chats) : Endpoint<ChatListQuery, PagedResult<ChatConversationDto>>
{
    public override void Configure()
    {
        Get("admin/chats");
        Policies(AuthPolicies.Employee);
    }

    public override async Task HandleAsync(ChatListQuery req, CancellationToken ct) =>
        await Send.OkAsync(await chats.ListAsync(req, ct), ct);
}

public sealed class CountUnreadAdminChatsEndpoint(IChatService chats) : EndpointWithoutRequest<ChatUnreadDto>
{
    public override void Configure()
    {
        Get("admin/chats/unread");
        Policies(AuthPolicies.Employee);
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(new ChatUnreadDto { Count = await chats.CountUnreadAsync(ct) }, ct);
}

public sealed class GetAdminChatEndpoint(IChatService chats) : EndpointWithoutRequest<StaffChatDto>
{
    public override void Configure()
    {
        Get("admin/chats/{chatId:int}");
        Policies(AuthPolicies.Employee);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (await chats.GetAsync(Route<int>("chatId"), Query<int?>("beforeId", isRequired: false), ct) is { } chat)
            await Send.OkAsync(chat, ct);
        else
            ThrowError(ChatHttp.NotFound, StatusCodes.Status404NotFound);
    }
}

public sealed class ReplyAdminChatEndpoint(IChatService chats) : Endpoint<SendChatMessageRequest, ChatMessageDto>
{
    public override void Configure()
    {
        Post("admin/chats/{chatId:int}/messages");
        Policies(AuthPolicies.Employee);
    }

    public override async Task HandleAsync(SendChatMessageRequest req, CancellationToken ct)
    {
        if (await chats.ReplyAsync(Route<int>("chatId"), CartHttp.GetUserId(User)!, req, ct) is { } message)
            await Send.OkAsync(message, ct);
        else
            ThrowError(ChatHttp.NotFound, StatusCodes.Status404NotFound);
    }
}

public sealed class ReadAdminChatEndpoint(IChatService chats) : Endpoint<ReadChatRequest>
{
    public override void Configure()
    {
        Post("admin/chats/{chatId:int}/read");
        Policies(AuthPolicies.Employee);
    }

    public override async Task HandleAsync(ReadChatRequest req, CancellationToken ct)
    {
        if (await chats.MarkReadAsync(Route<int>("chatId"), req.UpToId, ct))
            await Send.NoContentAsync(ct);
        else
            ThrowError(ChatHttp.NotFound, StatusCodes.Status404NotFound);
    }
}

public abstract class SetAdminChatClosedEndpoint(IChatService chats, bool closed) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Post($"admin/chats/{{chatId:int}}/{(closed ? "close" : "reopen")}");
        Policies(AuthPolicies.Employee);
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (await chats.SetClosedAsync(Route<int>("chatId"), closed, ct))
            await Send.NoContentAsync(ct);
        else
            ThrowError(ChatHttp.NotFound, StatusCodes.Status404NotFound);
    }
}

public sealed class CloseAdminChatEndpoint(IChatService chats) : SetAdminChatClosedEndpoint(chats, closed: true);

public sealed class ReopenAdminChatEndpoint(IChatService chats) : SetAdminChatClosedEndpoint(chats, closed: false);
