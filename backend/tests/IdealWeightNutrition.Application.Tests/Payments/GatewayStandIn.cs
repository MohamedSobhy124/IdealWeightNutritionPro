using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace IdealWeightNutrition.Application.Tests.Payments;

/// <param name="Connection">Requests with the same number came in over the same connection.</param>
internal sealed record GatewayCall(string Method, string Path, JsonElement Body, string? Authorization, int Connection);

/// <summary>
/// Answers as Geidea, Tabby and Tamara on this computer and remembers what it was asked, so no test
/// ever reaches a real gateway.
/// </summary>
internal sealed class GatewayStandIn : IDisposable
{
    public const string GeideaSession = "geidea-session";
    public const string TabbyPayment = "tabby-payment";
    public const string TamaraOrder = "tamara-order";

    private readonly HttpListener _listener;
    private readonly ConcurrentDictionary<string, Payment> _payments = new();
    private readonly ConcurrentDictionary<string, (int Status, object Answer)> _refusals = new();

    private sealed record Payment(string Status, decimal? Amount, string? Reference, string GatewayId, bool IsCaptured = false);

    public GatewayStandIn()
    {
        (_listener, Url) = Listen();
        _ = Task.Run(ServeAsync);
    }

    /// <summary>A free port can be reserved by Windows or taken by another test run, so it tries a few.</summary>
    private static (HttpListener Listener, string Url) Listen()
    {
        for (var attempt = 1; ; attempt++)
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
            probe.Stop();
            var listener = new HttpListener();
            listener.Prefixes.Add(url + "/");
            try
            {
                listener.Start();
                return (listener, url);
            }
            catch (HttpListenerException) when (attempt < 10)
            {
                // Its port is not ours. Take the next one.
            }
        }
    }

    public string Url { get; }
    public ConcurrentQueue<GatewayCall> Calls { get; } = new();

    /// <summary>Requests to this path wait until <see cref="Release"/>.</summary>
    public string? HoldPath { get; set; }
    public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>What Geidea says about the payment made under our reference.</summary>
    public void Geidea(string reference, string status, decimal? amount, string id = "geidea-order") =>
        _payments["geidea:" + reference] = new(status, amount, reference, id);

    /// <summary>What Tabby says about its payment <paramref name="id"/>.</summary>
    /// <param name="isCaptured">False for a payment that was closed without taking anything.</param>
    public void Tabby(string id, string status, decimal? amount, string? reference, bool isCaptured = true) =>
        _payments["tabby:" + id] = new(status, amount, reference, id, isCaptured && status == "CLOSED");

    /// <summary>What Tamara says about its order <paramref name="id"/>.</summary>
    public void Tamara(string id, string status, decimal? amount, string? reference) =>
        _payments["tamara:" + id] = new(status, amount, reference, id);

    /// <summary>Requests whose address ends like this get this answer instead.</summary>
    public void Refuse(string pathEnd, int status, object answer) => _refusals[pathEnd] = (status, answer);

    public void StopRefusing(string pathEnd) => _refusals.TryRemove(pathEnd, out _);

    public IEnumerable<string> Paths => Calls.Select(c => $"{c.Method} {c.Path}");

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception) { return; }

            _ = Task.Run(() => AnswerAsync(context));
        }
    }

    private async Task AnswerAsync(HttpListenerContext context)
    {
        using var reader = new StreamReader(context.Request.InputStream);
        var text = await reader.ReadToEndAsync();
        var body = text.Length == 0 ? default : JsonDocument.Parse(text).RootElement;
        var path = context.Request.Url!.AbsolutePath;
        Calls.Enqueue(new(
            context.Request.HttpMethod, path, body, context.Request.Headers["Authorization"], context.Request.RemoteEndPoint.Port));

        if (HoldPath is not null && path.Contains(HoldPath, StringComparison.Ordinal))
        {
            Held.TrySetResult();
            await Release.Task;
        }

        var (status, answer) = _refusals.FirstOrDefault(r => path.EndsWith(r.Key, StringComparison.Ordinal)) is { Key: not null } refusal
            ? refusal.Value
            : Answer(context.Request.HttpMethod, path, context.Request.QueryString["MerchantReferenceId"], body);
        try
        {
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(answer));
            context.Response.Close();
        }
        catch (HttpListenerException)
        {
            // The caller did not wait for the answer.
        }
    }

    private (int Status, object Answer) Answer(string method, string path, string? reference, JsonElement body)
    {
        var id = path.Split('/') is { Length: > 2 } parts ? parts[^1] : string.Empty;
        return (method, path) switch
        {
            ("POST", "/payment-intent/api/v2/direct/session") =>
                (200, new { responseCode = "000", detailedResponseCode = "000", session = new { id = GeideaSession } }),
            ("GET", "/pgw/api/v1/direct/order") => (200, _payments.TryGetValue("geidea:" + reference, out var paid)
                ? new { responseCode = "000", detailedResponseCode = "000", order = new { orderId = paid.GatewayId, status = paid.Status, amount = paid.Amount } }
                : new { responseCode = "100", detailedResponseCode = "100", detailedResponseMessage = "No orders found" }),
            ("POST", "/pgw/api/v2/direct/refund") => (200, new { responseCode = "000", detailedResponseCode = "000" }),

            ("POST", "/api/v2/checkout") => (200, new
            {
                id = "tabby-session", status = "created", payment = new { id = TabbyPayment },
                configuration = new { available_products = new { installments = new[] { new { web_url = "https://checkout.tabby.test/1" } } } }
            }),
            (_, _) when path.StartsWith("/api/v2/payments/") => AnswerAsTabby(path["/api/v2/payments/".Length..].Split('/'), body),

            ("POST", "/checkout") => (200, new
            {
                order_id = TamaraOrder, checkout_id = "tamara-checkout", checkout_url = "https://checkout.tamara.test/1", status = "new"
            }),
            ("POST", "/checkout/payment-options-pre-check") => (200, new { has_available_payment_options = true }),
            ("POST", "/payments/capture") => (200, new { order_id = TamaraOrder, capture_id = "tamara-capture" }),
            ("POST", _) when path.EndsWith("/authorise") => _payments.TryGetValue("tamara:" + path.Split('/')[2], out var approved)
                && approved.Status is "approved"
                    ? (200, new { order_id = approved.GatewayId, status = "authorised" })
                    : (409, new { message = "The order is not approved", errors = new[] { new { error_code = "transition_not_allowed" } } }),
            ("POST", _) when path.EndsWith("/cancel") && path.StartsWith("/orders/") =>
                (200, new { order_id = path.Split('/')[2], cancel_id = "tamara-cancel" }),
            ("POST", _) when path.EndsWith("/refund") && path.StartsWith("/merchants/") =>
                (200, new { order_id = path.Split('/')[3], refund_id = "tamara-refund", capture_id = "tamara-capture", status = "fully_refunded" }),
            ("GET", _) when path.StartsWith("/orders/") => _payments.TryGetValue("tamara:" + id, out var order)
                ? (200, new
                {
                    order_id = order.GatewayId, order_reference_id = order.Reference, status = order.Status,
                    total_amount = order.Amount is null ? null : new { amount = order.Amount, currency = "AED" }
                })
                : (404, new { message = "order_not_found", errors = new[] { new { error_code = "order_not_found" } } }),

            _ => (404, new { error = "not part of the stand-in", path })
        };
    }

    private (int Status, object Answer) AnswerAsTabby(string[] path, JsonElement body)
    {
        var action = path.ElementAtOrDefault(1);
        if (action is not (null or "close" or "refunds") || !_payments.TryGetValue("tabby:" + path[0], out var payment))
            return (404, new { status = "error", errorType = "not_found", error = "not found" });
        if (action is "close")
            _payments["tabby:" + path[0]] = payment = payment with { Status = "CLOSED" };

        var amount = payment.Amount?.ToString("F2");
        return (200, new
        {
            id = path[0], status = payment.Status, amount, order = new { reference_id = payment.Reference },
            captures = payment.IsCaptured ? new[] { new { id = "tabby-capture", amount } } : [],
            refunds = action is "refunds"
                ? new[]
                {
                    new { id = "earlier-refund", reference_id = "refund-1" },
                    new { id = "tabby-refund", reference_id = body.GetProperty("reference_id").GetString()! }
                }
                : []
        });
    }

    public void Dispose()
    {
        Release.TrySetResult();
        _listener.Close();
    }
}
