using FluentValidation;
using IdealWeightNutrition.Application.Validation;
using IdealWeightNutrition.Contracts.Chat;

namespace IdealWeightNutrition.Application.Features.Chat.Validators;

public sealed class StartChatRequestValidator : AbstractValidator<StartChatRequest>
{
    public StartChatRequestValidator()
    {
        RuleFor(x => x.Name).AtMost(100, "Name");
        RuleFor(x => x.Email).OptionalEmail();
        RuleFor(x => x.Phone).AtMost(30, "Phone number");
        RuleFor(x => x.Text).Required("Message").AtMost(1000, "Message");
        RuleFor(x => x.ClientId).Required("Message number").AtMost(64, "Message number");
    }
}

public sealed class SendChatMessageRequestValidator : AbstractValidator<SendChatMessageRequest>
{
    public SendChatMessageRequestValidator()
    {
        RuleFor(x => x.Text).Required("Message").AtMost(1000, "Message");
        RuleFor(x => x.ClientId).Required("Message number").AtMost(64, "Message number");
    }
}
