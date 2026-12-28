using FluentValidation;

namespace IdealWeightNutrition.Application.Validation;

/// <summary>
/// The rules the request checks share. People read these sentences; the Arabic for them is in
/// frontend/src/app/core/i18n/api-messages.ts.
/// </summary>
internal static class InputRules
{
    /// <summary>Far above any price or stock of the shop, and far below what the database columns hold.</summary>
    private const int Largest = 1_000_000;

    private const string TooLarge = "{0} must be 1,000,000 or less.";

    public static IRuleBuilderOptions<T, string?> Required<T>(this IRuleBuilder<T, string?> rule, string name) =>
        rule.NotEmpty().WithMessage($"{name} is required.");

    public static IRuleBuilderOptions<T, string?> AtMost<T>(this IRuleBuilder<T, string?> rule, int length, string name) =>
        rule.MaximumLength(length).WithMessage($"{name} must be {length} characters or less.");

    public static IRuleBuilderOptions<T, string?> Email<T>(this IRuleBuilderInitial<T, string?> rule) =>
        rule.Cascade(CascadeMode.Stop)
            .Required("Email")
            .Must(EmailText.IsValid).WithMessage("Please enter a valid email address.");

    /// <summary>Someone signed in may leave the address out: the one of the account is used.</summary>
    public static IRuleBuilderOptions<T, string?> OptionalEmail<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(email => string.IsNullOrWhiteSpace(email) || EmailText.IsValid(email))
            .WithMessage("Please enter a valid email address.");

    public static IRuleBuilderOptions<T, decimal> Amount<T>(this IRuleBuilder<T, decimal> rule, string name) =>
        rule.LessThanOrEqualTo(Largest).WithMessage(string.Format(TooLarge, name));

    public static IRuleBuilderOptions<T, decimal?> Amount<T>(this IRuleBuilder<T, decimal?> rule, string name) =>
        rule.LessThanOrEqualTo(Largest).WithMessage(string.Format(TooLarge, name));

    public static IRuleBuilderOptions<T, int> Units<T>(this IRuleBuilder<T, int> rule, string name) =>
        rule.LessThanOrEqualTo(Largest).WithMessage(string.Format(TooLarge, name));

    public static IRuleBuilderOptions<T, int?> Units<T>(this IRuleBuilder<T, int?> rule, string name) =>
        rule.LessThanOrEqualTo(Largest).WithMessage(string.Format(TooLarge, name));
}
