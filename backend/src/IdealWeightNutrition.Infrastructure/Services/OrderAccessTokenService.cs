using System.Security.Cryptography;
using IdealWeightNutrition.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class OrderAccessTokenService : IOrderAccessTokenService
{
    // v2: the payment return addresses used to hand out v1 tokens to anyone who knew an order
    // number, so every v1 token is refused. Guests get a new link from Track Order.
    private const string Purpose = "IWN.GuestOrderAccess.v2";

    private readonly IDataProtector _protector;
    private readonly ILogger<OrderAccessTokenService> _logger;

    public OrderAccessTokenService(
        IDataProtectionProvider dataProtection,
        ILogger<OrderAccessTokenService>? logger = null)
    {
        _protector = dataProtection.CreateProtector(Purpose);
        _logger = logger ?? NullLogger<OrderAccessTokenService>.Instance;
    }

    public string? Create(int orderId, string? applicationUserId, string? orderEmail)
    {
        var email = Normalize(orderEmail);
        if (orderId <= 0 || !string.IsNullOrEmpty(applicationUserId) || email is null)
            return null;

        return _protector.Protect($"{orderId}|{email}");
    }

    public bool IsValid(int orderId, string? applicationUserId, string? orderEmail, string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !string.IsNullOrEmpty(applicationUserId))
            return false;

        var email = Normalize(orderEmail);
        if (email is null)
            return false;

        string payload;
        try
        {
            payload = _protector.Unprotect(token.Trim());
        }
        catch (CryptographicException ex)
        {
            // e.g. "The key {id} was not found in the key ring" = the signing key was lost.
            _logger.LogWarning("Order #{OrderId} access token rejected: {Reason}", orderId, ex.Message);
            return false;
        }

        var separator = payload.IndexOf('|');
        if (separator <= 0)
            return false;

        var valid = int.TryParse(payload.AsSpan(0, separator), out var tokenOrderId)
                    && tokenOrderId == orderId
                    && string.Equals(payload[(separator + 1)..], email, StringComparison.Ordinal);
        if (!valid)
            _logger.LogWarning("Order #{OrderId} access token is for another order or an old email address.", orderId);
        return valid;
    }

    private static string? Normalize(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
}
