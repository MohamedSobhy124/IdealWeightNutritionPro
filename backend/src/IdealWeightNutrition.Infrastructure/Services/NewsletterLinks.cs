using IdealWeightNutrition.Infrastructure.Options;
using Microsoft.AspNetCore.DataProtection;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Links that unsubscribe one address. The address is sealed inside, so nobody can use a link for another one.</summary>
internal static class NewsletterLinks
{
    public static ITimeLimitedDataProtector Protector(IDataProtectionProvider provider) =>
        provider.CreateProtector("IWN.NewsletterUnsubscribe.v1").ToTimeLimitedDataProtector();

    public static string Unsubscribe(ITimeLimitedDataProtector links, AppUrlOptions urls, string address, TimeSpan lifetime) =>
        $"{urls.FrontendBaseUrl.TrimEnd('/')}/newsletter/unsubscribe?token={Uri.EscapeDataString(links.Protect(address, lifetime))}";
}
