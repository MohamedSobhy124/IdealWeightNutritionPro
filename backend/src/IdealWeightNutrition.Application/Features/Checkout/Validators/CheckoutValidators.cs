using FluentValidation;
using IdealWeightNutrition.Application.Validation;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Contracts.Services;

namespace IdealWeightNutrition.Application.Features.Checkout.Validators;

public sealed class ApplyPromoRequestValidator : AbstractValidator<ApplyPromoRequest>
{
    public ApplyPromoRequestValidator() => RuleFor(x => x.Code).Required("Promo code").AtMost(50, "Promo code");
}

public sealed class CheckoutOtpRequestValidator : AbstractValidator<CheckoutOtpRequest>
{
    public CheckoutOtpRequestValidator() => RuleFor(x => x.Email).Email();
}

public sealed class VerifyCheckoutOtpRequestValidator : AbstractValidator<VerifyCheckoutOtpRequest>
{
    public VerifyCheckoutOtpRequestValidator()
    {
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.Otp).Required("Verification code");
    }
}

public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderRequestValidator()
    {
        RuleFor(x => x.Name).Required("Name").AtMost(200, "Name");
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.PhoneNumber).Required("Phone number").AtMost(50, "Phone number");
        RuleFor(x => x.StreetAddress).Required("Street address").AtMost(500, "Street address");
        RuleFor(x => x.CityId).GreaterThan(0).WithMessage("City is required.");
        RuleFor(x => x.State).AtMost(100, "Emirate");
        RuleFor(x => x.PostalCode).AtMost(20, "Postal code");
        RuleFor(x => x.PaymentMethod).Required("Payment method");
        RuleFor(x => x.CheckoutKey).Matches("^[A-Za-z0-9-]{16,64}$").WithMessage("Invalid checkout key.");
    }
}

public sealed class ServiceCheckoutQuoteRequestValidator : AbstractValidator<ServiceCheckoutQuoteRequest>
{
    public ServiceCheckoutQuoteRequestValidator()
    {
        RuleFor(x => x.PromoCode).AtMost(50, "Promo code");
        RuleFor(x => x.CustomAmount).Amount("Amount");
    }
}

public sealed class CreateServicePurchaseRequestValidator : AbstractValidator<CreateServicePurchaseRequest>
{
    public CreateServicePurchaseRequestValidator()
    {
        RuleFor(x => x.Name).Required("Name").AtMost(200, "Name");
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.PhoneNumber).Required("Phone number").AtMost(50, "Phone number");
        RuleFor(x => x.PromoCode).AtMost(50, "Promo code");
        RuleFor(x => x.CustomAmount).Amount("Amount");
    }
}
