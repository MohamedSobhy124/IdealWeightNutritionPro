using FluentValidation;
using IdealWeightNutrition.Application.Validation;
using IdealWeightNutrition.Contracts.Auth;

namespace IdealWeightNutrition.Application.Features.Auth.Validators;

// How long a new password must be and what it must contain is Identity's rule (Infrastructure/DependencyInjection.cs).
// Sign-in must not repeat it: accounts from the old shop can have a shorter password.

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).Required("Email");
        RuleFor(x => x.Password).Required("Password");
    }
}

public sealed class SendRegistrationOtpRequestValidator : AbstractValidator<SendRegistrationOtpRequest>
{
    public SendRegistrationOtpRequestValidator() => RuleFor(x => x.Email).Email();
}

public sealed class VerifyOtpRequestValidator : AbstractValidator<VerifyOtpRequest>
{
    public VerifyOtpRequestValidator()
    {
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.Otp).Required("Verification code");
    }
}

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.Password).Required("Password");
        RuleFor(x => x.FullName).Required("Name").AtMost(200, "Name");
        RuleFor(x => x.Phone).AtMost(50, "Phone number");
    }
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator() => RuleFor(x => x.Email).Email();
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email).Email();
        RuleFor(x => x.Token).NotEmpty().WithMessage("This link is not complete. Open it from the email again.");
        RuleFor(x => x.Password).Required("New password");
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).Required("Current password");
        RuleFor(x => x.NewPassword).Required("New password");
    }
}
