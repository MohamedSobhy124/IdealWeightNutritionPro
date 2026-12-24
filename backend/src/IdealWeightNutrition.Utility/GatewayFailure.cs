using System.Net;
using System.Net.Http;

namespace IdealWeightNutrition.Utility
{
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
}
