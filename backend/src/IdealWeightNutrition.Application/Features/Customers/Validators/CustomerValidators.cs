using FluentValidation;
using IdealWeightNutrition.Application.Validation;
using IdealWeightNutrition.Contracts.Newsletter;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Contracts.Returns;
using IdealWeightNutrition.Contracts.Reviews;
using IdealWeightNutrition.Contracts.Stock;

namespace IdealWeightNutrition.Application.Features.Customers.Validators;

public sealed class SubmitProductReviewRequestValidator : AbstractValidator<SubmitProductReviewRequest>
{
    public SubmitProductReviewRequestValidator()
    {
        RuleFor(x => x.Rating).InclusiveBetween(1, 5).WithMessage("Rating must be between 1 and 5.");
        RuleFor(x => x.Comment)
            .Must(comment => comment?.Trim().Length >= 10).WithMessage("Review must be at least 10 characters.")
            .AtMost(1000, "Review");
    }
}

public sealed class StockNotificationSubscribeRequestValidator : AbstractValidator<StockNotificationSubscribeRequest>
{
    public StockNotificationSubscribeRequestValidator()
    {
        RuleFor(x => x.Email).OptionalEmail();
        RuleFor(x => x.PhoneNumber).AtMost(20, "Phone number");
    }
}

public sealed class NewsletterSubscribeRequestValidator : AbstractValidator<NewsletterSubscribeRequest>
{
    public NewsletterSubscribeRequestValidator()
    {
        RuleFor(x => x.Email).OptionalEmail();
        RuleFor(x => x.Source).AtMost(50, "Source");
    }
}

public sealed class TrackOrderRequestValidator : AbstractValidator<TrackOrderRequest>
{
    public TrackOrderRequestValidator()
    {
        RuleFor(x => x.OrderId).GreaterThan(0).WithMessage("Order id and email are required.");
        RuleFor(x => x.Email).Required("Email");
    }
}

public sealed class CreateReturnRequestValidator : AbstractValidator<CreateReturnRequest>
{
    public CreateReturnRequestValidator()
    {
        RuleFor(x => x.Reason).Required("Return reason").AtMost(500, "Return reason");
        RuleFor(x => x.AdditionalNotes).AtMost(1000, "Additional notes");
        RuleFor(x => x.Items)
            .Must(items => items is { Count: > 0 }).WithMessage("At least one item must be selected for return.");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.ItemReason).AtMost(500, "Item reason");
            item.RuleFor(i => i.ItemCondition).AtMost(50, "Item condition");
        });
    }
}
