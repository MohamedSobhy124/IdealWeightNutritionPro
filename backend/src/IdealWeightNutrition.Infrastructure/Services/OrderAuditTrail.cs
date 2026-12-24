using System.Security.Claims;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Records what staff do to an order, with who did it.</summary>
internal sealed class OrderAuditTrail
{
    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IHttpContextAccessor _httpContext;

    public OrderAuditTrail(AppDbContext db, IDateTimeProvider clock, IHttpContextAccessor httpContext)
    {
        _db = db;
        _clock = clock;
        _httpContext = httpContext;
    }

    public (string? Id, string? Email) CurrentUser
    {
        get
        {
            var user = _httpContext.HttpContext?.User;
            return (user?.FindFirstValue(ClaimTypes.NameIdentifier), user?.FindFirstValue(ClaimTypes.Email));
        }
    }

    public async Task LogAsync(
        int orderHeaderId,
        string action,
        string? actionDetails = null,
        string? oldOrderStatus = null,
        string? newOrderStatus = null,
        string? oldPaymentStatus = null,
        string? newPaymentStatus = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var http = _httpContext.HttpContext;
            var (userId, userEmail) = CurrentUser;
            var ip = http?.Connection.RemoteIpAddress?.ToString();
            var userAgent = http?.Request.Headers.UserAgent.ToString();
            var now = _clock.Now;

            _db.OrderAuditLogs.Add(new OrderAuditLog
            {
                OrderHeaderId = orderHeaderId,
                Action = action,
                ActionDetails = Truncate(actionDetails, 500),
                PerformedByUserId = userId,
                PerformedByUserEmail = userEmail,
                OldOrderStatus = oldOrderStatus,
                NewOrderStatus = newOrderStatus,
                OldPaymentStatus = oldPaymentStatus,
                NewPaymentStatus = newPaymentStatus,
                ActionDate = now,
                IpAddress = Truncate(ip, 45),
                UserAgent = Truncate(userAgent, 500),
                CreatedBy = userId,
                CreatedDate = now,
                IsDeleted = false
            });
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // Audit logging must not block order operations.
        }
    }

    public static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            return value;

        return value[..maxLength];
    }
}
