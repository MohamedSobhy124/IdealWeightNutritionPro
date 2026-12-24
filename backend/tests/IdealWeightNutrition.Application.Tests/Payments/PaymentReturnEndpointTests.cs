using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using FastEndpoints;
using IdealWeightNutrition.Api.Features.Payments;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Payments;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Utility;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Payments;

/// <summary>Runs the real endpoints over HTTP, because the 204 bug only shows in the full pipeline.</summary>
public sealed class PaymentReturnEndpointTests : IAsyncLifetime
{
    private const string Store = "https://store.test";
    private const string NotificationToken = "test-notification-token-0123456789";

    private readonly List<string> _calls = [];

    private readonly HttpClient _client = new(new HttpClientHandler { AllowAutoRedirect = false });
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        Type[] endpoints =
        [
            typeof(TamaraReturnEndpoint), typeof(TamaraServiceReturnEndpoint),
            typeof(TabbyReturnEndpoint), typeof(TabbyServiceReturnEndpoint),
            typeof(GeideaCallbackEndpoint), typeof(GeideaServiceCallbackEndpoint),
            typeof(ServicePaymentReturnEndpoint), typeof(TamaraWebhookEndpoint)
        ];

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication();
        builder.Services.AddSingleton(FakePayments.Create(_calls));
        builder.Services.AddSingleton(MsOptions.Create(new TamaraSettings { NotificationToken = NotificationToken }));
        builder.Services.AddSingleton(MsOptions.Create(new AppUrlOptions { FrontendBaseUrl = Store + "/" }));
        builder.Services.AddFastEndpoints(o =>
        {
            o.DisableAutoDiscovery = true;
            o.Assemblies = [typeof(TabbyReturnEndpoint).Assembly];
            o.Filter = endpoints.Contains;
        });

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.UseFastEndpoints(c => c.Endpoints.RoutePrefix = "api"); // as in Program.cs
        await _app.StartAsync();
        _client.BaseAddress = new Uri(_app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Theory]
    [InlineData("api/payments/tabby/return?orderId=7&payment_id=p1", "/order/confirmation/7")]
    [InlineData("api/payments/tamara/return?orderId=7&status=success", "/order/confirmation/7")]
    [InlineData("api/payments/tamara/return?orderId=7&status=failure", "/order/confirmation/7")]
    [InlineData("api/payments/tabby/service-return?purchaseId=9", "/services/confirmation/9")]
    [InlineData("api/payments/tamara/service-return?purchaseId=9&status=success", "/services/confirmation/9")]
    [InlineData("api/payments/tabby/return", "/checkout")]
    [InlineData("api/payments/tamara/return?orderId=abc", "/checkout")]
    [InlineData("api/payments/tabby/service-return", "/services")]
    [InlineData("api/payments/tamara/service-return", "/services")]
    [InlineData("customer/cart/TappyCallback?orderId=7&payment_id=p1", "/order/confirmation/7")]
    [InlineData("customer/cart/TamaraCallback?orderId=7&status=success", "/order/confirmation/7")]
    [InlineData("Customer/Cart/GeideaCallback?orderId=7", "/order/confirmation/7")]
    [InlineData("Customer/Cart/GeideaCallback", "/checkout")]
    [InlineData("customer/servicesubscription/paymentsuccess?purchaseId=9", "/services/confirmation/9")]
    [InlineData("customer/servicesubscription/paymentsuccess", "/services")]
    public async Task Customer_is_redirected_to_the_store(string address, string expected)
    {
        var response = await _client.GetAsync(address);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(Store + expected, response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("tabby")]
    [InlineData("tamara")]
    public async Task An_order_number_alone_never_yields_a_token(string gateway)
    {
        var response = await _client.GetAsync($"api/payments/{gateway}/return?orderId=7&status=success");

        Assert.DoesNotContain("token", response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("tabby")]
    [InlineData("tamara")]
    public async Task The_token_from_the_payment_start_is_passed_on(string gateway)
    {
        var response = await _client.GetAsync($"api/payments/{gateway}/return?orderId=7&status=success&token=a%2Bb%2F%3D");

        Assert.Equal($"{Store}/order/confirmation/7?token=a%2Bb%2F%3D", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Customer_still_reaches_the_store_when_the_check_fails()
    {
        var response = await _client.GetAsync($"api/payments/tabby/return?orderId={FakePayments.FailingOrderId}");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"{Store}/order/confirmation/{FakePayments.FailingOrderId}", response.Headers.Location!.OriginalString);
    }

    /// <summary>These are registered in the gateways' portals. Changing one here breaks live payments.</summary>
    [Fact]
    public void Gateway_addresses_are_the_ones_the_old_shop_used()
    {
        Assert.Equal("/Customer/Cart/GeideaCallback", GatewayPaths.GeideaCallback);
        Assert.Equal("/customer/cart/TappyCallback", GatewayPaths.TabbyReturn);
        Assert.Equal("/customer/cart/TamaraCallback", GatewayPaths.TamaraReturn);
        Assert.Equal("/customer/cart/TamaraWebhook", GatewayPaths.TamaraWebhook);
        Assert.Equal("/customer/cart/TamaraNotification", GatewayPaths.TamaraNotification);
        Assert.Equal("/customer/servicesubscription/paymentsuccess", GatewayPaths.ServiceReturn);
    }

    [Theory]
    [InlineData("api/payments/geidea/callback?orderId=7", "HandleGeideaCallbackAsync 7")]
    [InlineData("Customer/Cart/GeideaCallback?orderId=7", "HandleGeideaCallbackAsync 7")]
    [InlineData("customer/cart/geideacallback?merchantReferenceId=7", "HandleGeideaCallbackAsync 7")]
    [InlineData("api/payments/geidea/service-callback?purchaseId=9", "HandleServiceGeideaCallbackAsync 9")]
    [InlineData("customer/servicesubscription/paymentsuccess?purchaseId=9", "HandleServiceGeideaCallbackAsync 9")]
    public async Task Geidea_callback_checks_the_payment(string address, string expectedCall)
    {
        var response = await _client.PostAsync(address, new StringContent("{}", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"success\"", await response.Content.ReadAsStringAsync());
        Assert.Equal([expectedCall], _calls);
    }

    [Fact]
    public async Task Geidea_callback_accepts_the_order_number_from_a_posted_form()
    {
        await _client.PostAsync(
            GatewayPaths.GeideaCallback,
            new FormUrlEncodedContent(new Dictionary<string, string> { ["merchantReferenceId"] = "7" }));

        Assert.Equal(["HandleGeideaCallbackAsync 7"], _calls);
    }

    [Theory]
    [InlineData("api/payments/tamara/webhook")]
    [InlineData("customer/cart/TamaraWebhook")]
    [InlineData("customer/cart/TamaraNotification")]
    public async Task Tamara_webhook_needs_a_token_signed_for_this_shop(string address)
    {
        var body = """{"order_id":"tm-1"}""";

        var forged = await _client.PostAsync(address + "?tamaraToken=abc", new StringContent(body));
        Assert.Equal(HttpStatusCode.Unauthorized, forged.StatusCode);
        Assert.Empty(_calls);

        var signed = await _client.PostAsync($"{address}?tamaraToken={SignedToken()}", new StringContent(body));
        Assert.True(signed.IsSuccessStatusCode, signed.StatusCode.ToString());
        Assert.Equal(["HandleTamaraWebhookAsync TamaraNotificationPayload"], _calls);
    }

    [Theory]
    [InlineData(GatewayPaths.TabbyReturn, null, "https://api.test/customer/cart/TappyCallback?orderId=7")]
    [InlineData(GatewayPaths.TamaraReturn, "success", "https://api.test/customer/cart/TamaraCallback?orderId=7&status=success")]
    [InlineData(GatewayPaths.GeideaCallback, null, "https://api.test/Customer/Cart/GeideaCallback?orderId=7")]
    public void Return_address_carries_a_valid_token_for_guests_only(string path, string? status, string expected)
    {
        var tokens = new OrderAccessTokenService(new EphemeralDataProtectionProvider());
        var payments = new PaymentService(
            null!, null!, null!, null!, null!,
            MsOptions.Create(new GeideaSettings()),
            MsOptions.Create(new TamaraSettings()),
            MsOptions.Create(new TappySettings()),
            MsOptions.Create(new AppUrlOptions()),
            MsOptions.Create(new PaymentVerificationOptions()),
            null!, null!, tokens, null!);

        var guest = payments.BuildOrderReturnUrl("https://api.test", path, new OrderHeader { Id = 7, Email = "guest@example.com" }, status);
        var account = payments.BuildOrderReturnUrl("https://api.test", path, new OrderHeader { Id = 7, Email = "a@example.com", ApplicationUserId = "u1" }, status);

        Assert.Equal(expected, account);
        Assert.StartsWith(expected + "&token=", guest);
        Assert.True(tokens.IsValid(7, null, "guest@example.com", Uri.UnescapeDataString(guest.Split("&token=")[1])));
    }

    /// <summary>An HS256 JWT signed with the notification token, as Tamara sends it.</summary>
    private static string SignedToken()
    {
        var unsigned = $"{Base64Url("""{"alg":"HS256","typ":"JWT"}"""u8)}.{Base64Url("""{"iss":"Tamara"}"""u8)}";
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(NotificationToken), Encoding.ASCII.GetBytes(unsigned));
        return $"{unsigned}.{Base64Url(signature)}";
    }

    private static string Base64Url(ReadOnlySpan<byte> value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Completes every call, except for one order whose check throws.</summary>
    public class FakePayments : DispatchProxy
    {
        public const int FailingOrderId = 500;

        private List<string> _calls = [];

        public static IPaymentService Create(List<string> calls)
        {
            var proxy = DispatchProxy.Create<IPaymentService, FakePayments>();
            ((FakePayments)proxy)._calls = calls;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            _calls.Add($"{method!.Name} {(args![0] is int id ? id : args[0]!.GetType().Name)}");
            if (args is [FailingOrderId, ..])
                throw new InvalidOperationException("Order not found.");

            var result = method.ReturnType;
            return result == typeof(Task)
                ? Task.CompletedTask
                : typeof(Task).GetMethod(nameof(Task.FromResult))!
                    .MakeGenericMethod(result.GetGenericArguments()[0])
                    .Invoke(null, [null]);
        }
    }
}
