using System.Security.Cryptography;
using System.Text;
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
            var challenge = ctx.Request.Query["challenge"].ToString();
            if (!SignInProof.IsChallenge(challenge))
                return Results.Redirect(GoogleFailedUrl(urls.Value));

            var props = new AuthenticationProperties
            {
                RedirectUri = "/api/auth/external/google/callback",
                Items = { ["returnUrl"] = returnUrl, [ChallengeItem] = challenge }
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
            var failUrl = GoogleFailedUrl(urls.Value);

            var authenticate = await ctx.AuthenticateAsync(ExternalAuthSchemes.ExternalCookie);
            if (!authenticate.Succeeded || authenticate.Principal is null)
                return Results.Redirect(failUrl);

            if (authenticate.Properties?.Items.TryGetValue(ChallengeItem, out var challenge) != true
                || !SignInProof.IsChallenge(challenge))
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
            // single-use code that the SPA exchanges for the tokens via POST. Only the browser that
            // started the sign-in can do that: it kept the secret behind the challenge. Otherwise a
            // link with someone else's code would sign a customer in to a stranger's account.
            var code = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            await cache.SetStringAsync(
                LoginCodeKey(code),
                JsonSerializer.Serialize(new WaitingSignIn(challenge!, result.Value)),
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
            var waiting = JsonSerializer.Deserialize<WaitingSignIn>(json);
            return waiting is not null && SignInProof.Matches(request.Verifier, waiting.Challenge)
                ? Results.Ok(waiting.Tokens)
                : Results.BadRequest(new { message = "Invalid or expired sign-in code." });
        })
        .AllowAnonymous()
        .RequireRateLimiting(RateLimitPolicies.Auth);

        return app;
    }

    private const string ChallengeItem = "challenge";

    internal sealed record WaitingSignIn(string Challenge, AuthTokenResponse Tokens);

    private static string GoogleFailedUrl(AppUrlOptions urls) =>
        $"{urls.FrontendBaseUrl.TrimEnd('/')}/auth/login?error=google";

    internal static string LoginCodeKey(string code) => $"google-login-code:{code}";
}

public sealed class ExternalLoginExchangeRequest
{
    public string? Code { get; init; }

    /// <summary>The secret this browser kept when it started the sign-in.</summary>
    public string? Verifier { get; init; }
}

/// <summary>
/// The browser keeps a random secret (verifier) and sends only its SHA-256 (challenge) when the sign-in
/// starts, as in OAuth's PKCE. A cookie would not do: the shop and the API are on different sites.
/// </summary>
internal static class SignInProof
{
    private const int ChallengeLength = 43;

    public static bool IsChallenge(string? value) =>
        value is { Length: ChallengeLength } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static bool Matches(string? verifier, string challenge) =>
        verifier is { Length: >= 32 and <= 128 }
        && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))),
            Encoding.ASCII.GetBytes(challenge));
}
