using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;

namespace IdealWeightNutrition.Application.Tests.Orders;

public sealed class OrderAccessTokenServiceTests
{
    private readonly OrderAccessTokenService _tokens = new(new EphemeralDataProtectionProvider());

    [Fact]
    public void Guest_token_is_valid_for_its_own_order()
    {
        var token = _tokens.Create(191, null, "Guest@Example.com");

        Assert.NotNull(token);
        Assert.True(_tokens.IsValid(191, null, " guest@example.com ", token));
    }

    [Fact]
    public void Token_is_rejected_for_another_order()
    {
        var token = _tokens.Create(191, null, "guest@example.com");

        Assert.False(_tokens.IsValid(192, null, "guest@example.com", token));
    }

    [Fact]
    public void Token_stops_working_when_order_email_changes()
    {
        var token = _tokens.Create(191, null, "guest@example.com");

        Assert.False(_tokens.IsValid(191, null, "other@example.com", token));
    }

    [Fact]
    public void Account_orders_get_no_token_and_reject_guest_tokens()
    {
        var token = _tokens.Create(191, null, "guest@example.com");

        Assert.Null(_tokens.Create(191, "user-1", "guest@example.com"));
        Assert.False(_tokens.IsValid(191, "user-1", "guest@example.com", token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public void Missing_or_tampered_token_is_rejected(string? token)
    {
        Assert.False(_tokens.IsValid(191, null, "guest@example.com", token));
    }

    [Fact]
    public void Token_from_another_key_ring_is_rejected()
    {
        var foreign = new OrderAccessTokenService(new EphemeralDataProtectionProvider())
            .Create(191, null, "guest@example.com");

        Assert.False(_tokens.IsValid(191, null, "guest@example.com", foreign));
    }

    [Fact]
    public void Tokens_issued_before_the_leak_was_fixed_are_rejected()
    {
        var keys = new EphemeralDataProtectionProvider();
        var old = keys.CreateProtector("IWN.GuestOrderAccess.v1").Protect("191|guest@example.com");

        Assert.False(new OrderAccessTokenService(keys).IsValid(191, null, "guest@example.com", old));
    }
}
