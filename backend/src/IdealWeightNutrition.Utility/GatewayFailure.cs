using System.Net;

namespace IdealWeightNutrition.Utility;

/// <summary>What a gateway answered to a capture, a cancellation or a refund.</summary>
/// <param name="Id">The gateway's own number of the capture or refund.</param>
/// <param name="OutcomeUnknown">
/// No clear answer: the money may have moved. Never try again without checking the gateway.
/// </param>
public sealed record GatewayResult(bool Success, string? Message = null, string? Id = null, bool OutcomeUnknown = false);

/// <summary>Tells a refused request from one whose result is not known.</summary>
public static class GatewayFailure
{
    /// <summary>True unless the request certainly never reached the gateway.</summary>
    public static bool IsOutcomeUnknown(Exception exception) =>
        exception is not HttpRequestException
        {
            HttpRequestError: HttpRequestError.NameResolutionError
                or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError
        };

    public static bool IsOutcomeUnknown(HttpStatusCode status) =>
        (int)status >= 500 || status == HttpStatusCode.RequestTimeout;
}
