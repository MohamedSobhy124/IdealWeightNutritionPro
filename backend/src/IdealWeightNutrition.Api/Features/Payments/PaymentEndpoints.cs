using FastEndpoints;
using IdealWeightNutrition.Api.Http;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Payments;
using IdealWeightNutrition.Utility;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace IdealWeightNutrition.Api.Features.Payments;

/// <summary>Geidea calls this (POST) and, on its hosted page, also sends the customer to it (GET).</summary>
public sealed class GeideaCallbackEndpoint : PaymentReturnEndpoint
{
    private readonly IPaymentService _payments;

    public GeideaCallbackEndpoint(
        IPaymentService payments,
        IOptions<AppUrlOptions> urls,
        ILogger<GeideaCallbackEndpoint> logger) : base(urls, logger) => _payments = payments;

    public override void Configure()
    {
        Verbs(FastEndpoints.Http.GET, FastEndpoints.Http.POST);
        Routes("api/payments/geidea/callback", GatewayPaths.GeideaCallback);
        RoutePrefixOverride(string.Empty);
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var isCustomer = HttpMethods.IsGet(HttpContext.Request.Method);
        if (!TryGetId("orderId", out var orderId) && !await TryGetReferenceAsync(ct))
        {
            if (isCustomer)
                await RedirectToStoreAsync("/checkout");
            else
                await Send.OkAsync(new { status = "error", message = "Invalid order id." }, ct);
            return;
        }

        if (isCustomer)
        {
            await CompleteAsync("order", orderId, () => _payments.HandleGeideaCallbackAsync(orderId, ct), ct);
            await RedirectToOrderAsync(orderId);
            return;
        }

        await _payments.HandleGeideaCallbackAsync(orderId, ct);
        await Send.OkAsync(new { status = "success" }, ct);

        // Geidea's own name for the order number, in the query or a posted form.
        async Task<bool> TryGetReferenceAsync(CancellationToken token)
        {
            var reference = QueryValue("merchantReferenceId");
            if (string.IsNullOrEmpty(reference) && HttpContext.Request.HasFormContentType)
                reference = (await HttpContext.Request.ReadFormAsync(token))["merchantReferenceId"].FirstOrDefault();
            return int.TryParse(reference, out orderId) && orderId > 0;
        }
    }
}

public sealed class GeideaServiceCallbackEndpoint : EndpointWithoutRequest
{
    private readonly IPaymentService _payments;

    public GeideaServiceCallbackEndpoint(IPaymentService payments) => _payments = payments;

    public override void Configure()
    {
        Post("payments/geidea/service-callback");
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!int.TryParse(Query<string>("purchaseId"), out var purchaseId))
        {
            await Send.OkAsync(new { status = "error", message = "Invalid purchase id." }, ct);
            return;
        }

        await _payments.HandleServiceGeideaCallbackAsync(purchaseId, ct);
        await Send.OkAsync(new { status = "success" }, ct);
    }
}

public sealed class TamaraWebhookEndpoint : EndpointWithoutRequest<TamaraWebhookAckResponse>
{
    private readonly IPaymentService _payments;
    private readonly ILogger<TamaraWebhookEndpoint> _logger;
    private readonly TamaraSettings _tamara;

    public TamaraWebhookEndpoint(
        IPaymentService payments,
        ILogger<TamaraWebhookEndpoint> logger,
        IOptions<TamaraSettings> tamara)
    {
        _payments = payments;
        _logger = logger;
        _tamara = tamara.Value;
    }

    public override void Configure()
    {
        Post("api/payments/tamara/webhook", GatewayPaths.TamaraWebhook, GatewayPaths.TamaraNotification);
        RoutePrefixOverride(string.Empty);
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        // Tamara signs the webhook token (header and/or ?tamaraToken=) with the merchant's
        // notification token. Reject anything that does not verify before reading the body.
        var token = PaymentVerificationRules.ExtractTamaraToken(
            HttpContext.Request.Headers.Authorization.ToString(),
            HttpContext.Request.Query["tamaraToken"].ToString());

        if (!PaymentVerificationRules.IsValidTamaraWebhookToken(token, _tamara.NotificationToken))
        {
            _logger.LogWarning(
                "Tamara webhook rejected: missing or invalid token (notification token configured: {Configured}).",
                !string.IsNullOrWhiteSpace(_tamara.NotificationToken));
            await Send.UnauthorizedAsync(ct);
            return;
        }

        using var reader = new StreamReader(HttpContext.Request.Body);
        var body = await reader.ReadToEndAsync(ct);

        _logger.LogInformation("Tamara webhook received ({Length} bytes).", body.Length);

        TamaraNotificationPayload? notification;
        try
        {
            notification = JsonSerializer.Deserialize<TamaraNotificationPayload>(body);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed to parse Tamara webhook payload.");
            await Send.OkAsync(new TamaraWebhookAckResponse
            {
                Success = false,
                Message = "Invalid JSON payload."
            }, ct);
            return;
        }

        if (notification is null)
        {
            await Send.OkAsync(new TamaraWebhookAckResponse
            {
                Success = false,
                Message = "Invalid payload."
            }, ct);
            return;
        }

        var result = await _payments.HandleTamaraWebhookAsync(notification, $"Bearer {token}", ct);
        await Send.OkAsync(result, ct);
    }
}

/// <summary>
/// A customer coming back from a payment gateway. They are always sent on to a storefront page, even
/// when the check fails: the payment is verified server to server and reconciled in the background.
/// </summary>
public abstract class PaymentReturnEndpoint : EndpointWithoutRequest
{
    private readonly string _frontend;
    private readonly ILogger _logger;

    protected PaymentReturnEndpoint(IOptions<AppUrlOptions> urls, ILogger logger)
    {
        _frontend = urls.Value.FrontendBaseUrl.TrimEnd('/');
        _logger = logger;
    }

    /// <summary>First value only: a gateway may append its own parameters to ours.</summary>
    protected string? QueryValue(string name) => HttpContext.Request.Query[name].FirstOrDefault();

    protected bool TryGetId(string name, out int id) => int.TryParse(QueryValue(name), out id) && id > 0;

    protected async Task CompleteAsync(string kind, int id, Func<Task> complete, CancellationToken ct)
    {
        try
        {
            await complete();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "Payment return for {Kind} #{Id} could not be completed.", kind, id);
        }
    }

    // Response.Redirect() only sets headers: FastEndpoints then replies 204 and the browser stays put.
    protected Task RedirectToStoreAsync(string path) =>
        Send.RedirectAsync($"{_frontend}{path}", isPermanent: false, allowRemoteRedirects: true);

    /// <summary>
    /// The guest token is the one put in the return address when the payment started. It is only
    /// passed on (the order endpoint validates it) and never created here.
    /// </summary>
    protected Task RedirectToOrderAsync(int orderId)
    {
        var token = QueryValue("token");
        return RedirectToStoreAsync(string.IsNullOrEmpty(token)
            ? $"/order/confirmation/{orderId}"
            : $"/order/confirmation/{orderId}?token={Uri.EscapeDataString(token)}");
    }
}

public sealed class TamaraReturnEndpoint : PaymentReturnEndpoint
{
    private readonly IPaymentService _payments;

    public TamaraReturnEndpoint(
        IPaymentService payments,
        IOptions<AppUrlOptions> urls,
        ILogger<TamaraReturnEndpoint> logger) : base(urls, logger) => _payments = payments;

    public override void Configure()
    {
        Get("api/payments/tamara/return", GatewayPaths.TamaraReturn);
        RoutePrefixOverride(string.Empty);
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!TryGetId("orderId", out var orderId))
        {
            await RedirectToStoreAsync("/checkout");
            return;
        }

        await CompleteAsync("order", orderId, () => _payments.HandleTamaraReturnAsync(
            orderId,
            QueryValue("status") ?? string.Empty,
            QueryValue("tamara_order_id") ?? QueryValue("order_id"),
            CartHttp.GetUserId(User),
            CartHttp.GetGuestCartId(HttpContext),
            ct), ct);

        await RedirectToOrderAsync(orderId);
    }
}

public sealed class TamaraServiceReturnEndpoint : PaymentReturnEndpoint
{
    private readonly IPaymentService _payments;

    public TamaraServiceReturnEndpoint(
        IPaymentService payments,
        IOptions<AppUrlOptions> urls,
        ILogger<TamaraServiceReturnEndpoint> logger) : base(urls, logger) => _payments = payments;

    public override void Configure()
    {
        Get("payments/tamara/service-return");
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!TryGetId("purchaseId", out var purchaseId))
        {
            await RedirectToStoreAsync("/services");
            return;
        }

        await CompleteAsync("service purchase", purchaseId, () => _payments.HandleServiceTamaraReturnAsync(
            purchaseId,
            QueryValue("status") ?? string.Empty,
            QueryValue("tamara_order_id") ?? QueryValue("order_id"),
            ct), ct);

        await RedirectToStoreAsync($"/services/confirmation/{purchaseId}");
    }
}

public sealed class TabbyReturnEndpoint : PaymentReturnEndpoint
{
    private readonly IPaymentService _payments;

    public TabbyReturnEndpoint(
        IPaymentService payments,
        IOptions<AppUrlOptions> urls,
        ILogger<TabbyReturnEndpoint> logger) : base(urls, logger) => _payments = payments;

    public override void Configure()
    {
        Get("api/payments/tabby/return", GatewayPaths.TabbyReturn);
        RoutePrefixOverride(string.Empty);
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!TryGetId("orderId", out var orderId))
        {
            await RedirectToStoreAsync("/checkout");
            return;
        }

        await CompleteAsync("order", orderId, () => _payments.HandleTabbyReturnAsync(
            orderId,
            QueryValue("status") ?? string.Empty,
            QueryValue("payment_id"),
            CartHttp.GetUserId(User),
            CartHttp.GetGuestCartId(HttpContext),
            ct), ct);

        await RedirectToOrderAsync(orderId);
    }
}

public sealed class TabbyServiceReturnEndpoint : PaymentReturnEndpoint
{
    private readonly IPaymentService _payments;

    public TabbyServiceReturnEndpoint(
        IPaymentService payments,
        IOptions<AppUrlOptions> urls,
        ILogger<TabbyServiceReturnEndpoint> logger) : base(urls, logger) => _payments = payments;

    public override void Configure()
    {
        Get("payments/tabby/service-return");
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!TryGetId("purchaseId", out var purchaseId))
        {
            await RedirectToStoreAsync("/services");
            return;
        }

        await CompleteAsync("service purchase", purchaseId, () => _payments.HandleServiceTabbyReturnAsync(
            purchaseId,
            QueryValue("status") ?? string.Empty,
            QueryValue("payment_id"),
            ct), ct);

        await RedirectToStoreAsync($"/services/confirmation/{purchaseId}");
    }
}

/// <summary>
/// The one address every gateway uses for service purchases: Geidea calls it (POST), and all three
/// send the customer back to it (GET).
/// </summary>
public sealed class ServicePaymentReturnEndpoint : PaymentReturnEndpoint
{
    private readonly IPaymentService _payments;

    public ServicePaymentReturnEndpoint(
        IPaymentService payments,
        IOptions<AppUrlOptions> urls,
        ILogger<ServicePaymentReturnEndpoint> logger) : base(urls, logger) => _payments = payments;

    public override void Configure()
    {
        Verbs(FastEndpoints.Http.GET, FastEndpoints.Http.POST);
        Routes(GatewayPaths.ServiceReturn);
        RoutePrefixOverride(string.Empty);
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var hasId = TryGetId("purchaseId", out var purchaseId);

        if (HttpMethods.IsPost(HttpContext.Request.Method))
        {
            if (hasId)
                await _payments.HandleServiceGeideaCallbackAsync(purchaseId, ct);
            await Send.OkAsync(hasId
                ? new { status = "success", message = string.Empty }
                : new { status = "error", message = "Invalid purchase id." }, ct);
            return;
        }

        if (!hasId)
        {
            await RedirectToStoreAsync("/services");
            return;
        }

        await CompleteAsync("service purchase", purchaseId, () => _payments.HandleServiceReturnAsync(
            purchaseId,
            QueryValue("status"),
            QueryValue("tamara_order_id") ?? QueryValue("order_id"),
            QueryValue("payment_id"),
            ct), ct);

        await RedirectToStoreAsync($"/services/confirmation/{purchaseId}");
    }
}

public sealed class CompletePaymentEndpoint : Endpoint<CompletePaymentRequest, CompletePaymentResponse>
{
    private readonly ICheckoutService _checkout;

    public CompletePaymentEndpoint(ICheckoutService checkout) => _checkout = checkout;

    public override void Configure()
    {
        Post("checkout/orders/{orderId}/complete-payment");
        AllowAnonymous();
        Options(o => o.RequireRateLimiting(RateLimitPolicies.Orders));
    }

    public override async Task HandleAsync(CompletePaymentRequest req, CancellationToken ct)
    {
        if (!int.TryParse(Route<string>("orderId"), out var orderId))
        {
            ThrowError("Invalid order.", StatusCodes.Status400BadRequest);
            return;
        }

        try
        {
            var result = await _checkout.CompletePaymentAsync(
                orderId,
                CartHttp.GetUserId(User),
                CartHttp.GetGuestCartId(HttpContext),
                req,
                ct);
            if (result is null)
            {
                await Send.ForbiddenAsync(ct);
                return;
            }

            await Send.OkAsync(result, ct);
        }
        catch (InvalidOperationException ex) when (ex.IsForCaller())
        {
            ThrowError(ex.Message, StatusCodes.Status400BadRequest);
        }
    }
}

public sealed class GetPaymentMethodsEndpoint : EndpointWithoutRequest<PaymentMethodsResponse>
{
    private readonly ICheckoutService _checkout;

    public GetPaymentMethodsEndpoint(ICheckoutService checkout) => _checkout = checkout;

    public override void Configure()
    {
        Get("checkout/payment-methods");
        AllowAnonymous();
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!decimal.TryParse(Query<string>("total"), out var total) || total < 0)
        {
            ThrowError("Query parameter 'total' is required.", StatusCodes.Status400BadRequest);
            return;
        }

        var methods = await _checkout.GetPaymentMethodsAsync(total, CartHttp.GetUserId(User), ct);
        await Send.OkAsync(methods, ct);
    }
}
