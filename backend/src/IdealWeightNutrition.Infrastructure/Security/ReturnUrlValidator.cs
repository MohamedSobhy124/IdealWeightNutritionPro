namespace IdealWeightNutrition.Infrastructure.Security;

/// <summary>
/// Restricts post-login redirects to the storefront so a crafted returnUrl can't send users
/// (or one-time login codes) to another site.
/// </summary>
public static class ReturnUrlValidator
{
    public const string DefaultCallbackPath = "/auth/oauth-callback";

    /// <summary>
    /// Returns <paramref name="candidate"/> as an absolute URL when it is a safe relative path or an
    /// absolute URL on the same origin as <paramref name="frontendBaseUrl"/>; otherwise the default callback.
    /// </summary>
    public static string Resolve(string? candidate, string frontendBaseUrl)
    {
        var baseUrl = frontendBaseUrl.TrimEnd('/');
        var fallback = baseUrl + DefaultCallbackPath;

        if (string.IsNullOrWhiteSpace(candidate))
            return fallback;

        candidate = candidate.Trim();
        if (candidate.Any(c => char.IsControl(c) || c == '\\'))
            return fallback;

        // Relative path: exactly one leading slash ("//host" is protocol-relative and would leave the site).
        if (candidate.StartsWith('/') && !candidate.StartsWith("//", StringComparison.Ordinal))
            return baseUrl + candidate;

        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var target)
            || (target.Scheme != Uri.UriSchemeHttps && target.Scheme != Uri.UriSchemeHttp)
            || !Uri.TryCreate(baseUrl, UriKind.Absolute, out var frontend))
        {
            return fallback;
        }

        var sameOrigin =
            string.Equals(target.Scheme, frontend.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(target.Host, frontend.Host, StringComparison.OrdinalIgnoreCase)
            && target.Port == frontend.Port
            && string.IsNullOrEmpty(target.UserInfo);

        return sameOrigin ? target.AbsoluteUri : fallback;
    }
}
