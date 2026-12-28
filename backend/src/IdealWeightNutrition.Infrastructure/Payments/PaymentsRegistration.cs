using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace IdealWeightNutrition.Infrastructure.Payments;

internal static class PaymentsRegistration
{
    public static IServiceCollection AddPayments(this IServiceCollection services)
    {
        services.AddSingleton<GatewayClients>();
        services.AddScoped<GeideaPayments>();
        services.AddScoped<TamaraPayments>();
        services.AddScoped<TabbyPayments>();
        services.AddScoped<AvailablePaymentMethods>();
        services.AddScoped<OrderSettlement>();
        services.AddScoped<OrderPayments>();
        services.AddScoped<ServicePurchasePayments>();
        services.AddScoped<TamaraWebhook>();
        services.AddScoped<PendingPaymentChecks>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IOrderGateway, OrderGateway>();
        return services;
    }
}
