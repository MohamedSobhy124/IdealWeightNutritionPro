using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace IdealWeightNutrition.Application.Tests.Auth;

public class OtpServiceTests
{
    private const string Email = "Guest@Example.com";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 24, 10, 0, 0, TimeSpan.Zero));
    private readonly OtpService _otp;

    public OtpServiceTests()
    {
        IDistributedCache cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        _otp = new OtpService(cache, _time);
    }

    private async Task<string> IssueAsync(OtpPurpose purpose = OtpPurpose.Checkout)
    {
        var issued = await _otp.IssueOtpAsync(Email, purpose);
        Assert.True(issued.Succeeded, issued.Message);
        return issued.Otp!;
    }

    private static string WrongCode(string code) => code == "123456" ? "654321" : "123456";

    [Fact]
    public async Task Issued_code_is_six_digits_and_verifies_case_insensitively_on_email()
    {
        var code = await IssueAsync();

        Assert.Matches("^[0-9]{6}$", code);
        var result = await _otp.VerifyOtpAsync("  guest@example.COM ", code, OtpPurpose.Checkout);
        Assert.True(result.IsValid);
        Assert.True(await _otp.IsEmailVerifiedAsync(Email, OtpPurpose.Checkout));
    }

    [Fact]
    public async Task Wrong_guess_does_not_extend_code_lifetime()
    {
        var code = await IssueAsync();

        _time.Advance(TimeSpan.FromMinutes(9));
        Assert.False((await _otp.VerifyOtpAsync(Email, WrongCode(code), OtpPurpose.Checkout)).IsValid);

        // Original expiry was T+10min; a re-saved entry must not live until T+19min.
        _time.Advance(TimeSpan.FromMinutes(2));
        var result = await _otp.VerifyOtpAsync(Email, code, OtpPurpose.Checkout);

        Assert.False(result.IsValid);
        Assert.Contains("expired", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Fifth_wrong_guess_locks_the_code()
    {
        var code = await IssueAsync();

        for (var i = 0; i < OtpService.MaxAttempts; i++)
            Assert.False((await _otp.VerifyOtpAsync(Email, WrongCode(code), OtpPurpose.Checkout)).IsValid);

        var result = await _otp.VerifyOtpAsync(Email, code, OtpPurpose.Checkout);
        Assert.False(result.IsValid);
        Assert.False(await _otp.IsEmailVerifiedAsync(Email, OtpPurpose.Checkout));
    }

    [Fact]
    public async Task Second_send_within_cooldown_is_refused_with_retry_after()
    {
        await IssueAsync();
        _time.Advance(TimeSpan.FromSeconds(20));

        var second = await _otp.IssueOtpAsync(Email, OtpPurpose.Checkout);

        Assert.False(second.Succeeded);
        Assert.Null(second.Otp);
        Assert.Equal(40, second.RetryAfterSeconds);

        _time.Advance(TimeSpan.FromSeconds(40));
        Assert.True((await _otp.IssueOtpAsync(Email, OtpPurpose.Checkout)).Succeeded);
    }

    [Fact]
    public async Task Hourly_send_cap_is_enforced_and_resets_after_window()
    {
        for (var i = 0; i < OtpService.MaxSendsPerWindow; i++)
        {
            await IssueAsync();
            _time.Advance(OtpService.SendCooldown);
        }

        var capped = await _otp.IssueOtpAsync(Email, OtpPurpose.Checkout);
        Assert.False(capped.Succeeded);
        Assert.True(capped.RetryAfterSeconds > 0);

        _time.Advance(OtpService.SendWindow);
        Assert.True((await _otp.IssueOtpAsync(Email, OtpPurpose.Checkout)).Succeeded);
    }

    [Fact]
    public async Task Reissuing_replaces_the_previous_code()
    {
        var first = await IssueAsync();
        _time.Advance(OtpService.SendCooldown);
        var second = await IssueAsync();

        if (first != second)
            Assert.False((await _otp.VerifyOtpAsync(Email, first, OtpPurpose.Checkout)).IsValid);
        Assert.True((await _otp.VerifyOtpAsync(Email, second, OtpPurpose.Checkout)).IsValid);
    }

    [Fact]
    public async Task Verification_can_only_be_consumed_once()
    {
        var code = await IssueAsync();
        await _otp.VerifyOtpAsync(Email, code, OtpPurpose.Checkout);

        Assert.True(await _otp.ConsumeVerificationAsync(Email, OtpPurpose.Checkout));
        Assert.False(await _otp.ConsumeVerificationAsync(Email, OtpPurpose.Checkout));
        Assert.False(await _otp.IsEmailVerifiedAsync(Email, OtpPurpose.Checkout));
    }

    [Fact]
    public async Task Verification_expires_after_thirty_minutes()
    {
        var code = await IssueAsync();
        await _otp.VerifyOtpAsync(Email, code, OtpPurpose.Checkout);

        _time.Advance(OtpService.VerifiedLifetime + TimeSpan.FromSeconds(1));

        Assert.False(await _otp.IsEmailVerifiedAsync(Email, OtpPurpose.Checkout));
    }

    [Fact]
    public async Task Purposes_do_not_unlock_each_other()
    {
        var code = await IssueAsync(OtpPurpose.Checkout);

        Assert.False((await _otp.VerifyOtpAsync(Email, code, OtpPurpose.ServiceCheckout)).IsValid);

        await _otp.VerifyOtpAsync(Email, code, OtpPurpose.Checkout);
        Assert.False(await _otp.IsEmailVerifiedAsync(Email, OtpPurpose.ServiceCheckout));
        Assert.False(await _otp.IsEmailVerifiedAsync(Email, OtpPurpose.Registration));

        // Cooldown is per purpose too: a checkout send doesn't block a service-checkout send.
        Assert.True((await _otp.IssueOtpAsync(Email, OtpPurpose.ServiceCheckout)).Succeeded);
    }

    [Fact]
    public async Task Discarded_code_can_no_longer_be_verified()
    {
        var code = await IssueAsync();
        await _otp.DiscardOtpAsync(Email, OtpPurpose.Checkout);

        Assert.False((await _otp.VerifyOtpAsync(Email, code, OtpPurpose.Checkout)).IsValid);
    }
}
