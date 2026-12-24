namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>
/// Issues and validates the secure token that lets a guest open their own order
/// (the link sent in the order confirmation email). Tokens do not expire; they stop
/// working if the order's email changes or the order is linked to an account.
/// Never issue one from an order number alone: order numbers are easy to guess.
/// </summary>
public interface IOrderAccessTokenService
{
    /// <summary>Token for a guest order, or null when the order belongs to an account or has no email.</summary>
    string? Create(int orderId, string? applicationUserId, string? orderEmail);

    bool IsValid(int orderId, string? applicationUserId, string? orderEmail, string? token);
}
