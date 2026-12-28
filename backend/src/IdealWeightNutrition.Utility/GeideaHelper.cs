using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IdealWeightNutrition.Utility;

/// <summary>Calls Geidea, which takes the card payments.</summary>
public class GeideaHelper
{
    private static readonly JsonSerializerOptions WithoutNulls = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly string _baseUrl;
    private readonly string _publicKey;
    private readonly string _password;
    private readonly HttpClient _http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) });

    public GeideaHelper(GeideaSettings settings)
    {
        _baseUrl = string.IsNullOrEmpty(settings.BaseUrl) ? "https://api.geidea.ae" : settings.BaseUrl.TrimEnd('/');
        _publicKey = WithoutSpaces(settings.MerchantPublicKey);
        _password = WithoutSpaces(settings.MerchantApiPassword);
    }

    public async Task<GeideaPaymentResponse> CreatePaymentAsync(
        GeideaPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (_publicKey.Length != 36 || _password.Length == 0)
            return new() { Message = "Geidea's public key (36 characters) and password are not set correctly." };

        const string currency = "AED";
        var timestamp = Timestamp();
        var session = new
        {
            amount = request.Amount,
            currency,
            timestamp,
            merchantReferenceId = request.OrderId,
            signature = Sign($"{_publicKey}{Money(request.Amount)}{currency}{request.OrderId}{timestamp}", _password),
            paymentOperation = "Pay",
            callbackUrl = request.ReturnUrl,
            language = "en",
            appearance = new { uiMode = "modal" },
            returnUrl = request.ReturnUrl,
            customer = new
            {
                email = request.CustomerEmail,
                phoneNumber = request.CustomerPhone,
                phoneCountryCode = request.CustomerPhone.StartsWith('+') ? request.CustomerPhone.Split(' ')[0] : null
            },
            initiatedBy = "Internet"
        };

        try
        {
            var (status, body) = await SendAsync(HttpMethod.Post, "/payment-intent/api/v2/direct/session", session, cancellationToken);
            var answer = JsonAnswer.Parse(body);
            var sessionId = answer.Text("session", "id") ?? answer.Text("sessionId");
            return IsOk(status) && IsDone(answer) && !string.IsNullOrEmpty(sessionId)
                ? new() { Success = true, SessionId = sessionId, PaymentUrl = PaymentPage(sessionId) }
                : new() { Message = Failure(status, body, answer) };
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new() { Message = ex.Message };
        }
    }

    /// <summary>Asks for the payment that was made under our reference.</summary>
    public async Task<GeideaPaymentStatusResponse> VerifyPaymentAsync(string reference, CancellationToken cancellationToken = default)
    {
        try
        {
            var (status, body) = await SendAsync(
                HttpMethod.Get,
                $"/pgw/api/v1/direct/order?MerchantReferenceId={Uri.EscapeDataString(reference)}",
                null,
                cancellationToken);
            return ReadPaymentStatus(status, body);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new() { Message = $"Geidea could not be asked about the payment: {ex.Message}" };
        }
    }

    /// <summary>
    /// Reads Geidea's answer about a payment. Tells "there is no payment" and "not paid" apart from
    /// "no usable answer" (an outage, an error page, refused credentials), which proves nothing.
    /// </summary>
    public static GeideaPaymentStatusResponse ReadPaymentStatus(HttpStatusCode httpStatus, string body)
    {
        var answer = JsonAnswer.Parse(body);
        if (!IsOk(httpStatus) || !IsDone(answer))
        {
            // Only Geidea's own fields count: a proxy's error page can say "not found" as well.
            var code = answer.Text("responseCode");
            var reason = Reason(answer);
            var isNotFound = Mentions(reason, "no orders found", "no order found", "not found", "does not exist");
            // An error of the gateway or of our credentials says nothing about the payment.
            var isProblem = reason is null || Mentions(
                reason, "error", "unavailable", "timeout", "timed out", "try again", "internal", "authenticat", "authoriz", "authoris",
                "credential", "signature");
            return new()
            {
                NotFound = isNotFound,
                Answered = isNotFound || (IsOk(httpStatus) && code is not null && !isProblem),
                Status = code ?? httpStatus.ToString(),
                Message = reason ?? Failure(httpStatus, body, answer)
            };
        }

        // The documentation shows a single "order"; a list called "orders" is also accepted.
        var attempts = answer.List("orders").ToList();
        if (attempts.Count == 0 && answer.At("order") is { ValueKind: JsonValueKind.Object } single)
            attempts.Add(single);
        if (attempts.Count == 0)
            return new() { Answered = true, NotFound = true, Status = "NoOrders", Message = "No orders found in response" };

        var paid = attempts.FirstOrDefault(order => Is(order.Text("status"), "Success") || Is(order.Text("detailedStatus"), "Paid"));
        var isPaid = paid.IsObject();
        var order = isPaid ? paid : attempts[0];
        var detailedStatus = order.Text("detailedStatus");
        var status = order.Text("status") ?? detailedStatus;

        return new()
        {
            Success = true,
            Answered = true,
            Status = status,
            GeideaOrderId = order.Text("orderId"),
            IsPaid = isPaid,
            PaidAmount = isPaid ? order.Amount("amount") ?? order.Amount("totalAmount") ?? order.Amount("orderAmount") : null,
            Message = isPaid ? "Payment verified successfully"
                : detailedStatus is null || detailedStatus == status ? $"Status: {status ?? "Unknown"}"
                : $"Status: {status}. Detailed status: {detailedStatus}"
        };
    }

    /// <summary>
    /// Closes a payment page the customer has not paid on. Geidea refuses it once the payment was made;
    /// that needs a refund.
    /// </summary>
    /// <param name="geideaOrderId">Geidea's own order id, not our order number.</param>
    public async Task<GatewayResult> CancelPaymentAsync(string geideaOrderId)
    {
        try
        {
            var (status, body) = await SendAsync(
                HttpMethod.Post, "/pgw/api/v1/direct/cancel", new { orderId = geideaOrderId, reason = "CancelledByUser" }, CancellationToken.None);
            return ReadCancel(status, body);
        }
        catch (Exception ex)
        {
            return new(false, ex.Message);
        }
    }

    public static GatewayResult ReadCancel(HttpStatusCode httpStatus, string body)
    {
        var answer = JsonAnswer.Parse(body);
        // 010 is Geidea's "Cancelled"; the documented answer has no code at all.
        return IsOk(httpStatus) && answer.IsObject() && answer.Text("responseCode") is null or "000" or "010"
            ? new(true)
            : new(false, Failure(httpStatus, body, answer));
    }

    /// <summary>
    /// Refunds all or part of a paid order. Several partial refunds are allowed; Geidea refuses more than
    /// was paid.
    /// </summary>
    /// <param name="geideaOrderId">Geidea's own order id, not our order number.</param>
    /// <param name="callbackUrl">A public HTTPS address, or null.</param>
    public async Task<GatewayResult> RefundPaymentAsync(string geideaOrderId, decimal amount, string? callbackUrl = null)
    {
        var timestamp = Timestamp();
        var refund = new
        {
            orderId = geideaOrderId,
            refundAmount = decimal.Parse(Money(amount), CultureInfo.InvariantCulture),
            timestamp,
            signature = GenerateRefundSignature(timestamp, _publicKey, amount, geideaOrderId, _password),
            callbackUrl
        };

        try
        {
            var (status, body) = await SendAsync(HttpMethod.Post, "/pgw/api/v2/direct/refund", refund, CancellationToken.None);
            return ReadRefund(status, body);
        }
        catch (Exception ex)
        {
            return new(false, ex.Message, OutcomeUnknown: GatewayFailure.IsOutcomeUnknown(ex));
        }
    }

    /// <summary>Timestamp + public key + amount (2 decimals) + Geidea order id, signed with the API password.</summary>
    public static string GenerateRefundSignature(
        string timestamp, string publicKey, decimal amount, string geideaOrderId, string password) =>
        Sign($"{timestamp}{publicKey}{Money(amount)}{geideaOrderId}", password);

    public static GatewayResult ReadRefund(HttpStatusCode httpStatus, string body)
    {
        var answer = JsonAnswer.Parse(body);
        if (!IsOk(httpStatus))
            return new(false, Failure(httpStatus, body, answer), OutcomeUnknown: GatewayFailure.IsOutcomeUnknown(httpStatus));

        // The documented answer has no code, only the order.
        var hasNoCode = answer.Text("responseCode") is null;
        var isDone = hasNoCode
            ? Mentions(answer.Text("order", "detailedStatus"), "Refunded")
            : answer.Text("responseCode") == "000" && answer.Text("detailedResponseCode") is null or "000";
        if (!isDone)
        {
            return new(
                false,
                Failure(httpStatus, body, answer),
                // Accepted, but the answer does not say what happened.
                OutcomeUnknown: hasNoCode || Mentions(Reason(answer), "timeout", "timed out", "unavailable", "internal"));
        }

        var transaction = answer.At("order").List("transactions").LastOrDefault(t => Is(t.Text("type"), "Refund"));
        return new(true, Id: answer.Text("refundId") ?? transaction.Text("transactionId"));
    }

    private static bool IsOk(HttpStatusCode status) => (int)status is >= 200 and < 300;

    /// <summary>Geidea answers with status 200 as well when it refuses; its own codes tell.</summary>
    private static bool IsDone(JsonElement answer) =>
        answer.Text("responseCode") == "000" && answer.Text("detailedResponseCode") == "000";

    private static string? Reason(JsonElement answer) => answer.Text("detailedResponseMessage") ?? answer.Text("responseMessage");

    private static string Failure(HttpStatusCode status, string body, JsonElement answer) =>
        $"{Reason(answer) ?? JsonAnswer.Start(body)} (Status: {status}, code: {answer.Text("responseCode")}/{answer.Text("detailedResponseCode")})";

    private static bool Mentions(string? text, params string[] words) =>
        text is not null && words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static bool Is(string? text, string expected) => string.Equals(text, expected, StringComparison.OrdinalIgnoreCase);

    private string PaymentPage(string sessionId)
    {
        var host = _baseUrl.Contains("ksamerchant", StringComparison.OrdinalIgnoreCase) ? "https://www.ksamerchant.geidea.net"
            : _baseUrl.Contains("geidea.ae", StringComparison.OrdinalIgnoreCase) ? "https://payments.geidea.ae"
            : "https://www.merchant.geidea.net";
        return $"{host}/hpp/checkout/?sessionId={sessionId}";
    }

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(
        HttpMethod method,
        string path,
        object? body,
        CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(method, _baseUrl + path);
        message.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_publicKey}:{_password}")));
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null)
            message.Content = new StringContent(JsonSerializer.Serialize(body, WithoutNulls), Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(message, cancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private static string Sign(string text, string password) =>
        Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes(text)));

    /// <summary>The time in the UAE, which has no summer time.</summary>
    private static string Timestamp() => DateTime.UtcNow.AddHours(4).ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture);

    private static string Money(decimal amount) => amount.ToString("F2", CultureInfo.InvariantCulture);

    private static string WithoutSpaces(string? value) => string.Concat((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c)));
}
