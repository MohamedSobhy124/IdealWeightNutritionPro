using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Caching;

namespace IdealWeightNutrition.Api.Http;

public static class ShopCacheExtensions
{
    /// <summary>
    /// Keeps the answer for a few minutes, one per address and query. Only for visitors: requests with a
    /// sign-in are never kept. A save in the admin drops all of them.
    /// </summary>
    public static IEndpointConventionBuilder KeepShopAnswer(this IEndpointConventionBuilder endpoint, int minutes) =>
        endpoint.CacheOutput(policy => policy
            .Tag(ShopCache.Tag)
            .Expire(TimeSpan.FromMinutes(minutes))
            .SetVaryByQuery("*"));

    /// <summary>
    /// Kept answers come before the request limits: they cost nothing, so they use up nobody's limit. The
    /// shop's own server needs this. It builds pages for every visitor from one address, and over the limit
    /// it would hand out (and show search engines) pages that say "We could not load this".
    /// </summary>
    public static IApplicationBuilder UseKeptAnswersThenLimits(this IApplicationBuilder app) =>
        app.UseOutputCache().UseRateLimiter();

    /// <summary>
    /// After staff save anything, the shop shows it at once instead of when the kept answers run out.
    /// Done just before the reply leaves, so the page staff open next is already right.
    /// </summary>
    public static IApplicationBuilder UseFreshShopAfterAdminSaves(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (request.Path.StartsWithSegments("/api/admin")
                // A chat reply changes nothing in the shop.
                && !request.Path.StartsWithSegments("/api/admin/chats")
                && !HttpMethods.IsGet(request.Method)
                && !HttpMethods.IsHead(request.Method)
                && !HttpMethods.IsOptions(request.Method))
            {
                context.Response.OnStarting(async () =>
                {
                    if (context.Response.StatusCode >= 400)
                        return;
                    try
                    {
                        await context.RequestServices.GetRequiredService<IShopCache>().ClearAsync(CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        // The save itself worked; the shop catches up when the kept answers run out.
                        context.RequestServices.GetRequiredService<ILoggerFactory>()
                            .CreateLogger("ShopCache")
                            .LogWarning(ex, "Could not clear the kept shop answers.");
                    }
                });
            }

            await next();
        });
}
