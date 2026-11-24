using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdealWeightNutrition.Application.Abstractions;
using Microsoft.Extensions.Caching.Distributed;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Email one-time codes backed by <see cref="IDistributedCache"/> (SQL Server / Redis in production).
/// Expiry decisions use the timestamps stored in each entry against <see cref="TimeProvider"/>,
/// so a re-saved entry never gains extra lifetime.
/// </summary>
internal sealed class OtpService(IDistributedCache cache, TimeProvider time) : IOtpService
{
    internal static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan VerifiedLifetime = TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan SendCooldown = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan SendWindow = TimeSpan.FromHours(1);
    internal const int MaxAttempts = 5;
    internal const int MaxSendsPerWindow = 5;

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<OtpIssueResult> IssueOtpAsync(
        string email,
        OtpPurpose purpose,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeEmail(email);
        var now = time.GetUtcNow();

        var cooldown = await GetAsync<TimestampEntry>(CooldownKey(normalized, purpose), cancellationToken);
        if (cooldown is not null && cooldown.Until > now)
        {
            var wait = SecondsUntil(cooldown.Until, now);
            return Refused(wait, $"Please wait {wait} seconds before requesting another code.");
        }

        var counter = await GetAsync<SendCounterEntry>(CountKey(normalized, purpose), cancellationToken);
        if (counter is null || counter.WindowEndsAt <= now)
            counter = new SendCounterEntry { Count = 0, WindowEndsAt = now + SendWindow };

        if (counter.Count >= MaxSendsPerWindow)
        {
            var wait = SecondsUntil(counter.WindowEndsAt, now);
            return Refused(wait, "Too many codes requested for this email. Please try again later.");
        }

        counter.Count++;
        await SetAsync(CountKey(normalized, purpose), counter, counter.WindowEndsAt, now, cancellationToken);
        await SetAsync(CooldownKey(normalized, purpose), new TimestampEntry { Until = now + SendCooldown }, now + SendCooldown, now, cancellationToken);

        var otp = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString("D6");
        var entry = new OtpEntry { Otp = otp, ExpiresAt = now + OtpLifetime, Attempts = 0 };
        await SetAsync(OtpKey(normalized, purpose), entry, entry.ExpiresAt, now, cancellationToken);

        return new OtpIssueResult { Succeeded = true, Otp = otp };
    }

    public Task DiscardOtpAsync(string email, OtpPurpose purpose, CancellationToken cancellationToken = default) =>
        cache.RemoveAsync(OtpKey(NormalizeEmail(email), purpose), cancellationToken);

    public async Task<OtpVerificationResult> VerifyOtpAsync(
        string email,
        string otp,
        OtpPurpose purpose,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(otp))
            return Invalid("Email and OTP are required.");

        var normalized = NormalizeEmail(email);
        var key = OtpKey(normalized, purpose);
        var now = time.GetUtcNow();

        var entry = await GetAsync<OtpEntry>(key, cancellationToken);
        if (entry is null || entry.ExpiresAt <= now)
        {
            if (entry is not null)
                await cache.RemoveAsync(key, cancellationToken);
            return Invalid("OTP has expired or was not found. Please request a new code.");
        }

        if (entry.Attempts >= MaxAttempts)
        {
            await cache.RemoveAsync(key, cancellationToken);
            return Invalid("Too many failed attempts. Please request a new code.");
        }

        if (!CodesMatch(entry.Otp, otp.Trim()))
        {
            entry.Attempts++;
            if (entry.Attempts >= MaxAttempts)
            {
                await cache.RemoveAsync(key, cancellationToken);
                return Invalid("Too many failed attempts. Please request a new code.");
            }

            // Keep the original expiry: a wrong guess must never extend the code's lifetime.
            await SetAsync(key, entry, entry.ExpiresAt, now, cancellationToken);
            return Invalid($"Invalid code. {MaxAttempts - entry.Attempts} attempt(s) remaining.");
        }

        await cache.RemoveAsync(key, cancellationToken);
        await SetAsync(
            VerifiedKey(normalized, purpose),
            new TimestampEntry { Until = now + VerifiedLifetime },
            now + VerifiedLifetime,
            now,
            cancellationToken);

        return new OtpVerificationResult { IsValid = true, Message = "Email verified successfully." };
    }

    public async Task<bool> IsEmailVerifiedAsync(
        string email,
        OtpPurpose purpose,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        var entry = await GetAsync<TimestampEntry>(VerifiedKey(NormalizeEmail(email), purpose), cancellationToken);
        return entry is not null && entry.Until > time.GetUtcNow();
    }

    public async Task<bool> ConsumeVerificationAsync(
        string email,
        OtpPurpose purpose,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        var wasVerified = await IsEmailVerifiedAsync(email, purpose, cancellationToken);
        await cache.RemoveAsync(VerifiedKey(NormalizeEmail(email), purpose), cancellationToken);
        return wasVerified;
    }

    private static bool CodesMatch(string expected, string actual) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(actual));

    private async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken) where T : class
    {
        var json = await cache.GetStringAsync(key, cancellationToken);
        if (string.IsNullOrEmpty(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Task SetAsync<T>(string key, T value, DateTimeOffset expiresAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Relative expiry computed from our own clock keeps the cache's TTL aligned with the stored timestamps.
        var remaining = expiresAt - now;
        if (remaining <= TimeSpan.Zero)
            return cache.RemoveAsync(key, cancellationToken);

        return cache.SetStringAsync(
            key,
            JsonSerializer.Serialize(value, JsonOptions),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = remaining },
            cancellationToken);
    }

    private static int SecondsUntil(DateTimeOffset until, DateTimeOffset now) =>
        Math.Max(1, (int)Math.Ceiling((until - now).TotalSeconds));

    private static OtpIssueResult Refused(int retryAfterSeconds, string message) =>
        new() { Succeeded = false, RetryAfterSeconds = retryAfterSeconds, Message = message };

    private static OtpVerificationResult Invalid(string message) => new() { IsValid = false, Message = message };

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static string Prefix(OtpPurpose purpose) => purpose.ToString().ToLowerInvariant();

    private static string OtpKey(string email, OtpPurpose purpose) => $"{Prefix(purpose)}-otp:{email}";

    private static string VerifiedKey(string email, OtpPurpose purpose) => $"{Prefix(purpose)}-verified:{email}";

    private static string CooldownKey(string email, OtpPurpose purpose) => $"{Prefix(purpose)}-otp-cooldown:{email}";

    private static string CountKey(string email, OtpPurpose purpose) => $"{Prefix(purpose)}-otp-count:{email}";

    private sealed class OtpEntry
    {
        public string Otp { get; set; } = string.Empty;
        public DateTimeOffset ExpiresAt { get; set; }
        public int Attempts { get; set; }
    }

    private sealed class TimestampEntry
    {
        public DateTimeOffset Until { get; set; }
    }

    private sealed class SendCounterEntry
    {
        public int Count { get; set; }
        public DateTimeOffset WindowEndsAt { get; set; }
    }
}
