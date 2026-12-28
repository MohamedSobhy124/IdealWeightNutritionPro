using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Payments;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdealWeightNutrition.Application.Tests.Payments;

/// <summary>The app's own payment classes, registered like in the app, with stand-ins for what is around them.</summary>
internal static class TestPayments
{
    public static ServiceProvider Create(AppDbContext db, Action<IServiceCollection>? with = null)
    {
        var services = new ServiceCollection().AddLogging().AddOptions().AddPayments();
        services.AddSingleton(db);
        services.AddSingleton<IDateTimeProvider, Clock>();
        services.AddSingleton<IPromoCodeService, PromoCodeService>();
        services.AddSingleton<IInventoryService>(all => new InventoryService(
            db, all.GetRequiredService<IDateTimeProvider>(), NoOp<IAdminNotificationService>.Create(),
            NoOp<IStockNotificationFulfillmentService>.Create(), null!, NullLogger<InventoryService>.Instance));
        services.AddSingleton<IOrderAccessTokenService>(new OrderAccessTokenService(new EphemeralDataProtectionProvider()));
        services.AddSingleton(NoOp<ICartService>.Create());
        services.AddSingleton(NoOp<IOrderNotificationService>.Create());
        services.AddSingleton(NoOp<IAdminNotificationService>.Create());
        with?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => DateTime.UtcNow;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
