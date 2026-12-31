using System.Text.Json;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Services;

namespace IdealWeightNutrition.Application.Tests.Promotions;

public sealed class OfferRulesTests
{
    private static readonly DateTime Day = new(2026, 12, 31);

    /// <summary>The admin forms send the kind of discount by name; the number is still read.</summary>
    [Theory]
    [InlineData("\"Percentage\"", 1)]
    [InlineData("\"FixedAmount\"", 2)]
    [InlineData("2", 2)]
    public void The_admin_forms_can_send_the_kind_of_discount(string sent, int kind)
    {
        var promo = JsonSerializer.Deserialize<UpsertAdminPromoCodeRequest>(
            $$"""{"code":"A","description":"A","discountType":{{sent}}}""", JsonSerializerOptions.Web)!;
        var offer = JsonSerializer.Deserialize<UpsertAdminServiceOfferRequest>(
            $$"""{"serviceSubscriptionId":1,"discountType":{{sent}},"discountValue":5,"startDate":"2026-12-31","endDate":"2026-12-31"}""", JsonSerializerOptions.Web)!;

        Assert.Equal((kind, kind), ((int)promo.DiscountType, (int)offer.DiscountType));
    }

    [Fact]
    public void An_offer_runs_until_the_end_of_its_last_day()
    {
        Assert.Equal(new DateTime(2026, 12, 31, 23, 59, 59), CampaignDates.LastMoment(Day));
        // Saving the form again does not move it.
        Assert.Equal(new DateTime(2026, 12, 31, 23, 59, 59), CampaignDates.LastMoment(CampaignDates.LastMoment(Day)));
        Assert.Equal(Day.AddHours(18), CampaignDates.LastMoment(Day.AddHours(18)));
    }

    [Fact]
    public void A_campaign_may_last_one_day_but_not_end_before_it_starts()
    {
        CampaignDates.Validate(Day, Day);
        Assert.Throws<InvalidOperationException>(() => CampaignDates.Validate(Day, Day.AddDays(-1)));
    }

    [Theory]
    // required flags, stock per item, sets that can be sold
    [InlineData(new[] { false, false }, new[] { 6, 4 }, 2)]
    [InlineData(new[] { false, false }, new[] { 6, 1 }, 0)]
    [InlineData(new[] { true, false }, new[] { 6, 0 }, 3)]
    [InlineData(new bool[0], new int[0], 0)]
    public void A_combo_with_nothing_marked_needs_all_its_items(bool[] required, int[] stock, int sets)
    {
        var combo = new ComboOffer
        {
            Items = required.Select((r, i) => new ComboOfferItem { ProductId = i + 1, Quantity = 2, IsRequired = r }).ToList()
        };
        var products = stock.Select((s, i) => new Product { Id = i + 1, StockQuantity = s }).ToDictionary(p => p.Id);

        Assert.Equal(sets, ComboOfferService.CalculateMaxQuantity(combo, products));
        Assert.Equal(sets > 0, ComboOfferService.IsInStock(combo, products));
        // The order takes its stock by the same rule.
        var blocking = StockParts.Of(1, null, null, combo).Count(p => p.Required);
        Assert.Equal(required.Any(r => r) ? required.Count(r => r) : required.Length, blocking);
    }

    [Fact]
    public void The_best_running_service_offer_wins_whatever_its_kind()
    {
        ServiceOffer Offer(int id, ServiceDiscountType type, decimal value, int endsIn = 5, bool active = true) => new()
        {
            Id = id, DiscountType = type, DiscountValue = value, IsActive = active,
            StartDate = Day.AddDays(-5), EndDate = Day.AddDays(endsIn)
        };
        var service = new ServiceSubscription
        {
            Price = 400,
            Offers =
            [
                Offer(1, ServiceDiscountType.FixedAmount, 60),
                Offer(2, ServiceDiscountType.Percentage, 50),
                Offer(3, ServiceDiscountType.Percentage, 90, endsIn: -1),
                Offer(4, ServiceDiscountType.Percentage, 95, active: false)
            ]
        };

        var best = ServiceOfferPrices.Active(service, Day);

        Assert.Equal([2, 1], best.Select(o => o.Id));
        Assert.Equal(200, ServiceOfferPrices.PriceWith(400, best[0]));
        Assert.Equal(0, ServiceOfferPrices.PriceWith(400, Offer(5, ServiceDiscountType.FixedAmount, 900)));
    }
}
