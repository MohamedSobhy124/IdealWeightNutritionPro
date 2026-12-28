using System.Text.RegularExpressions;
using FluentValidation;
using IdealWeightNutrition.Application.Features.Admin.Validators;
using IdealWeightNutrition.Application.Features.Auth.Validators;
using IdealWeightNutrition.Application.Features.Checkout.Validators;
using IdealWeightNutrition.Application.Features.Customers.Validators;
using IdealWeightNutrition.Application.Validation;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Auth;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Contracts.Newsletter;
using IdealWeightNutrition.Contracts.Returns;
using IdealWeightNutrition.Contracts.Reviews;

namespace IdealWeightNutrition.Application.Tests.Security;

/// <summary>QLT-01: what the request checks refuse, and what they must let through.</summary>
public sealed class RequestCheckTests
{
    [Theory]
    [InlineData("a@b.test", true)]
    [InlineData(" First.Last+tag@mail.example.ae ", true)]
    [InlineData("a@b", false)]
    [InlineData("a.b@c", false)]
    [InlineData("a b@c.test", false)]
    [InlineData("a@b.test, c@d.test", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void An_email_is_one_address(string? email, bool valid) => Assert.Equal(valid, EmailText.IsValid(email));

    [Fact]
    public void An_email_longer_than_mail_servers_accept_is_refused() =>
        Assert.False(EmailText.IsValid(new string('a', 250) + "@b.test"));

    [Theory]
    [InlineData(null, "")]
    [InlineData("0123456789abcdef-", "")]
    [InlineData("short", "Invalid checkout key.")]
    [InlineData("0123456789abcdef'", "Invalid checkout key.")]
    public void The_checkout_key_is_optional_but_has_one_form(string? key, string refused) =>
        Assert.Equal(refused, Refused(new CreateOrderRequestValidator().Validate(Order(key: key))));

    [Fact]
    public void An_order_needs_a_name_an_email_a_phone_an_address_a_city_and_a_payment_method()
    {
        var empty = new CreateOrderRequest { Name = "", Email = " ", PhoneNumber = "", StreetAddress = "", CityId = 0, PaymentMethod = "" };

        Assert.Equal(
            "Name is required.|Email is required.|Phone number is required.|Street address is required.|City is required.|Payment method is required.",
            Refused(new CreateOrderRequestValidator().Validate(empty)));
        Assert.Equal(
            "Name must be 200 characters or less.|Street address must be 500 characters or less.",
            Refused(new CreateOrderRequestValidator().Validate(Order(name: new string('n', 201), street: new string('s', 501)))));
    }

    /// <summary>The old shop accepted passwords of six characters. Those customers must still get in.</summary>
    [Fact]
    public void Signing_in_does_not_ask_for_a_long_password() =>
        Assert.True(new LoginRequestValidator().Validate(new LoginRequest { Email = "a@b.test", Password = "abc123" }).IsValid);

    /// <summary>Signed-in customers leave it out: their own address is used.</summary>
    [Fact]
    public void The_newsletter_form_may_leave_the_email_out()
    {
        Assert.True(new NewsletterSubscribeRequestValidator().Validate(new NewsletterSubscribeRequest()).IsValid);
        Assert.False(new NewsletterSubscribeRequestValidator().Validate(new NewsletterSubscribeRequest { Email = "x" }).IsValid);
    }

    [Fact]
    public void Longer_texts_than_the_database_holds_are_refused()
    {
        Assert.Equal("Review must be 1000 characters or less.", Refused(new SubmitProductReviewRequestValidator()
            .Validate(new SubmitProductReviewRequest { Rating = 5, Comment = new string('r', 1001) })));
        Assert.Equal("Arabic title must be 500 characters or less.", Refused(new CreateAdminProductRequestValidator()
            .Validate(new CreateAdminProductRequest { Title = "T", TitleAr = new string('t', 501), CategoryId = 1 })));
        Assert.Equal("Item reason must be 500 characters or less.", Refused(new CreateReturnRequestValidator().Validate(new CreateReturnRequest
        {
            OrderId = 1, Reason = "Damaged",
            Items = [new CreateReturnItemRequest { OrderDetailId = 1, Quantity = 1, ItemReason = new string('i', 501) }]
        })));
    }

    [Theory]
    [InlineData(1_000_000, "")]
    [InlineData(1_000_000.01, "Price must be 1,000,000 or less.")]
    public void An_amount_has_a_limit(decimal price, string refused) =>
        Assert.Equal(refused, Refused(new UpsertAdminServiceRequestValidator()
            .Validate(new UpsertAdminServiceRequest { Title = "T", Price = price, ServiceType = "Online", IsActive = true })));

    /// <summary>The API answers in English and the shop translates, so a new check needs its Arabic there.</summary>
    [Fact]
    public void Every_sentence_of_the_checks_has_an_arabic_translation()
    {
        using var reader = new StreamReader(typeof(RequestCheckTests).Assembly.GetManifestResourceStream("api-messages.ts")!);
        var translations = reader.ReadToEnd();
        var sentences = typeof(LoginRequestValidator).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(IValidator)))
            .SelectMany(t => ((IValidator)Activator.CreateInstance(t)!).CreateDescriptor().Rules)
            .SelectMany(rule => rule.Components).Select(c => c.GetUnformattedErrorMessage())
            .Where(sentence => sentence.EndsWith('.') && !sentence.Contains('{')).Distinct().ToList();

        Assert.True(sentences.Count > 60, $"Only {sentences.Count} sentences found.");
        Assert.All(sentences, sentence =>
        {
            var key = Regex.Match(sentence, "^(.+) must be [0-9,]+ (characters )?or less") is { Success: true } limit ? limit.Groups[1].Value : sentence;
            Assert.Matches($"(?m)^  '?{Regex.Escape(key)}'?:", translations);
        });
    }

    private static CreateOrderRequest Order(string name = "N", string street = "S", string? key = null) => new()
    {
        Name = name, Email = "a@b.test", PhoneNumber = "0500000000", StreetAddress = street, CityId = 1, PaymentMethod = "COD", CheckoutKey = key
    };

    private static string Refused(FluentValidation.Results.ValidationResult result) =>
        string.Join('|', result.Errors.Select(e => e.ErrorMessage));
}
