using System.Text.Json;
using IdealWeightNutrition.Domain.Cart;
using Microsoft.Extensions.Caching.Distributed;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class GuestCartStore(IDistributedCache cache)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static string Key(string cartId) => $"guest-cart:{cartId}";

    public async Task<GuestCart> GetAsync(string cartId, CancellationToken ct)
    {
        var json = await cache.GetStringAsync(Key(cartId), ct);
        return string.IsNullOrEmpty(json)
            ? new GuestCart()
            : JsonSerializer.Deserialize<GuestCart>(json, JsonOptions) ?? new GuestCart();
    }

    public Task SaveAsync(string cartId, GuestCart cart, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(cart, JsonOptions);
        return cache.SetStringAsync(
            Key(cartId),
            json,
            new DistributedCacheEntryOptions { SlidingExpiration = TimeSpan.FromDays(14) },
            ct);
    }

    public Task RemoveAsync(string cartId, CancellationToken ct) =>
        cache.RemoveAsync(Key(cartId), ct);
}
