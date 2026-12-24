using Microsoft.AspNetCore.HttpOverrides;
using IPNetwork = Microsoft.AspNetCore.HttpOverrides.IPNetwork;

namespace IdealWeightNutrition.Api.Http;

/// <summary>
/// Finds the customer's own address behind IIS or a proxy. The address list is read from the last
/// entry back, and only as far as the servers named here: anything before that came from the caller
/// and could be made up. Request limits and the order history depend on it.
/// </summary>
internal static class TrustedProxies
{
    /// <summary>Optional list of extra proxy addresses, for example a CDN: "203.0.113.7" or "203.0.113.0/24".</summary>
    public const string ConfigurationKey = "TrustedProxies";

    /// <summary>This computer and private networks, where IIS and hosting platforms put their proxies.</summary>
    private static readonly string[] Internal =
    [
        "127.0.0.0/8", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16", "100.64.0.0/10",
        "::1/128", "fc00::/7", "fe80::/10"
    ];

    public static IServiceCollection AddTrustedProxies(this IServiceCollection services, IConfiguration configuration) =>
        services.Configure<ForwardedHeadersOptions>(options =>
            Apply(options, configuration.GetSection(ConfigurationKey).Get<string[]>() ?? []));

    internal static void Apply(ForwardedHeadersOptions options, IEnumerable<string> extra)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = null;
        options.KnownProxies.Clear();
        options.KnownNetworks.Clear();
        foreach (var entry in Internal.Concat(extra.Where(e => !string.IsNullOrWhiteSpace(e))))
        {
            var value = entry.Trim();
            options.KnownNetworks.Add(IPNetwork.Parse(
                value.Contains('/') ? value : value + (value.Contains(':') ? "/128" : "/32")));
        }
    }
}
