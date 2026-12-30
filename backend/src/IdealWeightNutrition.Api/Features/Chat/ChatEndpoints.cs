using FastEndpoints;
using IdealWeightNutrition.Api.Http;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Chat;

namespace IdealWeightNutrition.Api.Features.Chat;

internal static class ChatHttp
{
    /// <summary>A guest's secret key. A header, because addresses end up in logs.</summary>
    public const string KeyHeader = "X-Chat-Key";

    public const string NotFound = "Chat not found.";

    public static ChatCustomer Customer(HttpContext context) =>
        new(CartHttp.GetUserId(context.User), context.Request.Headers[KeyHeader].FirstOrDefault());
}

public sealed class GetChatEndpoint(IChatService chats) : EndpointWithoutRequest<CustomerChatDto>
{
    public override void Configure()
    {
        Get("chat");
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        HttpContext.Response.Headers.CacheControl = "no-store";
        await Send.OkAsync(await chats.GetOwnAsync(ChatHttp.Customer(HttpContext), Query<int?>("beforeId", isRequired: false), ct), ct);
    }
}

public sealed class StartChatEndpoint(IChatService chats) : Endpoint<StartChatRequest, ChatMessageDto>
{
    public override void Configure()
    {
        Post("chat/start");
        AllowAnonymous();
        Options(o => o.RequireRateLimiting(RateLimitPolicies.PublicForms));
    }

    public override async Task HandleAsync(StartChatRequest req, CancellationToken ct) =>
        await Send.OkAsync(await chats.StartAsync(ChatHttp.Customer(HttpContext), req, ct), ct);
}

public sealed class SendChatMessageEndpoint(IChatService chats) : Endpoint<SendChatMessageRequest, ChatMessageDto>
{
    public override void Configure()
    {
        Post("chat/messages");
        AllowAnonymous();
        Options(o => o.RequireRateLimiting(RateLimitPolicies.Chat));
    }

    public override async Task HandleAsync(SendChatMessageRequest req, CancellationToken ct)
    {
        if (await chats.SendAsync(ChatHttp.Customer(HttpContext), req, ct) is { } message)
            await Send.OkAsync(message, ct);
        else
            ThrowError(ChatHttp.NotFound, StatusCodes.Status404NotFound);
    }
}

public sealed class ReadChatEndpoint(IChatService chats) : Endpoint<ReadChatRequest>
{
    public override void Configure()
    {
        Post("chat/read");
        AllowAnonymous();
    }

    public override async Task HandleAsync(ReadChatRequest req, CancellationToken ct)
    {
        await chats.MarkOwnReadAsync(ChatHttp.Customer(HttpContext), req.UpToId, ct);
        await Send.NoContentAsync(ct);
    }
}
