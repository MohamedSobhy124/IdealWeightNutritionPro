using IdealWeightNutrition.Domain.Services;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>The price of a service with its offers: the same on the service page and at checkout.</summary>
internal static class ServiceOfferPrices
{
    /// <summary>Offers that run now, best for the customer first.</summary>
    public static List<ServiceOffer> Active(ServiceSubscription service, DateTime now) =>
        service.Offers
            .Where(o => o.IsActive && o.StartDate <= now && o.EndDate >= now)
            .OrderBy(o => PriceWith(service.Price, o))
            .ThenBy(o => o.Id)
            .ToList();

    public static decimal PriceWith(decimal price, ServiceOffer offer)
    {
        var discount = offer.DiscountType == ServiceDiscountType.Percentage
            ? price * offer.DiscountValue / 100m
            : offer.DiscountValue;
        return Math.Max(0, Math.Round(price - discount, 2, MidpointRounding.AwayFromZero));
    }
}
