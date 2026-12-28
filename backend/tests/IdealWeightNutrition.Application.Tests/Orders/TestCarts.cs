using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.Extensions.Caching.Distributed;

namespace IdealWeightNutrition.Application.Tests.Orders;

/// <summary>A cart on a test database. Carts that share a cache share their guests and promo codes.</summary>
internal static class TestCarts
{
    public static CartService Create(AppDbContext db, IDistributedCache cache, IDateTimeProvider clock)
    {
        var guests = new GuestCartStore(cache);
        var holds = new OwnStockHolds(db, guests);
        var promo = new CartPromo(new AppliedPromoStore(cache), new PromoCodeService(db, clock), holds);
        return new CartService(
            db, guests, new CartAvailability(db, clock, holds), new CartPricing(db, guests, promo, clock, holds), promo);
    }
}
