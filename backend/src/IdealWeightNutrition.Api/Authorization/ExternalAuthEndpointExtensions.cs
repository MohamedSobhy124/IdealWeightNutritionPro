using System.Security.Cryptography;
using System.Text.Json;
using IdealWeightNutrition.Api.Http;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Auth;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Api.Authorization;

public static class ExternalAuthEndpointExtensions
{
    private static readonly TimeSpan LoginCodeLifetime = TimeSpan.FromSeconds(60);

    public static WebApplication MapExternalAuthEndpoints(this WebApplication app)
    {
        app.MapGet("/api/auth/external/google", (HttpContext ctx, IOptions<AppUrlOptions> urls) =>
        {
            var returnUrl = ReturnUrlValidator.Resolve(ctx.Request.Query["returnUrl"].ToString(), urls.Value.FrontendBaseUrl);

            var props = new AuthenticationProperties
            {
                RedirectUri = "/api/auth/external/google/callback",
                Items = { ["returnUrl"] = returnUrl }
            };

            return Results.Challenge(props, [GoogleDefaults.AuthenticationScheme]);
        }).AllowAnonymous();

        app.MapGet("/api/auth/external/google/callback", async (
            HttpContext ctx,
            IAuthService auth,
            ICartService cart,
            IDistributedCache cache,
            IOptions<AppUrlOptions> urls,
            CancellationToken ct) =>
        {
            var failUrl = $"{urls.Value.FrontendBaseUrl.TrimEnd('/')}/auth/login?error=google";

            var authenticate = await ctx.AuthenticateAsync(ExternalAuthSchemes.ExternalCookie);
            if (!authenticate.Succeeded || authenticate.Principal is null)
                return Results.Redirect(failUrl);

            var result = await auth.LoginWithGoogleAsync(authenticate.Principal, ct);
            await ctx.SignOutAsync(ExternalAuthSchemes.ExternalCookie);

            if (!result.Succeeded || result.Value is null)
                return Results.Redirect(failUrl);

            await AuthCartMerge.MergeGuestCartIfPresentAsync(ctx, cart, result.Value.UserId, ct);

            // Re-validate: the stored value came from the auth cookie round-trip.
            var storedReturnUrl = authenticate.Properties?.Items.TryGetValue("returnUrl", out var stored) == true ? stored : null;
            var returnUrl = ReturnUrlValidator.Resolve(storedReturnUrl, urls.Value.FrontendBaseUrl);

            // Tokens never go in the URL (browser history, logs, Referer). Hand out a short-lived,
            // single-use code that the SPA exchanges for the tokens via POST.
            var code = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            await cache.SetStringAsync(
                LoginCodeKey(code),
                JsonSerializer.Serialize(result.Value),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = LoginCodeLifetime },
                ct);

            return Results.Redirect(QueryHelpers.AddQueryString(returnUrl, "code", code));
        }).AllowAnonymous();

        app.MapPost("/api/auth/external/exchange", async (
            ExternalLoginExchangeRequest request,
            IDistributedCache cache,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 128)
                return Results.BadRequest(new { message = "Invalid or expired sign-in code." });

            var key = LoginCodeKey(request.Code.Trim());
            var json = await cache.GetStringAsync(key, ct);
            if (string.IsNullOrEmpty(json))
                return Results.BadRequest(new { message = "Invalid or expired sign-in code." });

            await cache.RemoveAsync(key, ct);
            var tokens = JsonSerializer.Deserialize<AuthTokenResponse>(json);
            return tokens is null
                ? Results.BadRequest(new { message = "Invalid or expired sign-in code." })
                : Results.Ok(tokens);
        })
        .AllowAnonymous()
        .RequireRateLimiting(RateLimitPolicies.Auth);

        return app;
    }

    private static string LoginCodeKey(string code) => $"google-login-code:{code}";
}

public sealed class ExternalLoginExchangeRequest
{
    public string? Code { get; init; }
}
