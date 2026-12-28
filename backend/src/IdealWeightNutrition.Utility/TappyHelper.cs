using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace IdealWeightNutrition.Utility;

/// <summary>
/// Calls Tabby. The public key can only start a checkout. Everything about an existing payment needs the
/// secret key, which the settings call "MerchantId".
/// </summary>
public class TappyHelper
{
    private const string Payments = "/api/v2/payments/";

    private readonly TappySettings _settings;
    private readonly HttpClient _http;

    public TappyHelper(TappySettings settings)
    {
        _settings = settings;
        _http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            BaseAddress = new Uri(settings.BaseUrl)
        };
    }

    public async Task<TappyPaymentResponse> CreatePaymentAsync(
        TappyPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var checkout = new
        {
            payment = new
            {
                amount = Money(request.Amount),
                currency = "AED",
                description = request.Description,
                buyer = new
                {
                    name = request.CustomerName,
                    email = request.CustomerEmail,
                    phone = new string(request.CustomerPhone.Where(char.IsDigit).ToArray()),
                    dob = "1990-01-20"
                },
                shipping_address = new
                {
                    city = request.ShippingCity,
                    address = request.ShippingAddress,
                    zip = request.ShippingPostalCode
                },
                order = new
                {
                    reference_id = request.OrderId,
                    updated_at = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                    tax_amount = Money(0),
                    shipping_amount = Money(0),
                    discount_amount = Money(request.Discount),
                    items = request.Items.Select(item => new
                    {
                        reference_id = item.Id.ToString(),
                        title = item.Title,
                        description = item.Description,
                        quantity = item.Quantity,
                        unit_price = Money(item.UnitPrice),
                        discount_amount = Money(0),
                        image_url = item.ImageUrl,
                        product_url = item.ProductUrl,
                        category = item.Category
                    })
                }
            },
            lang = "en",
            merchant_code = _settings.MerchantCode,
            merchant_urls = new { success = request.ReturnUrl, cancel = request.CancelUrl, failure = request.CancelUrl }
        };

        try
        {
            var (status, body) = await SendAsync(HttpMethod.Post, "/api/v2/checkout", _settings.ApiKey, checkout, cancellationToken);
            var answer = JsonAnswer.Parse(body);
            if (!IsOk(status))
                return new() { Message = Reason(status, body, answer) };

            var paymentId = answer.Text("payment", "id") ?? answer.Text("id");
            if (string.Equals(answer.Text("status"), "rejected", StringComparison.OrdinalIgnoreCase))
            {
                var reason = RejectionReason(answer);
                return new() { IsRejected = true, PaymentId = paymentId, RejectionReason = reason, Message = RejectionFor(reason) };
            }

            return FindPaymentPage(answer) is { } page
                ? new() { Success = true, PaymentUrl = page, PaymentId = paymentId }
                : new() { PaymentId = paymentId, Message = $"Tabby did not say where the customer can pay: {JsonAnswer.Start(body)}" };
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new() { Message = ex.Message };
        }
    }

    /// <summary>Asks what became of a payment.</summary>
    public async Task<TappyPaymentStatusResponse> VerifyPaymentAsync(string paymentId, CancellationToken cancellationToken = default)
    {
        if (SecretKey is not { } key)
            return new() { Message = NoSecretKey };

        try
        {
            var (status, body) = await SendAsync(
                HttpMethod.Get, Payments + Uri.EscapeDataString(paymentId), key, null, cancellationToken);
            return ReadPayment(status, body);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new() { Message = $"Tabby could not be asked about the payment: {ex.Message}" };
        }
    }

    public static TappyPaymentStatusResponse ReadPayment(HttpStatusCode httpStatus, string body)
    {
        var payment = JsonAnswer.Parse(body);
        if (!IsOk(httpStatus) || !payment.IsObject())
        {
            return new()
            {
                // Tabby answers in JSON; an error page from something in between proves nothing.
                NotFound = httpStatus == HttpStatusCode.NotFound && payment.IsObject(),
                Message = Reason(httpStatus, body, payment)
            };
        }

        // CREATED (not paid yet), AUTHORIZED (paid), CLOSED (taken, or cancelled when nothing was taken),
        // REJECTED and EXPIRED.
        var status = payment.Text("status");
        var isClosed = string.Equals(status, "CLOSED", StringComparison.OrdinalIgnoreCase);
        var isCancelled = isClosed
            && payment.At("captures") is { ValueKind: JsonValueKind.Array } captures
            && captures.GetArrayLength() == 0;
        var isPaid = !isCancelled && (isClosed || string.Equals(status, "AUTHORIZED", StringComparison.OrdinalIgnoreCase));

        return new()
        {
            Success = true,
            PaymentId = payment.Text("id"),
            Status = status,
            IsPaid = isPaid,
            IsCaptured = isPaid && (isClosed || payment.List("captures").Any()),
            IsCancelled = isCancelled,
            Amount = payment.Amount("amount"),
            OrderReferenceId = payment.At("order", "reference_id") is { ValueKind: JsonValueKind.Number } number
                ? number.GetRawText()
                : payment.Text("order", "reference_id"),
            Message = isPaid ? "Payment verified successfully"
                : isCancelled ? "The payment was cancelled at Tabby."
                : $"Payment status: {status}"
        };
    }

    /// <summary>
    /// Cancels a payment that was not captured: Tabby then gives the customer everything back. It has no
    /// separate request for that; this is its "close".
    /// </summary>
    public Task<GatewayResult> CancelPaymentAsync(string paymentId) => ChangeAsync(paymentId, "close", null, _ => null);

    /// <summary>Gives back all or part of a captured payment.</summary>
    /// <param name="reference">
    /// Our own name for this refund. Tabby needs one, and makes the same refund only once however often it is asked.
    /// </param>
    public Task<GatewayResult> RefundPaymentAsync(string paymentId, decimal amount, string reference, string? reason)
    {
        var refund = new Dictionary<string, string> { ["amount"] = Money(amount), ["reference_id"] = reference };
        if (!string.IsNullOrEmpty(reason))
            refund["reason"] = reason;

        return ChangeAsync(
            paymentId,
            "refunds",
            refund,
            // The answer is the whole payment, with every refund that was ever made on it.
            payment => payment.List("refunds").FirstOrDefault(made => made.Text("reference_id") == reference).Text("id"));
    }

    private async Task<GatewayResult> ChangeAsync(string paymentId, string action, object? request, Func<JsonElement, string?> id)
    {
        if (SecretKey is not { } key)
            return new(false, NoSecretKey);

        try
        {
            // Never cut short: money moves here.
            var (status, body) = await SendAsync(
                HttpMethod.Post, $"{Payments}{Uri.EscapeDataString(paymentId)}/{action}", key, request, CancellationToken.None);
            var payment = JsonAnswer.Parse(body);
            return IsOk(status) && payment.IsObject()
                ? new(true, Id: id(payment))
                : new(false, Reason(status, body, payment), OutcomeUnknown: IsOk(status) || GatewayFailure.IsOutcomeUnknown(status));
        }
        catch (Exception ex)
        {
            return new(false, ex.Message, OutcomeUnknown: GatewayFailure.IsOutcomeUnknown(ex));
        }
    }

    private static string Reason(HttpStatusCode status, string body, JsonElement answer) =>
        $"{answer.Text("error") ?? answer.Text("message") ?? JsonAnswer.Start(body)} (Status: {status})";

    private static string? RejectionReason(JsonElement answer) =>
        answer.Text("configuration", "products", "installments", "rejection_reason")
        ?? answer.Text("rejection_reason_code")
        ?? answer.Text("rejection_reason");

    /// <summary>Why Tabby does not offer this payment, for the customer.</summary>
    private static string RejectionFor(string? reason) => reason switch
    {
        "order_amount_too_low" or "under_limit" => "This amount is below the minimum for Tabby. Please choose another payment method.",
        "order_amount_too_high" => "This amount is above your limit with Tabby. Please choose another payment method.",
        _ => "Tabby cannot approve this payment. Please choose another payment method."
    };

    /// <summary>The page to pay on: configuration.available_products.installments[0].web_url, or any other "web_url".</summary>
    private static string? FindPaymentPage(JsonElement element, int depth = 0)
    {
        if (depth > 5)
            return null;
        if (element.Text("web_url") is { } page && Uri.TryCreate(page, UriKind.Absolute, out _))
            return page;

        var children = element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().Select(property => property.Value),
            JsonValueKind.Array => element.EnumerateArray(),
            _ => Enumerable.Empty<JsonElement>()
        };
        return children.Select(child => FindPaymentPage(child, depth + 1)).FirstOrDefault(found => found is not null);
    }

    private async Task<(HttpStatusCode Status, string Body)> SendAsync(
        HttpMethod method,
        string path,
        string key,
        object? body,
        CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(method, path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null)
            message.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

        using var response = await _http.SendAsync(message, cancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private const string NoSecretKey = "Tabby's secret key (Tappy:MerchantId) is not set.";

    /// <summary>A colon in front of the key is a common mistake in the settings.</summary>
    private string? SecretKey => string.IsNullOrWhiteSpace(_settings.MerchantId) ? null : _settings.MerchantId.Trim().TrimStart(':');

    private static bool IsOk(HttpStatusCode status) => (int)status is >= 200 and < 300;

    private static string Money(decimal amount) => amount.ToString("F2", CultureInfo.InvariantCulture);
}
