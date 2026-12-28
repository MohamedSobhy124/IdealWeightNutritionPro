using Tamara.Net.ClientSDK;
using Tamara.Net.ClientSDK.Models.Payment;
using Tamara.Net.SDK.Consumer;
using Tamara.Net.SDK.Models.Common;
using Tamara.Net.SDK.Models.Consumer;
using Tamara.Net.SDK.Models.Order;
using Tamara.Net.SDK.Models.Payment;

namespace IdealWeightNutrition.Utility;

/// <summary>
/// Calls Tamara through its own library. The library never throws: a refusal, a lost connection and a
/// time-out all come back as an answer without data. It cannot be cancelled either, so a caller that
/// gives up stops waiting while the call itself goes on.
/// </summary>
public class TamaraHelper
{
    private readonly TamaraSettings _settings;
    private readonly TamaraApiClient _client;

    public TamaraHelper(TamaraSettings settings)
    {
        _settings = settings;
        // No logger for the library: it writes whole requests, with the customer's data, to the log.
        _client = CheckoutServiceFactory.CreateClient(
            new ApiConfiguration
            {
                BaseUrl = !string.IsNullOrEmpty(settings.BaseUrl) ? settings.BaseUrl
                    : settings.UseSandbox ? "https://api-sandbox.tamara.co"
                    : "https://api.tamara.co",
                ApiToken = settings.ApiToken,
                RequestTimeout = 30
            },
            null);
    }

    public async Task<TamaraPaymentResponse> CreateCheckoutAsync(
        TamaraPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var customer = request.Customer;
        var address = new Address
        {
            FirstName = customer.FirstName,
            LastName = customer.LastName,
            Line1 = customer.Street,
            City = customer.City,
            Region = customer.Region,
            PostalCode = customer.PostalCode,
            CountryCode = CountryCode,
            PhoneNumber = customer.PhoneNumber
        };

        var answer = await _client.CreateCheckout(new Order
        {
            ReferenceId = request.OrderReferenceId,
            Description = request.Description,
            CountryCode = CountryCode,
            PaymentType = "PAY_BY_INSTALMENTS",
            Locale = "en_AE",
            Platform = "IdealWeightNutrition.Api",
            TotalAmount = Amount(request.TotalAmount),
            TaxAmount = Amount(0),
            ShippingAmount = Amount(0),
            DiscountAmount = request.Discount is { } discount
                ? new Discount { Name = discount.Name, Amount = Amount(discount.Amount) }
                : null,
            Items = Items(request.Items),
            Consumer = new Consumer
            {
                FirstName = customer.FirstName,
                LastName = customer.LastName,
                PhoneNumber = customer.PhoneNumber,
                Email = customer.Email
            },
            BillingAddress = address,
            ShippingAddress = address,
            MerchantUrl = new MerchantUrl
            {
                SuccessUrl = request.SuccessUrl,
                FailureUrl = request.FailureUrl,
                CancelUrl = request.CancelUrl,
                NotificationUrl = request.NotificationUrl
            }
        }).WaitAsync(cancellationToken);

        return answer.IsSuccess() && answer.Data is { } checkout
            ? new() { Success = true, CheckoutUrl = checkout.CheckoutUrl, OrderId = checkout.OrderId, CheckoutId = checkout.CheckoutId }
            : new() { Message = Reason(answer) };
    }

    public async Task<TamaraOrderDetailsResponse> GetOrderDetailsAsync(string orderId, CancellationToken cancellationToken = default)
    {
        var answer = await _client.GetOrderDetails(orderId).WaitAsync(cancellationToken);
        if (answer.IsSuccess() && answer.Data is { } order)
        {
            return new()
            {
                Success = true,
                OrderId = order.Id,
                OrderReferenceId = order.ReferenceId,
                Status = order.Status,
                // The library holds amounts as float; by way of double they keep their two decimals.
                TotalAmount = order.TotalAmount is { } total ? Prices.Round((decimal)(double)total.Amount) : null
            };
        }

        return new()
        {
            // Only Tamara's own error code counts: an error page can say "not found" as well.
            NotFound = Codes(answer).Any(code => code.Contains("not_found", StringComparison.OrdinalIgnoreCase)
                || code.Contains("not found", StringComparison.OrdinalIgnoreCase)),
            Message = Reason(answer)
        };
    }

    /// <summary>Accepts a payment the customer has approved.</summary>
    public async Task<GatewayResult> AuthorizeOrderAsync(string orderId) => Result(await _client.AuthoriseOrder(orderId));

    public async Task<GatewayResult> CaptureOrderAsync(string orderId, TamaraCapture capture)
    {
        var answer = await _client.Capture(new CaptureRequest
        {
            OrderId = orderId,
            TotalAmount = Amount(capture.TotalAmount),
            TaxAmount = Amount(0),
            ShippingAmount = Amount(0),
            DiscountAmount = capture.Discount is { } discount ? Amount(discount) : null,
            Items = Items(capture.Items),
            ShippingInfo = new ShippingInfo { ShippedAt = capture.ShippedAt, ShippingCompany = capture.Carrier }
        });
        return Result(answer, answer.Data?.CaptureId);
    }

    /// <summary>Cancels a payment that was authorised but not captured.</summary>
    public async Task<GatewayResult> CancelOrderAsync(string orderId, decimal totalAmount, IReadOnlyList<TamaraItem> items)
    {
        var answer = await _client.CancelOrder(new CancelOrderRequest
        {
            OrderId = orderId,
            TotalAmount = Amount(totalAmount),
            Items = Items(items)
        });
        var result = Result(answer, answer.Data?.CancelId);
        return !result.Success && HasCode(answer, "transition_not_allowed", "conflict")
            ? result with
            {
                Message = "Order cannot be cancelled. The order is in a state that does not allow cancellation. "
                    + "This usually means the order has already been cancelled, captured, shipped, or refunded. "
                    + $"Error details: {result.Message}"
            }
            : result;
    }

    public async Task<GatewayResult> RefundOrderAsync(string orderId, decimal amount, string comment)
    {
        var answer = await _client.Refund(new RefundRequest { OrderId = orderId, TotalAmount = Amount(amount), Comment = comment });
        var result = Result(answer, answer.Data?.RefundId);
        return !result.Success && HasCode(answer, "refund_amount_greater_than_remaining_captured_amount")
            ? result with
            {
                Message = "The refund amount exceeds the remaining refundable amount. This order may have already been partially refunded."
            }
            : result;
    }

    /// <summary>Whether Tamara offers any payment plan for this amount.</summary>
    public async Task<bool> IsPaymentAvailableAsync(decimal amount, CancellationToken cancellationToken = default)
    {
        var answer = await _client
            .PaymentOptions(new PaymentOptionsRequest { Country = CountryCode, OrderValue = Amount(amount) })
            .WaitAsync(cancellationToken);
        return answer.IsSuccess() && answer.Data?.HasAvailablePaymentOptions == true;
    }

    private string CountryCode => _settings.CountryCode ?? "AE";

    private Money Amount(decimal amount) => new() { Amount = (float)amount, Currency = _settings.Currency ?? "AED" };

    private List<OrderItem> Items(IEnumerable<TamaraItem> items) => items
        .Select(item => new OrderItem
        {
            ReferenceId = item.Id.ToString(),
            Type = item.Type,
            Name = item.Name.Length > 200 ? item.Name[..200] : item.Name,
            Sku = item.Id.ToString(),
            Quantity = item.Quantity,
            UnitPrice = Amount(item.UnitPrice),
            TotalAmount = Amount(item.UnitPrice * item.Quantity),
            DiscountAmount = Amount(0),
            TaxAmount = Amount(0)
        })
        .ToList();

    private static GatewayResult Result<T>(ApiResponse<T> answer, string? id = null) =>
        answer.IsSuccess() && answer.Data is not null
            ? new(true, Id: id)
            // Without an error code from Tamara there is no proof that it refused.
            : new(false, Reason(answer), OutcomeUnknown: !Codes(answer).Any());

    private static bool HasCode<T>(ApiResponse<T> answer, params string[] parts) =>
        Codes(answer).Any(code => parts.Any(part => code.Contains(part, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Tamara's own error codes. The library drops the rest of each error.</summary>
    private static IEnumerable<string> Codes<T>(ApiResponse<T> answer) =>
        answer.Meta?.Errors?.Errors?.Select(error => error.ErrorCode).Where(code => !string.IsNullOrWhiteSpace(code)) ?? [];

    private static string Reason<T>(ApiResponse<T> answer)
    {
        var message = answer.Meta?.Errors?.Message;
        var codes = string.Join(", ", Codes(answer));
        return string.IsNullOrWhiteSpace(message) ? codes.Length > 0 ? codes : "No usable answer from Tamara."
            : codes.Length > 0 ? $"{message} ({codes})"
            : message;
    }
}
