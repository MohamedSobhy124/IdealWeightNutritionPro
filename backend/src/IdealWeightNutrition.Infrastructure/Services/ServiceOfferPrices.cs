using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Utility;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>The price of a service with its offers: the same on the service page and at checkout.</summary>
internal static class ServiceOfferPrices
{
    /// <summary>Offers that run now for everyone, best for the customer first.</summary>
    public static List<ServiceOffer> Active(ServiceSubscription service, DateTime now) =>
        Running(service, now).Where(o => o.PromoCodeId is not > 0).ToList();

    /// <summary>The best running offer for each promo code. Only a customer who enters the code gets it.</summary>
    public static Dictionary<int, ServiceOffer> WithCode(ServiceSubscription service, DateTime now) =>
        Running(service, now).Where(o => o.PromoCodeId is > 0)
            .GroupBy(o => o.PromoCodeId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

    private static IEnumerable<ServiceOffer> Running(ServiceSubscription service, DateTime now) =>
        service.Offers
            .Where(o => o.IsActive && o.StartDate <= now && o.EndDate >= now)
            .OrderBy(o => PriceWith(service.Price, o))
            .ThenBy(o => o.Id);

    public static decimal PriceWith(decimal price, ServiceOffer offer)
    {
        var discount = offer.DiscountType == ServiceDiscountType.Percentage
            ? price * offer.DiscountValue / 100m
            : offer.DiscountValue;
        return Math.Max(0, Prices.Round(price - discount));
    }
}
