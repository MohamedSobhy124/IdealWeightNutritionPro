using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;

namespace IdealWeightNutrition.Api.Http;

public static class RateLimitingExtensions
{
    public const string TooManyRequests = "Too many requests. Please wait a minute and try again.";

    /// <summary>Requests per minute and address. An office or a mobile network can share one address.</summary>
    internal static readonly IReadOnlyDictionary<string, int> PerMinute = new Dictionary<string, int>
    {
        [RateLimitPolicies.Auth] = 12,
        [RateLimitPolicies.PublicForms] = 8,
        [RateLimitPolicies.OrderLookup] = 5,
        [RateLimitPolicies.PromoCodes] = 20,
        [RateLimitPolicies.Sessions] = 30,
        [RateLimitPolicies.Orders] = 60,
        [RateLimitPolicies.Returns] = 10,
        [RateLimitPolicies.Api] = 120
    };

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (rejected, cancellationToken) =>
            {
                var response = rejected.HttpContext.Response;
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
                    response.Headers.RetryAfter = Math.Ceiling(wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                await response.WriteAsJsonAsync(new { message = TooManyRequests }, cancellationToken);
            };

            foreach (var (policy, permits) in PerMinute)
                options.AddPolicy(policy, context => CreatePartition(context, permits));

            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                CreatePartition(context, permitLimit: 300));
        });

        return services;
    }

    private static RateLimitPartition<string> CreatePartition(HttpContext context, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            AddressKey(context.Connection.RemoteIpAddress),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });

    /// <summary>One customer owns a whole /64 of IPv6 addresses, so those count as one.</summary>
    internal static string AddressKey(IPAddress? address)
    {
        if (address is null)
            return "unknown";
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
            return address.ToString();

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }
}
