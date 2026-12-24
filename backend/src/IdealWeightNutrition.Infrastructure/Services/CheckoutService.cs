using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Infrastructure.Delivery;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class CheckoutService : ICheckoutService
{
    private readonly AppDbContext _db;
    private readonly ICartService _cart;
    private readonly IPromoCodeService _promoCodes;
    private readonly IInventoryService _inventory;
    private readonly IOtpService _otp;
    private readonly IEmailService _email;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IDateTimeProvider _clock;
    private readonly IPaymentService _payments;
    private readonly IGuestAccountService _guestAccounts;
    private readonly IInAppNotificationService _inAppNotifications;
    private readonly IOrderNotificationService _orderNotifications;
    private readonly ILogger<CheckoutService> _logger;

    private readonly OwnStockHolds _ownHolds;
    private readonly PlacedOrders _placedOrders;

    public CheckoutService(
        AppDbContext db,
        ICartService cart,
        IPromoCodeService promoCodes,
        IInventoryService inventory,
        IOtpService otp,
        IEmailService email,
        UserManager<ApplicationUser> users,
        IDateTimeProvider clock,
        IPaymentService payments,
        IGuestAccountService guestAccounts,
        IInAppNotificationService inAppNotifications,
        IOrderNotificationService orderNotifications,
        OwnStockHolds ownHolds,
        PlacedOrders placedOrders,
        ILogger<CheckoutService> logger)
    {
        _ownHolds = ownHolds;
        _placedOrders = placedOrders;
        _db = db;
        _cart = cart;
        _promoCodes = promoCodes;
        _inventory = inventory;
        _otp = otp;
        _email = email;
        _users = users;
        _clock = clock;
        _payments = payments;
        _guestAccounts = guestAccounts;
        _inAppNotifications = inAppNotifications;
        _orderNotifications = orderNotifications;
        _logger = logger;
    }

    public async Task<IReadOnlyList<CityDto>> ListCitiesAsync(CancellationToken cancellationToken = default) =>
        await _db.Cities
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .Select(c => new CityDto
            {
                Id = c.Id,
                Name = c.Name,
                NameAr = c.NameAr,
                Emirate = c.Emirate,
                DeliveryCharge = c.DeliveryCharge
            })
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RemoteAreaDto>> ListRemoteAreasAsync(
        int cityId,
        CancellationToken cancellationToken = default) =>
        await _db.RemoteAreas
            .AsNoTracking()
            .Where(r => r.CityId == cityId && r.IsActive)
            .OrderBy(r => r.DisplayOrder)
            .ThenBy(r => r.Name)
            .Select(r => new RemoteAreaDto
            {
                Id = r.Id,
                CityId = r.CityId,
                Name = r.Name,
                NameAr = r.NameAr,
                DeliveryCharge = r.DeliveryCharge
            })
            .ToListAsync(cancellationToken);

    public async Task<ShippingQuoteResponse> GetShippingQuoteAsync(
        string? userId,
        string? guestCartId,
        ShippingQuoteRequest request,
        CancellationToken cancellationToken = default)
    {
        var cart = await RequireNonEmptyCartAsync(userId, guestCartId, cancellationToken);
        var (city, remoteArea) = await ResolveDestinationAsync(request.CityId, request.RemoteAreaId, cancellationToken);
        var delivery = await QuoteDeliveryAsync(cart.Items, cart.Subtotal, city, remoteArea, cancellationToken);
        var discount = cart.Discount;
        var merchandiseTotal = Math.Max(0, cart.Subtotal - discount);

        return new ShippingQuoteResponse
        {
            Subtotal = cart.Subtotal,
            Discount = discount,
            Shipping = delivery.FinalCharge,
            Total = merchandiseTotal + delivery.FinalCharge,
            CityName = city.Name,
            AreaName = remoteArea?.Name,
            BaseShipping = delivery.BaseCharge,
            IsFreeDelivery = delivery.IsFree,
            FreeDeliveryAvailable = delivery.AllLinesAllowFree,
            FreeDeliveryThreshold = delivery.Threshold,
            AmountRemainingForFreeDelivery = delivery.AmountRemainingForFree
        };
    }

    public async Task RequestCheckoutOtpAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new InvalidOperationException("Email is required.");

        var normalized = email.Trim().ToLowerInvariant();
        if (!IsValidEmail(normalized))
            throw new InvalidOperationException("Please enter a valid email address.");

        await OtpMailer.SendAsync(
            _otp,
            _email,
            _logger,
            normalized,
            OtpPurpose.Checkout,
            "Email verification code — Ideal Weight Nutrition",
            otp => OtpMailer.CodeBody("Please confirm your email to complete your Ideal Weight Nutrition order.", otp),
            cancellationToken);
    }

    public async Task<CheckoutEmailStatusResponse> GetCheckoutEmailStatusAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new InvalidOperationException("Email is required.");

        var normalized = email.Trim().ToLowerInvariant();
        if (!IsValidEmail(normalized))
            throw new InvalidOperationException("Please enter a valid email address.");

        var hasPreviousOrder = await HasPreviousOrderAsync(normalized, cancellationToken);
        var accountExists = await _otp.IsEmailVerifiedAsync(normalized, OtpPurpose.Checkout, cancellationToken)
            && await _db.Users.AsNoTracking()
                .AnyAsync(u => u.Email != null && u.Email.ToLower() == normalized, cancellationToken);

        return new CheckoutEmailStatusResponse
        {
            VerificationRequired = !hasPreviousOrder,
            AccountExists = accountExists
        };
    }

    /// <summary>An email that has ordered before was already verified then; it skips the checkout code.</summary>
    private Task<bool> HasPreviousOrderAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        _db.OrderHeaders
            .AsNoTracking()
            .AnyAsync(o => o.Email != null && o.Email.ToLower() == normalizedEmail, cancellationToken);

    public Task<OtpVerificationResult> VerifyCheckoutOtpAsync(
        string email,
        string otp,
        CancellationToken cancellationToken = default) =>
        _otp.VerifyOtpAsync(email, otp, OtpPurpose.Checkout, cancellationToken);

    public async Task<PaymentMethodsResponse> GetPaymentMethodsAsync(
        double orderTotal,
        string? userId,
        CancellationToken cancellationToken = default)
    {
        var methods = await _payments.GetAvailableMethodsAsync(orderTotal, cancellationToken);
        var isCompany = await IsCompanyUserAsync(userId, cancellationToken);

        // Company accounts are invoiced and cannot pay online; everyone else pays online only.
        return new PaymentMethodsResponse
        {
            Methods = methods.Methods
                .Where(m => isCompany
                    ? m.Id == PaymentMethods.Cod
                    : m.Id != PaymentMethods.Cod)
                .ToList()
        };
    }

    private async Task<bool> IsCompanyUserAsync(string? userId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(userId))
            return false;

        var companyId = await _users.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.CompanyId)
            .FirstOrDefaultAsync(cancellationToken);
        return companyId is > 0;
    }

    /// <summary>
    /// Rejects a payment method the customer was not offered (unknown, cash for a retail customer,
    /// or one unavailable for this total, e.g. Tamara/Tabby below their minimum).
    /// </summary>
    private async Task EnsurePaymentMethodAllowedAsync(
        string paymentMethod,
        double orderTotal,
        string? userId,
        CancellationToken cancellationToken)
    {
        var offered = await GetPaymentMethodsAsync(orderTotal, userId, cancellationToken);
        var method = offered.Methods.FirstOrDefault(m => m.Id == paymentMethod);
        if (method is null)
            throw new InvalidOperationException("This payment method is not available.");
        if (!method.Available)
            throw new InvalidOperationException(method.UnavailableReason ?? "This payment method is not available.");
    }

    public async Task<CompletePaymentResponse?> CompletePaymentAsync(
        int orderId,
        string? userId,
        string? guestCartId,
        CompletePaymentRequest proof,
        CancellationToken cancellationToken = default) =>
        await _placedOrders.MaySeePaymentAsync(orderId, userId, proof, cancellationToken)
            ? await _payments.CompleteAsync(orderId, userId, guestCartId, cancellationToken)
            : null;

    /// <summary>Takes the code off the cart, so the customer can go on at the normal price.</summary>
    private async Task<InvalidOperationException> RemoveUsedUpPromoAsync(
        PromoCodeLimitException reason,
        string? userId,
        string? guestCartId,
        CancellationToken cancellationToken)
    {
        await _cart.RemovePromoAsync(userId, guestCartId, cancellationToken);
        return new InvalidOperationException($"{reason.Message} It was removed from your cart. Please check the new total.");
    }

    public async Task<CreateOrderResponse> CreateOrderAsync(
        string? userId,
        string? guestCartId,
        CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateOrderRequest(request);

        if (request.CheckoutKey is not { } key)
            return await PlaceOrderAsync(userId, guestCartId, request, cancellationToken);

        var paymentMethod = NormalizePaymentMethod(request.PaymentMethod);
        if (await _placedOrders.FindAsync(key, request, paymentMethod, userId, cancellationToken) is { } placed)
            return placed;

        try
        {
            return await PlaceOrderAsync(userId, guestCartId, request, cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
        {
            // The same order may have been placed by a request that arrived together with this one: it
            // took the key, the last unit in stock or the last use of a promo code.
            _db.ChangeTracker.Clear();
            if (await _placedOrders.FindAsync(key, request, paymentMethod, userId, cancellationToken) is { } other)
                return other;
            throw;
        }
    }

    private async Task<CreateOrderResponse> PlaceOrderAsync(
        string? userId,
        string? guestCartId,
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var cart = await RequireNonEmptyCartAsync(userId, guestCartId, cancellationToken);
        var ownOrderIds = await _ownHolds.FindOrdersAsync(userId, guestCartId, cancellationToken);
        await _inventory.EnsureStockAvailableAsync(cart.Items, ownOrderIds, cancellationToken);

        var email = request.Email.Trim().ToLowerInvariant();
        var isGuest = string.IsNullOrEmpty(userId);

        // The cart does not know a guest's email, so their limit is checked here, before anything is created.
        var promoId = cart.AppliedPromo?.Id;
        if (promoId is not null)
        {
            try
            {
                await _promoCodes.EnsureWithinLimitsAsync(
                    promoId.Value, new PromoCustomer(userId, email, OwnOrderIds: ownOrderIds), cancellationToken);
            }
            catch (PromoCodeLimitException ex)
            {
                throw await RemoveUsedUpPromoAsync(ex, userId, guestCartId, cancellationToken);
            }
        }

        // Anything with an account needs proof of the email; a plain guest order skips it for repeat emails.
        var otpRequired = isGuest
            && (request.LinkToExistingAccount || request.CreateAccountForGuest || !await HasPreviousOrderAsync(email, cancellationToken));
        if (otpRequired)
        {
            var verified = await _otp.IsEmailVerifiedAsync(email, OtpPurpose.Checkout, cancellationToken);
            if (!verified)
            {
                if (string.IsNullOrWhiteSpace(request.Otp))
                    throw new InvalidOperationException("Please verify your email with the one-time code.");

                var otpResult = await _otp.VerifyOtpAsync(email, request.Otp, OtpPurpose.Checkout, cancellationToken);
                if (!otpResult.IsValid)
                    throw new InvalidOperationException(otpResult.Message ?? "Invalid verification code.");
            }
        }

        var (city, remoteArea) = await ResolveDestinationAsync(request.CityId, request.RemoteAreaId, cancellationToken);
        var areaName = remoteArea?.Name;
        var delivery = await QuoteDeliveryAsync(cart.Items, cart.Subtotal, city, remoteArea, cancellationToken);
        var shipping = delivery.FinalCharge;
        var subtotal = cart.Subtotal;
        var discount = cart.Discount;
        var merchandiseTotal = Math.Max(0, subtotal - discount);
        var total = merchandiseTotal + shipping;
        var now = _clock.Now;

        // A sale can end while the customer is checking out. They agree to the new total first.
        if (request.ExpectedTotal is { } shown && Math.Abs(shown - total) > 0.01)
            throw new InvalidOperationException("The total has changed. Please check the new amount and try again.");

        // Validate before any side effects (guest account creation, order rows).
        await EnsurePaymentMethodAllowedAsync(
            NormalizePaymentMethod(request.PaymentMethod), total, userId, cancellationToken);

        string? orderUserId = userId;
        var isGuestOrder = isGuest;
        var accountCreated = false;
        var accountLinked = false;

        if (isGuest)
        {
            var guestAccount = await _guestAccounts.ResolveOrCreateAsync(
                email,
                request.Name,
                request.PhoneNumber,
                request.StreetAddress,
                city.Name,
                request.State,
                request.PostalCode,
                request.CreateAccountForGuest,
                request.LinkToExistingAccount,
                cancellationToken);

            if (guestAccount.UserId is not null)
            {
                orderUserId = guestAccount.UserId;
                isGuestOrder = false;
                accountCreated = guestAccount.CreatedNewAccount;
                accountLinked = guestAccount.LinkedExistingAccount;
            }
        }

        var (orderStatus, paymentStatus) = await ResolveStatusesAsync(orderUserId, cancellationToken);
        var paymentMethod = NormalizePaymentMethod(request.PaymentMethod);
        var isOnlinePayment = IsOnlinePayment(paymentMethod);

        if (isOnlinePayment && await IsCompanyUserAsync(orderUserId, cancellationToken))
            throw new InvalidOperationException("This email belongs to a company account. Please sign in to place the order.");

        if (isOnlinePayment)
        {
            orderStatus = OrderStatuses.Pending;
            paymentStatus = PaymentStatuses.Pending;
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var order = new OrderHeader
        {
            CheckoutKey = request.CheckoutKey,
            ApplicationUserId = orderUserId,
            Email = email,
            IsGuestOrder = isGuestOrder,
            OrderDate = now,
            ShippingDate = DateTime.MinValue,
            OrderSubtotal = subtotal,
            DiscountAmount = discount > 0 ? discount : null,
            PromoCodeId = cart.AppliedPromo?.Id,
            PromoCodeText = cart.AppliedPromo?.Code,
            OrderTotal = total,
            OrderStatus = orderStatus,
            PaymentStatus = paymentStatus,
            PaymentMethod = paymentMethod,
            PaymentDate = DateTime.MinValue,
            PaymentDueDate = DateTime.MinValue,
            PhoneNumber = request.PhoneNumber.Trim(),
            StreetAddress = request.StreetAddress.Trim(),
            City = city.Name,
            Area = areaName,
            State = string.IsNullOrWhiteSpace(request.State) ? "UAE" : request.State.Trim(),
            PostalCode = string.IsNullOrWhiteSpace(request.PostalCode) ? "00000" : request.PostalCode.Trim(),
            Name = request.Name.Trim()
        };

        _db.OrderHeaders.Add(order);
        await _db.SaveChangesAsync(cancellationToken);

        var orderProductIds = cart.Items
            .Where(i => i.ComboOfferId is null or 0)
            .Select(i => i.ProductId)
            .Distinct()
            .ToList();
        var orderProducts = orderProductIds.Count == 0
            ? new Dictionary<int, Product>()
            : await _db.Products
                .AsNoTracking()
                .Include(p => p.Variants.Where(v => !v.IsDeleted))
                .Where(p => orderProductIds.Contains(p.Id) && !p.IsDeleted)
                .ToDictionaryAsync(p => p.Id, cancellationToken);

        var lines = new List<OrderDetail>();
        for (var i = 0; i < cart.Items.Count; i++)
        {
            var item = cart.Items[i];
            var variantId = item.ProductVariantId;
            if (variantId is not > 0
                && orderProducts.TryGetValue(item.ProductId, out var product)
                && product.ProductType == ProductType.Variable)
            {
                variantId = product.Variants
                    .Where(v => !v.IsDeleted && v.StockQuantity > 0)
                    .MinBy(v => v.Price)?.Id
                    ?? throw new InvalidOperationException($"\"{item.Title}\" is out of stock.");
            }

            lines.Add(new OrderDetail
            {
                OrderHeaderId = order.Id,
                ProductId = item.ProductId,
                Count = item.Quantity,
                Price = item.UnitPrice,
                ProductVariantId = variantId,
                FlashSaleItemId = item.FlashSaleItemId,
                ComboOfferId = item.ComboOfferId,
                PromoCodeDiscountAmount = discount > 0 ? cart.LineDiscounts[i] : null
            });
        }

        // Every order holds its stock from here on. An online order that is not paid in time gives it
        // back when it is cancelled (PaymentVerification settings).
        await _inventory.ReserveStockForOrderAsync(order.Id, lines, ownOrderIds, cancellationToken);
        _db.OrderDetails.AddRange(lines);
        await _db.SaveChangesAsync(cancellationToken);

        // The promo code use is held in the same way, so two unpaid orders cannot share the last one.
        if (promoId is not null)
        {
            try
            {
                await _promoCodes.ReserveUsageAsync(
                    promoId.Value,
                    PromoUse.ForOrder(order.Id),
                    new PromoCustomer(orderUserId, email, OwnOrderIds: ownOrderIds),
                    cancellationToken);
            }
            catch (PromoCodeLimitException ex)
            {
                await transaction.RollbackAsync(cancellationToken);
                throw await RemoveUsedUpPromoAsync(ex, userId, guestCartId, cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);

        // The order exists now. Finish it even when the customer's connection drops, so that sending it
        // again finds a complete order.
        cancellationToken = CancellationToken.None;
        await _inventory.SendStockAlertsAsync(cancellationToken);

        if (isOnlinePayment && userId is null)
            await _cart.RememberOpenOrderAsync(guestCartId, order.Id, cancellationToken);

        if (otpRequired)
        {
            // Single use: a verification backs exactly one order.
            await _otp.ConsumeVerificationAsync(email, OtpPurpose.Checkout, cancellationToken);
        }

        try
        {
            await _inAppNotifications.NotifyAdminsAsync(
                "New Order Received",
                $"New order #{order.Id} has been placed by {order.Name}. Total: AED {order.OrderTotal:N2}",
                "Order",
                order.Id,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to create in-app notification for order #{OrderId}", order.Id);
        }

        PaymentInitiationResult? paymentInit = null;
        if (isOnlinePayment)
        {
            try
            {
                paymentInit = await _payments.InitiateAsync(order, cart.Items, request, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Payment initiation failed for order {OrderId}", order.Id);
                await _inventory.ReleaseReservedStockAsync(order.Id, CancellationToken.None);
                await _promoCodes.ReleaseUsageAsync(PromoUse.ForOrder(order.Id), CancellationToken.None);
                await _placedOrders.ForgetAsync(order.Id, CancellationToken.None);
                throw new InvalidOperationException(ex.IsForCaller() ? ex.Message : CallerErrors.PaymentNotStarted);
            }
        }
        else
        {
            await _cart.ClearCartAsync(userId, guestCartId, cancellationToken);
            try
            {
                await _orderNotifications.SendOrderConfirmationAsync(order.Id, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to send order confirmation for order #{OrderId}", order.Id);
            }
        }

        return await _placedOrders.RememberAsync(order, paymentInit, accountCreated, accountLinked, cancellationToken);
    }

    private static bool IsOnlinePayment(string paymentMethod) =>
        paymentMethod is PaymentMethods.Geidea or PaymentMethods.Tamara or PaymentMethods.Tabby;

    private static string NormalizePaymentMethod(string method)
    {
        var value = method.Trim();
        if (value.Equals("cod", StringComparison.OrdinalIgnoreCase)
            || value.Equals("cash on delivery", StringComparison.OrdinalIgnoreCase))
            return PaymentMethods.Cod;
        if (value.Equals("geidea", StringComparison.OrdinalIgnoreCase)
            || value.Equals("card", StringComparison.OrdinalIgnoreCase))
            return PaymentMethods.Geidea;
        if (value.Equals("tamara", StringComparison.OrdinalIgnoreCase))
            return PaymentMethods.Tamara;
        if (value.Equals("tabby", StringComparison.OrdinalIgnoreCase)
            || value.Equals("tappy", StringComparison.OrdinalIgnoreCase))
            return PaymentMethods.Tabby;
        return value;
    }

    private async Task<(string orderStatus, string paymentStatus)> ResolveStatusesAsync(
        string? userId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(userId))
            return (OrderStatuses.Pending, PaymentStatuses.Pending);

        var user = await _users.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user?.CompanyId is > 0)
            return (OrderStatuses.Paid, PaymentStatuses.DelayedPayment);

        return (OrderStatuses.Pending, PaymentStatuses.Pending);
    }

    private static void ValidateOrderRequest(CreateOrderRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Name is required.");
        if (string.IsNullOrWhiteSpace(request.Email))
            throw new InvalidOperationException("Email is required.");
        if (!IsValidEmail(request.Email.Trim().ToLowerInvariant()))
            throw new InvalidOperationException("Please enter a valid email address.");
        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
            throw new InvalidOperationException("Phone number is required.");
        if (string.IsNullOrWhiteSpace(request.StreetAddress))
            throw new InvalidOperationException("Street address is required.");
        if (request.CityId <= 0)
            throw new InvalidOperationException("City is required.");
        if (string.IsNullOrWhiteSpace(request.PaymentMethod))
            throw new InvalidOperationException("Payment method is required.");
        if (request.CheckoutKey is { } key && !(key.Length is >= 16 and <= 64 && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')))
            throw new InvalidOperationException("Invalid checkout key.");
    }

    private async Task<Contracts.Cart.CartResponse> RequireNonEmptyCartAsync(
        string? userId,
        string? guestCartId,
        CancellationToken cancellationToken)
    {
        var cart = await _cart.GetCartAsync(userId, guestCartId, cancellationToken);
        if (cart.Items.Count == 0)
            throw new InvalidOperationException("Your cart is empty.");

        return cart;
    }

    /// <summary>
    /// Validates the delivery destination the same way for the quote and the order: the city
    /// must be active, a selected area must be active and belong to the city, and a city that
    /// has areas requires one to be selected.
    /// </summary>
    private async Task<(City City, RemoteArea? RemoteArea)> ResolveDestinationAsync(
        int cityId,
        int? remoteAreaId,
        CancellationToken cancellationToken)
    {
        var city = await _db.Cities
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == cityId && c.IsActive, cancellationToken)
            ?? throw new InvalidOperationException("Selected city is not available.");

        if (remoteAreaId is > 0)
        {
            var area = await _db.RemoteAreas
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    r => r.Id == remoteAreaId && r.CityId == city.Id && r.IsActive,
                    cancellationToken)
                ?? throw new InvalidOperationException("Selected area is not available.");

            return (city, area);
        }

        var hasRemoteAreas = await _db.RemoteAreas
            .AnyAsync(r => r.CityId == city.Id && r.IsActive, cancellationToken);
        if (hasRemoteAreas)
            throw new InvalidOperationException("Please select a delivery area.");

        return (city, null);
    }

    private async Task<DeliveryQuote> QuoteDeliveryAsync(
        IReadOnlyList<Contracts.Cart.CartItemDto> items,
        double subtotal,
        City city,
        RemoteArea? remoteArea,
        CancellationToken cancellationToken)
    {
        var lines = await LoadDeliveryLinesAsync(items, cancellationToken);
        var baseCharge = remoteArea?.DeliveryCharge ?? city.DeliveryCharge;
        return DeliveryCalculator.Calculate(lines, subtotal, baseCharge);
    }

    /// <summary>
    /// Free-delivery settings per cart line: a combo line uses the combo's own settings,
    /// any other line its product's. Missing or deleted items never allow free delivery.
    /// </summary>
    private async Task<IReadOnlyList<DeliveryLine>> LoadDeliveryLinesAsync(
        IReadOnlyList<Contracts.Cart.CartItemDto> items,
        CancellationToken cancellationToken)
    {
        var comboIds = items
            .Where(i => i.ComboOfferId is > 0)
            .Select(i => i.ComboOfferId!.Value)
            .Distinct()
            .ToList();
        var productIds = items
            .Where(i => i.ComboOfferId is not > 0)
            .Select(i => i.ProductId)
            .Distinct()
            .ToList();

        var combos = comboIds.Count == 0
            ? new Dictionary<int, DeliveryLine>()
            : await _db.ComboOffers
                .AsNoTracking()
                .Where(c => comboIds.Contains(c.Id) && !c.IsDeleted)
                .ToDictionaryAsync(
                    c => c.Id,
                    c => new DeliveryLine(true, c.AllowFreeDelivery, c.FreeDeliveryMinimumAmount),
                    cancellationToken);

        var products = productIds.Count == 0
            ? new Dictionary<int, DeliveryLine>()
            : await _db.Products
                .AsNoTracking()
                .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
                .ToDictionaryAsync(
                    p => p.Id,
                    p => new DeliveryLine(true, p.AllowFreeDelivery, p.FreeDeliveryMinimumAmount),
                    cancellationToken);

        return items
            .Select(i => i.ComboOfferId is > 0
                ? combos.GetValueOrDefault(i.ComboOfferId.Value, DeliveryLine.Missing)
                : products.GetValueOrDefault(i.ProductId, DeliveryLine.Missing))
            .ToList();
    }

    private static bool IsValidEmail(string email) =>
        email.Contains('@') && email.Contains('.') && email.Length >= 5;
}
