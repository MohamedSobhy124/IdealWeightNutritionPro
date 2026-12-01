using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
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

    public async Task SendOrderConfirmationAsync(int orderId, CancellationToken cancellationToken = default)
    {
        var order = await _db.OrderHeaders
            .AsNoTracking()
            .Include(o => o.Details)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null || string.IsNullOrWhiteSpace(order.Email))
            return;

        var productIds = order.Details.Select(d => d.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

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
                    Name = user.Name ?? order.Name ?? string.Empty,
                    PhoneNumber = user.PhoneNumber
                };

                try
                {
                    await _inApp.NotifyUserAsync(
                        user.Id,
                        "Order Confirmed",
                        $"Your order #{order.Id} has been confirmed. Total: AED {order.OrderTotal:N2}",
                        "Order",
                        orderId: order.Id,
                        cancellationToken: cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to send in-app order confirmation for order #{OrderId}", orderId);
                }
            }
        }

        var invoiceOrder = MapInvoiceOrder(order);
        var invoiceLines = order.Details.Select(d => MapInvoiceLine(d, products)).ToList();
        var subject = $"Order Confirmation #{order.Id} - Ideal Weight";
        var body = BuildConfirmationEmailBody(order, invoiceLines);

        byte[]? pdf = null;
        try
        {
            pdf = _invoices.GenerateInvoicePdf(invoiceOrder, invoiceLines, invoiceCustomer);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to generate invoice PDF for order #{OrderId}", orderId);
        }

        var recipient = order.Email.Trim();
        if (pdf is { Length: > 0 })
        {
            await _email.SendWithAttachmentAsync(
                recipient,
                subject,
                body,
                pdf,
                $"Invoice-{order.Id}.pdf",
                cancellationToken);
        }
        else
        {
            await _email.SendAsync(recipient, subject, body, cancellationToken);
        }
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
            try
            {
                await _inApp.NotifyUserAsync(
                    order.ApplicationUserId,
                    "Order Delivered",
                    $"Your order #{order.Id} has been delivered.",
                    "Order",
                    orderId: order.Id,
                    cancellationToken: cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send delivery in-app notification for order #{OrderId}", orderId);
            }
        }
    }

    public async Task<byte[]?> GenerateInvoicePdfAsync(
        int orderId,
        string? userId,
        string? accessToken,
        CancellationToken cancellationToken = default)
    {
        var order = await _db.OrderHeaders
            .AsNoTracking()
            .Include(o => o.Details)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null)
            return null;

        var isOwner = !string.IsNullOrEmpty(userId) && order.ApplicationUserId == userId;
        if (!isOwner && !_accessTokens.IsValid(order.Id, order.ApplicationUserId, order.Email, accessToken))
            return null;

        return await BuildInvoicePdfAsync(order, cancellationToken);
    }

    public async Task<byte[]?> GenerateInvoicePdfForAdminAsync(
        int orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await _db.OrderHeaders
            .AsNoTracking()
            .Include(o => o.Details)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        return order is null ? null : await BuildInvoicePdfAsync(order, cancellationToken);
    }

    private async Task<byte[]?> BuildInvoicePdfAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        var orderId = order.Id;
        var productIds = order.Details.Select(d => d.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        InvoiceCustomer? invoiceCustomer = null;
        if (!string.IsNullOrEmpty(order.ApplicationUserId))
        {
            var user = await _users.Users.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == order.ApplicationUserId, cancellationToken);
            if (user is not null)
            {
                invoiceCustomer = new InvoiceCustomer
                {
                    Email = user.Email,
                    Name = user.Name ?? order.Name ?? string.Empty
                };
            }
        }

        var invoiceOrder = MapInvoiceOrder(order);
        var invoiceLines = order.Details.Select(d => MapInvoiceLine(d, products)).ToList();

        try
        {
            return _invoices.GenerateInvoicePdf(invoiceOrder, invoiceLines, invoiceCustomer);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to generate invoice PDF for order #{OrderId}", orderId);
            return null;
        }
    }

    private static InvoiceOrder MapInvoiceOrder(OrderHeader order) => new()
    {
        Id = order.Id,
        Email = order.Email,
        OrderDate = order.OrderDate,
        OrderTotal = order.OrderTotal,
        PaymentStatus = order.PaymentStatus,
        PhoneNumber = order.PhoneNumber,
        StreetAddress = order.StreetAddress,
        City = order.City,
        State = order.State,
        Name = order.Name,
        PromoCodeText = order.PromoCodeText,
        DiscountAmount = order.DiscountAmount,
        OrderSubtotal = order.OrderSubtotal
    };

    private static InvoiceLine MapInvoiceLine(
        OrderDetail detail,
        IReadOnlyDictionary<int, Domain.Catalogue.Product> products)
    {
        products.TryGetValue(detail.ProductId, out var product);
        return new InvoiceLine
        {
            Name = product?.Title ?? $"Product #{detail.ProductId}",
            Count = detail.Count,
            Price = detail.Price
        };
    }

    private string BuildConfirmationEmailBody(OrderHeader order, IReadOnlyList<InvoiceLine> items)
    {
        var siteName = _configuration["SiteSettings:Business:Name"] ?? "Ideal Weight Nutrition";
        var rows = string.Join(
            string.Empty,
            items.Select(i =>
                $"<tr><td>{System.Net.WebUtility.HtmlEncode(i.Name)}</td>" +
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

        return $"""
            <p>Hi {System.Net.WebUtility.HtmlEncode(order.Name)},</p>
            <p>Thank you for your order at {System.Net.WebUtility.HtmlEncode(siteName)}.</p>
            <p><strong>Order #{order.Id}</strong> · {order.OrderDate:dd MMM yyyy}</p>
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
            <p>Your invoice is attached to this email.</p>
            """;
    }
}
