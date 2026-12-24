using System.Security.Claims;
using FastEndpoints;

using IdealWeightNutrition.Api.Http;

using IdealWeightNutrition.Application.Abstractions;

using IdealWeightNutrition.Contracts.Newsletter;

using AuthPolicies = IdealWeightNutrition.Domain.Constants.Policies;



namespace IdealWeightNutrition.Api.Features.Newsletter;



public sealed class SubscribeNewsletterEndpoint : Endpoint<NewsletterSubscribeRequest, NewsletterSubscribeResponse>
{
    private readonly INewsletterService _newsletter;

    public SubscribeNewsletterEndpoint(INewsletterService newsletter) => _newsletter = newsletter;

    public override void Configure()
    {
        Post("newsletter/subscribe");
        AllowAnonymous();
        Options(o => o.RequireRateLimiting(RateLimitPolicies.PublicForms));
    }

    public override async Task HandleAsync(NewsletterSubscribeRequest req, CancellationToken ct)
    {
        var email = string.IsNullOrWhiteSpace(req.Email) ? NewsletterHttp.OwnEmail(User) : req.Email.Trim();
        if (string.IsNullOrWhiteSpace(email))
        {
            ThrowError("Email is required.", StatusCodes.Status400BadRequest);
            return;
        }

        try
        {
            var result = await _newsletter.SubscribeAsync(email, req.Source ?? "Storefront", ct);
            await Send.OkAsync(result, ct);
        }
        catch (InvalidOperationException ex) when (ex.IsForCaller())
        {
            ThrowError(ex.Message, StatusCodes.Status400BadRequest);
        }
    }
}

/// <summary>Only for the signed-in customer's own address: who else is subscribed is nobody's business.</summary>
public sealed class GetNewsletterStatusEndpoint : EndpointWithoutRequest<NewsletterStatusResponse>
{
    private readonly INewsletterService _newsletter;

    public GetNewsletterStatusEndpoint(INewsletterService newsletter) => _newsletter = newsletter;

    public override void Configure()
    {
        Get("newsletter/status");
        Options(o => o.RequireRateLimiting(RateLimitPolicies.Api));
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var email = NewsletterHttp.OwnEmail(User);
        await Send.OkAsync(
            string.IsNullOrWhiteSpace(email)
                ? new NewsletterStatusResponse { IsSubscribed = false }
                : await _newsletter.GetStatusAsync(email, ct),
            ct);
    }
}

public sealed class UnsubscribeNewsletterEndpoint : Endpoint<NewsletterUnsubscribeRequest, NewsletterUnsubscribeResponse>
{
    private readonly INewsletterService _newsletter;

    public UnsubscribeNewsletterEndpoint(INewsletterService newsletter) => _newsletter = newsletter;

    public override void Configure()
    {
        Post("newsletter/unsubscribe");
        AllowAnonymous();
        Options(o => o.RequireRateLimiting(RateLimitPolicies.PublicForms));
    }

    public override async Task HandleAsync(NewsletterUnsubscribeRequest req, CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(await UnsubscribeAsync(req, ct), ct);
        }
        catch (InvalidOperationException ex) when (ex.IsForCaller())
        {
            ThrowError(ex.Message, StatusCodes.Status400BadRequest);
        }
    }

    private Task<NewsletterUnsubscribeResponse> UnsubscribeAsync(NewsletterUnsubscribeRequest req, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(req.Token))
            return _newsletter.UnsubscribeWithTokenAsync(req.Token, ct);

        var own = NewsletterHttp.OwnEmail(User);
        var email = string.IsNullOrWhiteSpace(req.Email) ? own : req.Email.Trim();
        if (string.IsNullOrWhiteSpace(email))
            ThrowError("Email is required.", StatusCodes.Status400BadRequest);

        return string.Equals(email, own, StringComparison.OrdinalIgnoreCase)
            ? _newsletter.UnsubscribeAsync(email!, ct)
            : _newsletter.SendUnsubscribeLinkAsync(email!, ct);
    }
}

internal static class NewsletterHttp
{
    /// <summary>The signed-in customer's address; null for a guest.</summary>
    public static string? OwnEmail(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.Email) : null;
}
