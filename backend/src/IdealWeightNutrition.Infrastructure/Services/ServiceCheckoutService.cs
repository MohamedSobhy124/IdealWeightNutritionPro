using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Contracts.Services;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Utility;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class ServiceCheckoutService : IServiceCheckoutService
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _payments;
    private readonly IOtpService _otp;
    private readonly IEmailService _email;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IGuestAccountService _guestAccounts;
    private readonly IOrderNotificationService _notifications;
    private readonly IPromoCodeService _promoCodes;
    private readonly IPaymentKeyService _paymentKeys;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<ServiceCheckoutService> _logger;

    public ServiceCheckoutService(
        AppDbContext db,
        IPaymentService payments,
        IOtpService otp,
        IEmailService email,
        UserManager<ApplicationUser> users,
        IGuestAccountService guestAccounts,
        IOrderNotificationService notifications,
        IPromoCodeService promoCodes,
        IPaymentKeyService paymentKeys,
        IDateTimeProvider clock,
        ILogger<ServiceCheckoutService> logger)
    {
        _db = db;
        _payments = payments;
        _otp = otp;
        _email = email;
        _users = users;
        _guestAccounts = guestAccounts;
        _notifications = notifications;
        _promoCodes = promoCodes;
        _paymentKeys = paymentKeys;
        _clock = clock;
        _logger = logger;
    }

    public async Task<ServiceCheckoutQuoteResponse> GetQuoteAsync(
        string? userId,
        ServiceCheckoutQuoteRequest request,
        CancellationToken cancellationToken = default)
    {
        var service = await LoadActiveServiceAsync(request.ServiceId, cancellationToken);
        var pricing = await CalculatePricingAsync(service, request, new PromoCustomer(userId), cancellationToken);

        return MapQuote(service, pricing);
    }

    public async Task RequestCheckoutOtpAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = email.Trim().ToLowerInvariant();
        await OtpMailer.SendAsync(
            _otp,
            _email,
            _logger,
            normalized,
            OtpPurpose.ServiceCheckout,
            "Email verification code — Ideal Weight Nutrition",
            otp => OtpMailer.CodeBody("Please confirm your email to complete your Ideal Weight Nutrition purchase.", otp),
            cancellationToken);
    }

    public async Task<CheckoutEmailStatusResponse> GetCheckoutEmailStatusAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = email.Trim().ToLowerInvariant();
        var accountExists = await _otp.IsEmailVerifiedAsync(normalized, OtpPurpose.ServiceCheckout, cancellationToken)
            && await _db.Users.AsNoTracking()
                .AnyAsync(u => u.Email != null && u.Email.ToLower() == normalized, cancellationToken);

        return new CheckoutEmailStatusResponse { VerificationRequired = true, AccountExists = accountExists };
    }

    public Task<OtpVerificationResult> VerifyCheckoutOtpAsync(
        string email,
        string otp,
        CancellationToken cancellationToken = default) =>
        _otp.VerifyOtpAsync(email, otp, OtpPurpose.ServiceCheckout, cancellationToken);

    public async Task<PaymentMethodsResponse> GetPaymentMethodsAsync(
        decimal amountToPay,
        CancellationToken cancellationToken = default)
    {
        if (amountToPay <= 0.01m)
            return new PaymentMethodsResponse { Methods = [] };

        var methods = await _payments.GetAvailableMethodsAsync(amountToPay, cancellationToken);
        return new PaymentMethodsResponse
        {
            Methods = methods.Methods
                .Where(m => !string.Equals(m.Id, PaymentMethods.Cod, StringComparison.OrdinalIgnoreCase))
                .ToList()
        };
    }

    public async Task<CreateServicePurchaseResponse> CreatePurchaseAsync(
        int serviceId,
        string? userId,
        CreateServicePurchaseRequest request,
        CancellationToken cancellationToken = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var isGuest = string.IsNullOrEmpty(userId);
        var emailVerified = !isGuest
            || await _otp.IsEmailVerifiedAsync(email, OtpPurpose.ServiceCheckout, cancellationToken);

        var service = await LoadActiveServiceAsync(serviceId, cancellationToken);
        var quoteRequest = new ServiceCheckoutQuoteRequest
        {
            ServiceId = serviceId,
            PromoCode = request.PromoCode,
            CustomAmount = request.CustomAmount
        };
        // Whether this email used the code before is only told to someone who proved it is theirs.
        var pricing = await CalculatePricingAsync(
            service,
            quoteRequest,
            new PromoCustomer(userId, emailVerified ? email : null, EmailVerified: emailVerified),
            cancellationToken);

        // The customer agreed to a price with this code. Never charge them the higher one silently.
        if (!string.IsNullOrWhiteSpace(request.PromoCode) && pricing.AppliedPromo is null)
            throw new InvalidOperationException(pricing.PromoMessage ?? "This promo code does not apply.");
        if (request.ExpectedAmount is { } shown && Math.Abs(shown - pricing.AmountToPay) >= 0.01m)
            throw new InvalidOperationException("The total has changed. Please check the new amount and try again.");

        // Reject a method the customer was not offered (e.g. Tamara/Tabby below their minimum)
        // before any account or purchase is created.
        if (!pricing.IsFree)
        {
            var requested = NormalizePaymentMethod(request.PaymentMethod)
                ?? throw new InvalidOperationException("Please select a payment method.");
            var offered = await GetPaymentMethodsAsync(pricing.AmountToPay, cancellationToken);
            var method = offered.Methods.FirstOrDefault(m => m.Id == requested);
            if (method is null || !method.Available)
                throw new InvalidOperationException(method?.UnavailableReason ?? "This payment method is not available.");
        }

        if (!emailVerified)
        {
            if (string.IsNullOrWhiteSpace(request.Otp))
                throw new InvalidOperationException("Please verify your email with the one-time code.");

            var otpResult = await _otp.VerifyOtpAsync(email, request.Otp, OtpPurpose.ServiceCheckout, cancellationToken);
            if (!otpResult.IsValid)
                throw new InvalidOperationException(otpResult.Message ?? "Invalid verification code.");
        }

        string? purchaseUserId = userId;
        var accountCreated = false;
        var accountLinked = false;

        if (isGuest)
        {
            var guestAccount = await _guestAccounts.ResolveOrCreateAsync(
                email,
                request.Name,
                request.PhoneNumber,
                streetAddress: null,
                city: null,
                state: null,
                postalCode: null,
                request.CreateAccountForGuest,
                request.LinkToExistingAccount,
                cancellationToken);

            if (guestAccount.UserId is not null)
            {
                purchaseUserId = guestAccount.UserId;
                accountCreated = guestAccount.CreatedNewAccount;
                accountLinked = guestAccount.LinkedExistingAccount;
            }
        }

        var isFree = pricing.IsFree;
        string? paymentMethod = null;
        if (!isFree)
        {
            paymentMethod = NormalizePaymentMethod(request.PaymentMethod);
            if (string.IsNullOrWhiteSpace(paymentMethod))
                throw new InvalidOperationException("Please select a payment method.");
        }

        var purchase = new ServicePurchase
        {
            ServiceSubscriptionId = service.Id,
            ApplicationUserId = purchaseUserId,
            GuestEmail = string.IsNullOrEmpty(purchaseUserId) ? email : null,
            GuestName = string.IsNullOrEmpty(purchaseUserId) ? request.Name.Trim() : null,
            GuestPhone = string.IsNullOrEmpty(purchaseUserId) ? request.PhoneNumber.Trim() : null,
            TotalAmount = pricing.TotalAmount,
            AmountPaid = pricing.AmountToPay,
            DiscountAmount = pricing.DiscountAmount,
            ServiceOfferId = pricing.AppliedOfferId,
            PromoCodeId = pricing.AppliedPromo?.Id,
            PromoCodeText = pricing.AppliedPromo?.Code,
            PurchaseDate = _clock.Now,
            Status = "Active",
            PaymentStatus = isFree ? ServicePayments.Approved : PaymentStatuses.Pending,
            PaymentIntentId = isFree ? "FREE" : paymentMethod
        };

        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            _db.ServicePurchases.Add(purchase);
            await _db.SaveChangesAsync(cancellationToken);
            if (purchase.PromoCodeId is { } promoId)
            {
                await _promoCodes.ReserveUsageAsync(
                    promoId,
                    PromoUse.ForService(purchase.Id),
                    new PromoCustomer(purchaseUserId, email, EmailVerified: isGuest),
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (isGuest)
        {
            // Single use: a verification backs exactly one purchase.
            await _otp.ConsumeVerificationAsync(email, OtpPurpose.ServiceCheckout, cancellationToken);
        }

        // Any other purchase is announced once it is paid.
        if (isFree)
        {
            await _notifications.AnnounceServicePurchaseAsync(purchase.Id, cancellationToken);
            return new CreateServicePurchaseResponse
            {
                PurchaseId = purchase.Id,
                PaymentStatus = purchase.PaymentStatus,
                AmountPaid = purchase.AmountPaid,
                PaymentMethod = null,
                RequiresPaymentAction = false,
                IsPaid = true,
                AccountCreated = accountCreated,
                AccountLinked = accountLinked,
                PaymentKey = _paymentKeys.ForServicePurchase(purchase.Id)
            };
        }

        PaymentInitiationResult? paymentInit = null;
        try
        {
            paymentInit = await _payments.InitiateServicePurchaseAsync(
                purchase,
                service,
                request,
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Service payment initiation failed for purchase {PurchaseId}", purchase.Id);
            await _promoCodes.ReleaseUsageAsync(PromoUse.ForService(purchase.Id), CancellationToken.None);
            throw new InvalidOperationException(ex.IsForCaller() ? ex.Message : CallerErrors.PaymentNotStarted);
        }

        return new CreateServicePurchaseResponse
        {
            PurchaseId = purchase.Id,
            PaymentStatus = purchase.PaymentStatus,
            AmountPaid = purchase.AmountPaid,
            PaymentMethod = paymentMethod,
            RequiresPaymentAction = true,
            PaymentSessionId = paymentInit?.SessionId,
            PaymentRedirectUrl = paymentInit?.RedirectUrl,
            IsPaid = false,
            AccountCreated = accountCreated,
            AccountLinked = accountLinked,
            PaymentKey = _paymentKeys.ForServicePurchase(purchase.Id)
        };
    }

    public async Task<CompleteServicePaymentResponse?> CompletePaymentAsync(
        int purchaseId,
        string? userId,
        string? paymentKey,
        CancellationToken cancellationToken = default)
    {
        var mayAsk = _paymentKeys.OpensServicePurchase(purchaseId, paymentKey)
            || (!string.IsNullOrEmpty(userId) && await _db.ServicePurchases.AsNoTracking()
                .AnyAsync(p => p.Id == purchaseId && p.ApplicationUserId == userId, cancellationToken));
        return mayAsk ? await _payments.CompleteServicePurchaseAsync(purchaseId, cancellationToken) : null;
    }

    private async Task<ServiceSubscription> LoadActiveServiceAsync(
        int serviceId,
        CancellationToken cancellationToken)
    {
        var service = await _db.ServiceSubscriptions
            .AsNoTracking()
            .Include(s => s.Offers)
            .FirstOrDefaultAsync(s => s.Id == serviceId && s.IsActive, cancellationToken);

        return service ?? throw new InvalidOperationException("Service not found or not active.");
    }

    private async Task<ServicePricing> CalculatePricingAsync(
        ServiceSubscription service,
        ServiceCheckoutQuoteRequest request,
        PromoCustomer customer,
        CancellationToken cancellationToken)
    {
        var listPrice = service.Price;
        var now = _clock.Now;
        // The same offer and price that the service page shows.
        var offer = ServiceOfferPrices.Active(service, now).FirstOrDefault();
        var totalAmount = offer is null ? listPrice : ServiceOfferPrices.PriceWith(listPrice, offer);

        CartPromoDto? appliedPromo = null;
        string? promoMessage = null;
        if (!string.IsNullOrWhiteSpace(request.PromoCode))
        {
            var offersWithCode = ServiceOfferPrices.WithCode(service, now);
            var promo = await _promoCodes.ValidateForServiceAsync(
                request.PromoCode,
                new PromoServiceLine(
                    service.Id,
                    listPrice,
                    totalAmount,
                    offersWithCode.ToDictionary(o => o.Key, o => ServiceOfferPrices.PriceWith(listPrice, o.Value))),
                customer,
                cancellationToken);
            promoMessage = promo.Message;
            if (promo.IsValid)
            {
                appliedPromo = promo.Promo;
                totalAmount -= promo.DiscountAmount;
                if (offersWithCode.TryGetValue(promo.Promo!.Id, out var offerWithCode))
                    offer = offerWithCode;
            }
        }

        var isFree = totalAmount <= 0.01m;
        decimal amountToPay = totalAmount;
        decimal? minPaymentAmount = null;

        if (!isFree
            && service.ServiceType == ServiceType.Offline
            && service.OfflinePaymentPercent is > 0)
        {
            minPaymentAmount = Prices.Round(totalAmount * service.OfflinePaymentPercent.Value / 100m);

            if (request.CustomAmount is > 0)
            {
                var custom = Prices.Round(request.CustomAmount.Value);
                if (custom < minPaymentAmount)
                {
                    throw new InvalidOperationException(
                        $"Amount must be at least AED {minPaymentAmount:0.##} ({service.OfflinePaymentPercent:0.##}% of total).");
                }

                if (custom > totalAmount)
                {
                    throw new InvalidOperationException(
                        $"Amount cannot exceed AED {totalAmount:0.##}.");
                }

                amountToPay = custom;
            }
            else
            {
                amountToPay = minPaymentAmount.Value;
            }
        }
        else if (isFree)
        {
            amountToPay = 0;
        }

        return new ServicePricing(
            listPrice,
            listPrice - totalAmount,
            totalAmount,
            amountToPay,
            minPaymentAmount,
            isFree,
            offer?.Id,
            appliedPromo,
            promoMessage);
    }

    private static ServiceCheckoutQuoteResponse MapQuote(ServiceSubscription service, ServicePricing pricing) =>
        new()
        {
            ServiceId = service.Id,
            ServiceTitle = service.Title,
            ServiceTitleAr = service.TitleAr,
            ListPrice = pricing.ListPrice,
            DiscountAmount = pricing.DiscountAmount,
            TotalAmount = pricing.TotalAmount,
            AmountToPay = pricing.AmountToPay,
            MinPaymentAmount = pricing.MinPaymentAmount,
            IsFree = pricing.IsFree,
            ServiceType = service.ServiceType.ToString(),
            AppliedOfferId = pricing.AppliedOfferId,
            AppliedPromoCode = pricing.AppliedPromo?.Code,
            PromoMessage = pricing.PromoMessage
        };

    private static string? NormalizePaymentMethod(string? method)
    {
        if (string.IsNullOrWhiteSpace(method))
            return null;

        return method.Trim() switch
        {
            var m when m.Equals(PaymentMethods.Geidea, StringComparison.OrdinalIgnoreCase) => PaymentMethods.Geidea,
            var m when m.Equals(PaymentMethods.Tamara, StringComparison.OrdinalIgnoreCase) => PaymentMethods.Tamara,
            var m when m.Equals(PaymentMethods.Tabby, StringComparison.OrdinalIgnoreCase) => PaymentMethods.Tabby,
            _ => throw new InvalidOperationException("Unsupported payment method for services.")
        };
    }

    private sealed record ServicePricing(
        decimal ListPrice,
        decimal DiscountAmount,
        decimal TotalAmount,
        decimal AmountToPay,
        decimal? MinPaymentAmount,
        bool IsFree,
        int? AppliedOfferId,
        CartPromoDto? AppliedPromo,
        string? PromoMessage);
}
