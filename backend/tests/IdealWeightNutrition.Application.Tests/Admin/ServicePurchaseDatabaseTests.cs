using System.Text;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Application.Tests.Admin;

/// <summary>PAY-21: what staff see about the money of a service purchase.</summary>
[Trait("Category", "Database")]
public sealed class ServicePurchaseDatabaseTests(LocalDbFixture fixture) : IClassFixture<LocalDbFixture>
{
    [Fact]
    public async Task The_discount_is_taken_off_once()
    {
        await using var db = fixture.CreateContext();
        var purchase = await PurchaseAsync(db, "Approved", total: 105, discount: 95, amountPaid: 105);

        var shown = (await Purchases(db).GetAsync(purchase.Id))!;

        Assert.Equal((105m, 95m, 5m, 105m), (shown.TotalAmount, shown.DiscountAmount, shown.VatAmount, shown.AmountPaid));
        Assert.Contains(",100.00,5.00,105.00,95.00,105.00,0.00,", await RowAsync(db, purchase));
    }

    [Theory]
    [InlineData(PaymentStatuses.Pending, "Active", 0, 500)]
    [InlineData("Approved", "Active", 150, 350)]
    [InlineData(PaymentStatuses.Rejected, "Cancelled", 0, 0)]
    [InlineData(PaymentStatuses.Refunded, "Cancelled", 150, 0)]
    public async Task Nothing_counts_as_paid_before_the_payment_is_confirmed(string payment, string status, int paid, int remaining)
    {
        await using var db = fixture.CreateContext();
        var purchase = await PurchaseAsync(db, payment, total: 500, discount: 0, amountPaid: 150, status);

        var shown = (await Purchases(db).GetAsync(purchase.Id))!;

        Assert.Equal((paid, 150m), (shown.AmountPaid, shown.AmountRequested));
        Assert.Contains($",{paid}.00,{remaining}.00,", await RowAsync(db, purchase));
    }

    [Fact]
    public async Task Staff_cannot_change_the_amount_a_customer_is_still_asked_to_pay()
    {
        await using var db = fixture.CreateContext();
        var purchase = await PurchaseAsync(db, PaymentStatuses.Pending, total: 500, discount: 0, amountPaid: 150);
        var service = Purchases(db);

        // Saving another field sends the paid amount along, which is still 0.
        var saved = await service.UpdateAsync(purchase.Id, new UpdateAdminServicePurchaseRequest { ServiceStatus = "Suspended", AmountPaid = 0 });
        Assert.Equal(0, saved.AmountPaid);
        Assert.Equal(150, await StoredAsync(purchase));

        var approved = await service.UpdateAsync(purchase.Id, new UpdateAdminServicePurchaseRequest { PaymentStatus = "Approved", AmountPaid = 200 });
        Assert.Equal(200, approved.AmountPaid);
        Assert.Equal(200, await StoredAsync(purchase));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateAsync(purchase.Id, new UpdateAdminServicePurchaseRequest { AmountPaid = 501 }));
    }

    private static AdminServicePurchaseService Purchases(AppDbContext db) => new(db, NoOp<IPromoCodeService>.Create());

    private async Task<decimal> StoredAsync(ServicePurchase purchase)
    {
        await using var db = fixture.CreateContext();
        return await db.ServicePurchases.Where(p => p.Id == purchase.Id).Select(p => p.AmountPaid).SingleAsync();
    }

    private static async Task<string> RowAsync(AppDbContext db, ServicePurchase purchase)
    {
        var csv = await Purchases(db).ExportCsvAsync(new AdminServicePurchaseQuery { Search = purchase.GuestEmail });
        return Encoding.UTF8.GetString(csv).Split(Environment.NewLine)[1];
    }

    private static async Task<ServicePurchase> PurchaseAsync(
        AppDbContext db, string payment, decimal total, decimal discount, decimal amountPaid, string status = "Active")
    {
        var purchase = new ServicePurchase
        {
            ServiceSubscription = new ServiceSubscription { Title = "Plan", Price = total + discount },
            GuestName = "Guest", GuestEmail = $"{Guid.NewGuid():N}@example.test", GuestPhone = "0",
            TotalAmount = total, DiscountAmount = discount, AmountPaid = amountPaid,
            PaymentStatus = payment, Status = status, PurchaseDate = new DateTime(2026, 12, 20)
        };
        db.ServicePurchases.Add(purchase);
        await db.SaveChangesAsync();
        return purchase;
    }
}
