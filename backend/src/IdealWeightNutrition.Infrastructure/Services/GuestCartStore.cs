using System.Text.Json;
using IdealWeightNutrition.Domain.Cart;
using Microsoft.Extensions.Caching.Distributed;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class GuestCartStore(IDistributedCache cache)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static string Key(string cartId) => $"guest-cart:{cartId}";

    /// <summary>Carts share these by their id, so a few are enough and none has to be cleaned up.</summary>
    private static readonly SemaphoreSlim[] Turns = Enumerable.Range(0, 128).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    /// <summary>
    /// Other changes to this cart wait until the result is disposed. A cart is read, changed and saved
    /// whole, so without it one of two changes at the same moment is lost. Take it once per change: it
    /// waits for itself. It works within this server, which is where all requests for the shop arrive.
    /// </summary>
    public static async Task<IDisposable> LockAsync(string cartId, CancellationToken ct)
    {
        var turn = Turns[(uint)cartId.GetHashCode() % Turns.Length];
        await turn.WaitAsync(ct);
        return new Turn(turn);
    }

    private sealed class Turn(SemaphoreSlim turn) : IDisposable
    {
        public void Dispose() => turn.Release();
    }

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
