using FluentValidation;
using IdealWeightNutrition.Application.Validation;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Contracts.Returns;

namespace IdealWeightNutrition.Application.Features.Admin.Validators;

// These hold the limits of the database columns: without them a longer text or a larger amount ends in
// "unexpected error". What has to be filled in is checked by the admin services.

public sealed class UpsertAdminBlogPostRequestValidator : AbstractValidator<UpsertAdminBlogPostRequest>
{
    public UpsertAdminBlogPostRequestValidator()
    {
        RuleFor(x => x.Slug).AtMost(200, "Slug");
        RuleFor(x => x.Title).AtMost(300, "Title");
        RuleFor(x => x.TitleAr).AtMost(300, "Arabic title");
        RuleFor(x => x.Category).AtMost(100, "Category");
        RuleFor(x => x.CategoryAr).AtMost(100, "Arabic category");
        RuleFor(x => x.Author).AtMost(150, "Author");
        RuleFor(x => x.AuthorAr).AtMost(150, "Arabic author");
        RuleFor(x => x.MetaDescription).AtMost(300, "Meta description");
        RuleFor(x => x.MetaDescriptionAr).AtMost(300, "Arabic meta description");
        RuleFor(x => x.MetaKeywords).AtMost(500, "Meta keywords");
        RuleFor(x => x.MetaKeywordsAr).AtMost(500, "Arabic meta keywords");
    }
}

public sealed class UpsertAdminComboOfferRequestValidator : AbstractValidator<UpsertAdminComboOfferRequest>
{
    public UpsertAdminComboOfferRequestValidator()
    {
        RuleFor(x => x.Name).AtMost(100, "Name");
        RuleFor(x => x.NameAr).AtMost(100, "Arabic name");
        RuleFor(x => x.Description).AtMost(500, "Description");
        RuleFor(x => x.DescriptionAr).AtMost(500, "Arabic description");
        RuleFor(x => x.ImageUrl).AtMost(500, "Image address");
        RuleFor(x => x.ComboPrice).Amount("Combo price");
        RuleFor(x => x.FreeDeliveryMinimumAmount).Amount("Free delivery minimum amount");
    }
}

public sealed class AddAdminComboOfferItemRequestValidator : AbstractValidator<AddAdminComboOfferItemRequest>
{
    public AddAdminComboOfferItemRequestValidator() => RuleFor(x => x.Quantity).Units("Quantity");
}

public sealed class UpdateAdminComboOfferItemRequestValidator : AbstractValidator<UpdateAdminComboOfferItemRequest>
{
    public UpdateAdminComboOfferItemRequestValidator() => RuleFor(x => x.Quantity).Units("Quantity");
}

public sealed class UpsertAdminFlashSaleRequestValidator : AbstractValidator<UpsertAdminFlashSaleRequest>
{
    public UpsertAdminFlashSaleRequestValidator()
    {
        RuleFor(x => x.Name).AtMost(100, "Name");
        RuleFor(x => x.NameAr).AtMost(100, "Arabic name");
        RuleFor(x => x.Description).AtMost(500, "Description");
        RuleFor(x => x.DescriptionAr).AtMost(500, "Arabic description");
        RuleFor(x => x.ImageUrl).AtMost(500, "Image address");
    }
}

public sealed class AddAdminFlashSaleItemRequestValidator : AbstractValidator<AddAdminFlashSaleItemRequest>
{
    public AddAdminFlashSaleItemRequestValidator()
    {
        RuleFor(x => x.FlashSalePrice).Amount("Flash sale price");
        RuleFor(x => x.FlashSaleQuantity).Units("Flash sale quantity");
    }
}

public sealed class UpdateAdminFlashSaleItemRequestValidator : AbstractValidator<UpdateAdminFlashSaleItemRequest>
{
    public UpdateAdminFlashSaleItemRequestValidator()
    {
        RuleFor(x => x.FlashSalePrice).Amount("Flash sale price");
        RuleFor(x => x.FlashSaleQuantity).Units("Flash sale quantity");
    }
}

public sealed class UpsertAdminPromoCodeRequestValidator : AbstractValidator<UpsertAdminPromoCodeRequest>
{
    public UpsertAdminPromoCodeRequestValidator()
    {
        RuleFor(x => x.Code).AtMost(50, "Promo code");
        RuleFor(x => x.Description).AtMost(200, "Description");
        RuleFor(x => x.DiscountValue).Amount("Discount value");
        RuleFor(x => x.MinimumOrderAmount).Amount("Minimum order amount");
        RuleFor(x => x.MaximumDiscountAmount).Amount("Maximum discount amount");
    }
}

public sealed class UpsertAdminServiceRequestValidator : AbstractValidator<UpsertAdminServiceRequest>
{
    public UpsertAdminServiceRequestValidator()
    {
        RuleFor(x => x.Title).AtMost(500, "Title");
        RuleFor(x => x.TitleAr).AtMost(500, "Arabic title");
        RuleFor(x => x.Price).Amount("Price");
    }
}

public sealed class UpsertAdminServiceOfferRequestValidator : AbstractValidator<UpsertAdminServiceOfferRequest>
{
    public UpsertAdminServiceOfferRequestValidator() => RuleFor(x => x.DiscountValue).Amount("Discount value");
}

public sealed class UpdateAdminServicePurchaseRequestValidator : AbstractValidator<UpdateAdminServicePurchaseRequest>
{
    public UpdateAdminServicePurchaseRequestValidator() => RuleFor(x => x.AmountPaid).Amount("Amount paid");
}

public sealed class UpsertAdminCityRequestValidator : AbstractValidator<UpsertAdminCityRequest>
{
    public UpsertAdminCityRequestValidator() => RuleFor(x => x.DeliveryCharge).Amount("Delivery charge");
}

public sealed class UpsertAdminRemoteAreaRequestValidator : AbstractValidator<UpsertAdminRemoteAreaRequest>
{
    public UpsertAdminRemoteAreaRequestValidator() => RuleFor(x => x.DeliveryCharge).Amount("Delivery charge");
}

public sealed class CreateAdminProductRequestValidator : AbstractValidator<CreateAdminProductRequest>
{
    public CreateAdminProductRequestValidator()
    {
        RuleFor(x => x.Title).AtMost(450, "Title");
        RuleFor(x => x.TitleAr).AtMost(500, "Arabic title");
        RuleFor(x => x.Price).Amount("Price");
        RuleFor(x => x.ListPrice).Amount("List price");
        RuleFor(x => x.StoreCost).Amount("Store cost");
        RuleFor(x => x.StockQuantity).Units("Stock quantity");
        RuleFor(x => x.FreeDeliveryMinimumAmount).Amount("Free delivery minimum amount");
    }
}

public sealed class UpdateAdminProductRequestValidator : AbstractValidator<UpdateAdminProductRequest>
{
    public UpdateAdminProductRequestValidator()
    {
        RuleFor(x => x.Title).AtMost(450, "Title");
        RuleFor(x => x.TitleAr).AtMost(500, "Arabic title");
        RuleFor(x => x.Price).Amount("Price");
        RuleFor(x => x.ListPrice).Amount("List price");
        RuleFor(x => x.StoreCost).Amount("Store cost");
        RuleFor(x => x.StockQuantity).Units("Stock quantity");
        RuleFor(x => x.FreeDeliveryMinimumAmount).Amount("Free delivery minimum amount");
        RuleForEach(x => x.Variants).ChildRules(variant =>
        {
            variant.RuleFor(v => v.Price).Amount("Price");
            variant.RuleFor(v => v.ListPrice).Amount("List price");
            variant.RuleFor(v => v.StockQuantity).Units("Stock quantity");
            variant.RuleFor(v => v.Sku).AtMost(100, "SKU");
        });
    }
}

public sealed class UpdateAdminProductVariantDetailRequestValidator : AbstractValidator<UpdateAdminProductVariantDetailRequest>
{
    public UpdateAdminProductVariantDetailRequestValidator()
    {
        RuleFor(x => x.Price).Amount("Price");
        RuleFor(x => x.ListPrice).Amount("List price");
        RuleFor(x => x.StockQuantity).Units("Stock quantity");
        RuleFor(x => x.Sku).AtMost(100, "SKU");
    }
}

public sealed class AddAdminProductOptionRequestValidator : AbstractValidator<AddAdminProductOptionRequest>
{
    public AddAdminProductOptionRequestValidator()
    {
        RuleFor(x => x.Name).AtMost(100, "Name");
        RuleFor(x => x.NameAr).AtMost(100, "Arabic name");
    }
}

public sealed class AddAdminProductOptionValueRequestValidator : AbstractValidator<AddAdminProductOptionValueRequest>
{
    public AddAdminProductOptionValueRequestValidator()
    {
        RuleFor(x => x.Value).AtMost(100, "Value");
        RuleFor(x => x.ValueAr).AtMost(100, "Arabic value");
    }
}

public sealed class CreateAdminUserRequestValidator : AbstractValidator<CreateAdminUserRequest>
{
    public CreateAdminUserRequestValidator()
    {
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.Name).AtMost(200, "Name");
    }
}

public sealed class UpdateAdminUserRequestValidator : AbstractValidator<UpdateAdminUserRequest>
{
    public UpdateAdminUserRequestValidator()
    {
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.Name).AtMost(200, "Name");
    }
}

public sealed class UpdateOrderDetailsRequestValidator : AbstractValidator<UpdateOrderDetailsRequest>
{
    public UpdateOrderDetailsRequestValidator()
    {
        RuleFor(x => x.Name).AtMost(200, "Name");
        RuleFor(x => x.PhoneNumber).AtMost(50, "Phone number");
        RuleFor(x => x.StreetAddress).AtMost(500, "Street address");
        RuleFor(x => x.City).AtMost(200, "City");
        RuleFor(x => x.Area).AtMost(200, "Area");
        RuleFor(x => x.Carrier).AtMost(100, "Carrier");
        RuleFor(x => x.TrackingNumber).AtMost(100, "Tracking number");
    }
}

public sealed class UpdateOrderLineRequestValidator : AbstractValidator<UpdateOrderLineRequest>
{
    public UpdateOrderLineRequestValidator()
    {
        RuleFor(x => x.Quantity).Units("Quantity");
        RuleFor(x => x.UnitPrice).Amount("Unit price");
    }
}

public sealed class ShipOrderRequestValidator : AbstractValidator<ShipOrderRequest>
{
    public ShipOrderRequestValidator()
    {
        RuleFor(x => x.Carrier).AtMost(100, "Carrier");
        RuleFor(x => x.TrackingNumber).AtMost(100, "Tracking number");
    }
}

public sealed class RefundOrderRequestValidator : AbstractValidator<RefundOrderRequest>
{
    public RefundOrderRequestValidator() => RuleFor(x => x.RefundAmount).Amount("Refund amount");
}

public sealed class ApproveReturnRequestValidator : AbstractValidator<ApproveReturnRequest>
{
    public ApproveReturnRequestValidator()
    {
        RuleFor(x => x.AdminNotes).AtMost(500, "Notes");
        RuleFor(x => x.ReturnTrackingNumber).AtMost(100, "Tracking number");
        RuleFor(x => x.ReturnCarrier).AtMost(50, "Carrier");
    }
}

public sealed class RejectReturnRequestValidator : AbstractValidator<RejectReturnRequest>
{
    public RejectReturnRequestValidator() => RuleFor(x => x.AdminNotes).AtMost(500, "Notes");
}

public sealed class CompleteReturnRequestValidator : AbstractValidator<CompleteReturnRequest>
{
    public CompleteReturnRequestValidator() => RuleFor(x => x.RefundAmount).Amount("Refund amount");
}

public sealed class CancelReturnRequestValidator : AbstractValidator<CancelReturnRequest>
{
    public CancelReturnRequestValidator() => RuleFor(x => x.AdminNotes).AtMost(500, "Notes");
}
