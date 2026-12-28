using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Utility;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Domain.Identity;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class OrderNotificationService : IOrderNotificationService
{
    private readonly AppDbContext _db;
    private readonly IEmailService _email;
    private readonly IInAppNotificationService _inApp;
    private readonly UserManager<ApplicationUser> _users;
    private readonly InvoiceService _invoices;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OrderNotificationService> _logger;
    private readonly IOrderAccessTokenService _accessTokens;
    private readonly AppUrlOptions _urls;

    public OrderNotificationService(
        AppDbContext db,
        IEmailService email,
        IInAppNotificationService inApp,
        UserManager<ApplicationUser> users,
        IConfiguration configuration,
        ILogger<OrderNotificationService> logger,
        IOrderAccessTokenService accessTokens,
        IOptions<AppUrlOptions> urls)
    {
        _accessTokens = accessTokens;
        _urls = urls.Value;
        _db = db;
        _email = email;
        _inApp = inApp;
        _users = users;
        _configuration = configuration;
        _logger = logger;
        _invoices = new InvoiceService(configuration);
    }

    public async Task AnnounceOrderAsync(int orderId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (await LoadOrderAsync(orderId, cancellationToken) is not { } order)
                return;

            await InAppAsync(order.Id, () => _inApp.NotifyAdminsAsync(
                "New Order Received",
                $"New order #{order.Id} has been placed by {order.Name}. Total: AED {order.OrderTotal:N2}",
                "Order",
                order.Id,
                cancellationToken: cancellationToken));

            if (!string.IsNullOrEmpty(order.ApplicationUserId))
            {
                await InAppAsync(order.Id, () => _inApp.NotifyUserAsync(
                    order.ApplicationUserId,
                    "Order Confirmed",
                    $"Your order #{order.Id} has been confirmed. Total: AED {order.OrderTotal:N2}",
                    "Order",
                    orderId: order.Id,
                    cancellationToken: cancellationToken));
            }

            await SendOrderEmailAsync(order, confirms: true, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send order confirmation for order #{OrderId}", orderId);
        }
    }

    public async Task AnnounceServicePurchaseAsync(int purchaseId, CancellationToken cancellationToken = default)
    {
        try
        {
            var purchase = await _db.ServicePurchases.AsNoTracking()
                .Include(p => p.ServiceSubscription)
                .FirstOrDefaultAsync(p => p.Id == purchaseId, cancellationToken);
            if (purchase is null)
                return;

            var customer = purchase.GuestName ?? await _users.Users.AsNoTracking()
                .Where(u => u.Id == purchase.ApplicationUserId)
                .Select(u => u.Name)
                .FirstOrDefaultAsync(cancellationToken);

            await _inApp.NotifyAdminsAsync(
                "New Service Purchase",
                $"Service purchase #{purchase.Id} for {purchase.ServiceSubscription?.Title} by {customer}. Paid: AED {purchase.PaidAmount():N2}",
                "ServiceSubscription",
                relatedId: purchase.Id,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to create in-app notification for service purchase #{PurchaseId}", purchaseId);
        }
    }

    public async Task SendOrderLinkAsync(int orderId, CancellationToken cancellationToken = default)
    {
        if (await LoadOrderAsync(orderId, cancellationToken) is { } order)
            await SendOrderEmailAsync(order, confirms: false, cancellationToken);
    }

    public async Task SendOrderDeliveredAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var order = await _db.OrderHeaders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null || string.IsNullOrWhiteSpace(order.Email))
            return;

        var subject = $"Order #{order.Id} Delivered - Ideal Weight";
        var body = $"""
            <p>Hi {System.Net.WebUtility.HtmlEncode(order.Name)},</p>
            <p>Your order <strong>#{order.Id}</strong> has been delivered. Thank you for shopping with Ideal Weight Nutrition.</p>
            """;

        await _email.SendAsync(order.Email.Trim(), subject, body, cancellationToken);

        if (!string.IsNullOrEmpty(order.ApplicationUserId))
        {
            await InAppAsync(order.Id, () => _inApp.NotifyUserAsync(
                order.ApplicationUserId,
                "Order Delivered",
                $"Your order #{order.Id} has been delivered.",
                "Order",
                orderId: order.Id,
                cancellationToken: cancellationToken));
        }
    }

    public async Task<byte[]?> GenerateInvoicePdfAsync(
        int orderId,
        string? userId,
        string? accessToken,
        CancellationToken cancellationToken = default)
    {
        var order = await LoadOrderAsync(orderId, cancellationToken);
        if (order is null)
            return null;

        var isOwner = !string.IsNullOrEmpty(userId) && order.ApplicationUserId == userId;
        if (!isOwner && !_accessTokens.IsValid(order.Id, order.ApplicationUserId, order.Email, accessToken))
            return null;

        return await BuildInvoicePdfAsync(order, await InvoiceLinesAsync(order, cancellationToken), cancellationToken);
    }

    public async Task<byte[]?> GenerateInvoicePdfForAdminAsync(
        int orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await LoadOrderAsync(orderId, cancellationToken);
        return order is null
            ? null
            : await BuildInvoicePdfAsync(order, await InvoiceLinesAsync(order, cancellationToken), cancellationToken);
    }

    private Task<OrderHeader?> LoadOrderAsync(int orderId, CancellationToken cancellationToken) =>
        _db.OrderHeaders
            .AsNoTracking()
            .Include(o => o.Details)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

    /// <summary>A message in the bell that fails must not stop the email.</summary>
    private async Task InAppAsync(int orderId, Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to create in-app notification for order #{OrderId}", orderId);
        }
    }

    /// <param name="confirms">The order was just placed. Otherwise the customer only asked for the link again.</param>
    private async Task SendOrderEmailAsync(OrderHeader order, bool confirms, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(order.Email))
            return;

        var lines = await InvoiceLinesAsync(order, cancellationToken);
        var pdf = confirms || HasInvoice(order) ? await BuildInvoicePdfAsync(order, lines, cancellationToken) : null;
        var subject = confirms ? $"Order Confirmation #{order.Id} - Ideal Weight" : $"Your order #{order.Id} - Ideal Weight";
        var body = BuildOrderEmailBody(order, lines, confirms, hasInvoice: pdf is { Length: > 0 });

        var recipient = order.Email.Trim();
        if (pdf is { Length: > 0 })
            await _email.SendWithAttachmentAsync(recipient, subject, body, pdf, $"Invoice-{order.Id}.pdf", cancellationToken);
        else
            await _email.SendAsync(recipient, subject, body, cancellationToken);
    }

    /// <summary>Not for an order that was cancelled or that still waits for an online payment.</summary>
    private static bool HasInvoice(OrderHeader order) =>
        order.OrderStatus != OrderStatuses.Cancelled && !WaitsForPayment(order);

    private static bool WaitsForPayment(OrderHeader order) =>
        OrderRules.IsOnlineMethod(order.PaymentMethod)
        && order.OrderStatus is null or "" or OrderStatuses.Pending
        && !OrderRules.IsPaymentSettled(order.PaymentStatus);

    private async Task<List<InvoiceLine>> InvoiceLinesAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        var names = await _db.NameLinesAsync(order.Details.ToList(), cancellationToken);
        return order.Details.Select(d => MapInvoiceLine(d, names[d.Id])).ToList();
    }

    private async Task<byte[]?> BuildInvoicePdfAsync(
        OrderHeader order, List<InvoiceLine> lines, CancellationToken cancellationToken)
    {
        InvoiceCustomer? invoiceCustomer = null;
        if (!string.IsNullOrEmpty(order.ApplicationUserId))
        {
            var user = await _users.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == order.ApplicationUserId, cancellationToken);
            if (user is not null)
            {
                invoiceCustomer = new InvoiceCustomer
                {
                    Email = user.Email ?? order.Email,
                    Name = user.Name ?? order.Name ?? string.Empty
                };
            }
        }

        try
        {
            return _invoices.GenerateInvoicePdf(MapInvoiceOrder(order), lines, invoiceCustomer);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to generate invoice PDF for order #{OrderId}", order.Id);
            return null;
        }
    }

    private static InvoiceOrder MapInvoiceOrder(OrderHeader order)
    {
        var amounts = OrderAmounts.Of(order);
        return new InvoiceOrder
        {
            Id = order.Id,
            Email = order.Email,
            OrderDate = order.OrderDate,
            PaymentStatus = order.PaymentStatus,
            PhoneNumber = order.PhoneNumber,
            StreetAddress = order.StreetAddress,
            City = order.City,
            State = order.State,
            Name = order.Name,
            PromoCodeText = order.PromoCodeText,
            Goods = amounts.Goods,
            Discount = amounts.Discount,
            Vat = amounts.Vat,
            Delivery = amounts.Delivery,
            Total = amounts.Total
        };
    }

    private static InvoiceLine MapInvoiceLine(OrderDetail detail, OrderLineName name) => new()
    {
        Name = name.Text,
        Details = name.Details,
        Count = detail.Count,
        Price = detail.Price
    };

    /// <summary>The order's state in the words the shop shows.</summary>
    private static string StateText(OrderHeader order) => order.OrderStatus switch
    {
        _ when WaitsForPayment(order) => "Waiting for payment",
        null or "" => "Pending",
        OrderStatuses.PreparingShipping => "Preparing shipment",
        OrderStatuses.OutForDelivery => "Out for delivery",
        OrderStatuses.PartiallyRefunded => "Partially refunded",
        OrderStatuses.ReturnApproved => "Return approved",
        OrderStatuses.ReturnRequested => "Return requested",
        var status => status
    };

    private string BuildOrderEmailBody(
        OrderHeader order, IReadOnlyList<InvoiceLine> items, bool confirms, bool hasInvoice)
    {
        var siteName = _configuration["SiteSettings:Business:Name"] ?? "Ideal Weight Nutrition";
        var rows = string.Join(
            string.Empty,
            items.Select(i =>
                $"<tr><td>{System.Net.WebUtility.HtmlEncode(i.Name)}" +
                (i.Details is null
                    ? "</td>"
                    : $"<br><span style=\"color:#6b7280;font-size:13px;\">{System.Net.WebUtility.HtmlEncode(i.Details)}</span></td>") +
                $"<td>{i.Count}</td><td>AED {i.Price * i.Count:N2}</td></tr>"));

        var orderUrl = $"{_urls.FrontendBaseUrl.TrimEnd('/')}/order/confirmation/{order.Id}";
        var token = _accessTokens.Create(order.Id, order.ApplicationUserId, order.Email);
        string linkNote;
        if (token is null)
        {
            linkNote = "Sign in to your account to see the order details.";
        }
        else
        {
            orderUrl += $"?token={Uri.EscapeDataString(token)}";
            linkNote = "This link is private to you. Don't forward this email: anyone with the link can see your order.";
        }

        var intro = confirms
            ? $"Thank you for your order at {System.Net.WebUtility.HtmlEncode(siteName)}."
            : $"Here is the link to your order at {System.Net.WebUtility.HtmlEncode(siteName)}, as you asked.";
        var state = confirms ? string.Empty : $" · {System.Net.WebUtility.HtmlEncode(StateText(order))}";
        var ending = hasInvoice ? "<p>Your invoice is attached to this email.</p>" : string.Empty;

        return $"""
            <p>Hi {System.Net.WebUtility.HtmlEncode(order.Name)},</p>
            <p>{intro}</p>
            <p><strong>Order #{order.Id}</strong> · {order.OrderDate:dd MMM yyyy}{state}</p>
            <table border="1" cellpadding="8" cellspacing="0" style="border-collapse:collapse;">
              <thead><tr><th>Item</th><th>Qty</th><th>Total</th></tr></thead>
              <tbody>{rows}</tbody>
            </table>
            <p><strong>Order total: AED {order.OrderTotal:N2}</strong></p>
            <p>
              <a href="{System.Net.WebUtility.HtmlEncode(orderUrl)}"
                 style="display:inline-block;padding:10px 18px;background:#16a34a;color:#ffffff;text-decoration:none;border-radius:6px;">
                View your order
              </a>
            </p>
            <p style="color:#6b7280;font-size:13px;">{linkNote}</p>
            {ending}
            """;
    }
}
