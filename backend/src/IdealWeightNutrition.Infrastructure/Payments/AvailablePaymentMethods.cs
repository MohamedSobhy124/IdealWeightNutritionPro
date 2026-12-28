using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Utility;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>The ways to pay for a given amount, with the reason when one is not offered.</summary>
internal sealed class AvailablePaymentMethods
{
    private readonly GatewayClients _clients;
    private readonly GeideaSettings _geidea;
    private readonly TamaraSettings _tamara;
    private readonly TappySettings _tabby;
    private readonly ILogger<AvailablePaymentMethods> _logger;

    public AvailablePaymentMethods(
        GatewayClients clients,
        IOptions<GeideaSettings> geidea,
        IOptions<TamaraSettings> tamara,
        IOptions<TappySettings> tabby,
        ILogger<AvailablePaymentMethods> logger)
    {
        _clients = clients;
        _geidea = geidea.Value;
        _tamara = tamara.Value;
        _tabby = tabby.Value;
        _logger = logger;
    }

    private sealed record Refusal(string Code, string Text);

    public async Task<PaymentMethodsResponse> GetAsync(decimal amount, CancellationToken cancellationToken) => new()
    {
        Methods =
        [
            Method(PaymentMethods.Cod, "Cash on delivery", null),
            Method(PaymentMethods.Geidea, "Card", WhyNoCard()),
            Method(PaymentMethods.Tamara, "Tamara — Buy now, pay later", await WhyNoTamaraAsync(amount, cancellationToken), _tamara.MinimumOrderAmount),
            Method(PaymentMethods.Tabby, "Tabby — Pay in 4", WhyNoTabby(amount), _tabby.MinimumOrderAmount)
        ]
    };

    private static PaymentMethodOptionDto Method(string id, string label, Refusal? refusal, decimal? minimum = null) => new()
    {
        Id = id,
        Label = label,
        Available = refusal is null,
        UnavailableReasonCode = refusal?.Code,
        UnavailableReason = refusal?.Text,
        MinimumAmount = minimum
    };

    private Refusal? WhyNoCard() =>
        string.IsNullOrWhiteSpace(_geidea.MerchantPublicKey) || string.IsNullOrWhiteSpace(_geidea.MerchantApiPassword)
            ? new(PaymentUnavailableReasons.NotConfigured, "Card payments are not configured.")
            : null;

    private async Task<Refusal?> WhyNoTamaraAsync(decimal amount, CancellationToken cancellationToken)
    {
        if (!_tamara.Enabled)
            return new(PaymentUnavailableReasons.Disabled, "Tamara is disabled.");
        if (amount < _tamara.MinimumOrderAmount)
            return new(PaymentUnavailableReasons.MinAmount, $"Minimum order amount is AED {_tamara.MinimumOrderAmount:0}.");
        if (string.IsNullOrWhiteSpace(_tamara.ApiToken))
            return new(PaymentUnavailableReasons.NotConfigured, "Tamara is not configured.");

        try
        {
            return await _clients.Tamara.IsPaymentAvailableAsync(amount, cancellationToken)
                ? null
                : new(PaymentUnavailableReasons.AmountNotEligible, "Tamara is not available for this order amount.");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Tamara availability check failed");
            return new(PaymentUnavailableReasons.TemporarilyUnavailable, "Tamara is temporarily unavailable.");
        }
    }

    private Refusal? WhyNoTabby(decimal amount)
    {
        if (!_tabby.Enabled)
            return new(PaymentUnavailableReasons.Disabled, "Tabby is disabled.");
        if (amount < _tabby.MinimumOrderAmount)
            return new(PaymentUnavailableReasons.MinAmount, $"Minimum order amount is AED {_tabby.MinimumOrderAmount:0}.");
        return string.IsNullOrWhiteSpace(_tabby.ApiKey)
            ? new(PaymentUnavailableReasons.NotConfigured, "Tabby is not configured.")
            : null;
    }
}
