using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FastEndpoints;
using IdealWeightNutrition.Api.Authorization;
using IdealWeightNutrition.Api.Features.Admin;
using IdealWeightNutrition.Api.Features.Payments;
using IdealWeightNutrition.Api.Http;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Features.Checkout.Validators;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Auth;
using IdealWeightNutrition.Infrastructure.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Security;

/// <summary>Runs the real endpoints over HTTP: SEC-02, SEC-06, SEC-07, SEC-17 and SEC-18.</summary>
public sealed class ApiSecurityTests : IAsyncLifetime
{
    /// <summary>
    /// What an Employee may do. Everything else under admin/ needs an administrator, so a new endpoint
    /// that opens something to employees has to be added here on purpose.
    /// </summary>
    private static readonly string[] EmployeeEndpoints =
    [
        "GET admin/chats",
        "GET admin/chats/unread",
        "GET admin/chats/{chatId:int}",
        "POST admin/chats/{chatId:int}/close",
        "POST admin/chats/{chatId:int}/messages",
        "POST admin/chats/{chatId:int}/read",
        "POST admin/chats/{chatId:int}/reopen",
        "GET admin/dashboard",
        "GET admin/orders",
        "GET admin/orders/statistics",
        "GET admin/orders/{orderId}",
        "GET admin/orders/{orderId}/audit-log",
        "POST admin/orders/{orderId}/cancel",
        "POST admin/orders/{orderId}/collect-cash",
        "POST admin/orders/{orderId}/deliver",
        "PUT admin/orders/{orderId}/details",
        "GET admin/orders/{orderId}/invoice",
        "PUT admin/orders/{orderId}/line-item",
        "POST admin/orders/{orderId}/recheck-payment",
        "POST admin/orders/{orderId}/ship",
        "POST admin/orders/{orderId}/start-processing",
        "GET admin/returns",
        "GET admin/returns/{returnId}",
        "POST admin/returns/{returnId}/approve",
        "POST admin/returns/{returnId}/cancel",
        "POST admin/returns/{returnId}/receive",
        "POST admin/returns/{returnId}/reject",
        "GET admin/reviews",
        "POST admin/reviews/{reviewId}/toggle-approval",
        "GET admin/stock-notifications",
        "POST admin/stock-notifications/{id}/deactivate"
    ];

    private readonly HttpClient _client = new();
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication();
        builder.Services.AddApiAuthorization();
        builder.Services.AddApiRateLimiting();
        builder.Services.AddDistributedMemoryCache();
        foreach (var service in typeof(ICheckoutService).Assembly.GetExportedTypes()
                     .Where(t => t is { IsInterface: true, IsGenericType: false } && t.Namespace == typeof(ICheckoutService).Namespace))
        {
            builder.Services.AddSingleton(
                service, typeof(NoOp<>).MakeGenericType(service).GetMethod(nameof(NoOp<ICheckoutService>.Create))!.Invoke(null, null)!);
        }

        builder.Services.AddSingleton(MsOptions.Create(new AppUrlOptions { FrontendBaseUrl = "https://store.test" }));
        builder.Services.AddApiEndpoints();

        _app = builder.Build();
        _app.UseApiExceptionHandler();
        _app.UseRateLimiter();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapExternalAuthEndpoints();
        _app.MapGet("/fails", () => new[] { "a" }.Single(letter => letter == "b"));
        _app.MapGet("/refuses", string () => throw new InvalidOperationException("This order was already sent."));
        _app.UseApiEndpoints();
        await _app.StartAsync();
        _client.BaseAddress = new Uri(_app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Employees_reach_only_the_listed_staff_endpoints()
    {
        var provider = _app.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var authorization = _app.Services.GetRequiredService<IAuthorizationService>();
        var employee = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new(System.Security.Claims.ClaimTypes.Role, "Employee")], "test"));
        var customer = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new(System.Security.Claims.ClaimTypes.Role, "Customer")], "test"));

        var endpoints = ((IEndpointRouteBuilder)_app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.TrimStart('/').StartsWith("api/admin/", StringComparison.Ordinal)).ToList();
        Assert.True(endpoints.Count > 100, $"Only {endpoints.Count} staff endpoints found.");

        var open = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var name = $"{endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single()} {endpoint.RoutePattern.RawText!.TrimStart('/')["api/".Length..]}";
            Assert.Null(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
            var policy = await AuthorizationPolicy.CombineAsync(provider, endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>());
            Assert.False((await authorization.AuthorizeAsync(customer, null, policy!)).Succeeded, name);
            if ((await authorization.AuthorizeAsync(employee, null, policy!)).Succeeded)
                open.Add(name);
        }

        Assert.Equal(EmployeeEndpoints.Order(StringComparer.Ordinal), open.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_unexpected_error_gives_a_reference_and_no_details()
    {
        var response = await _client.GetAsync("/fails");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("Sequence", body);
        var error = await ErrorAsync(response);
        Assert.Matches("^[0-9A-F]{8}$", error.Reference);
        Assert.Equal(ApiExceptionHandler.GeneralMessage, error.Message);
    }

    [Fact]
    public async Task The_payment_state_is_refused_without_proof()
    {
        // The stand-in service answers "nothing to show", as the real one does without proof.
        var response = await _client.PostAsJsonAsync("/api/checkout/orders/7/complete-payment", new { });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_google_code_works_once_and_only_with_the_secret_of_the_same_browser()
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var stolen = await WaitingCodeAsync(verifier);
        Assert.Equal(HttpStatusCode.BadRequest, (await ExchangeAsync(stolen, null)).StatusCode);
        // A wrong try uses the code up.
        Assert.Equal(HttpStatusCode.BadRequest, (await ExchangeAsync(stolen, verifier)).StatusCode);

        var own = await WaitingCodeAsync(verifier);
        Assert.Equal(HttpStatusCode.OK, (await ExchangeAsync(own, verifier)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ExchangeAsync(own, verifier)).StatusCode);
    }

    [Fact]
    public async Task Too_many_tries_are_answered_with_a_sentence_and_a_waiting_time()
    {
        HttpResponseMessage last = null!;
        for (var i = 0; i <= RateLimitingExtensions.PerMinute[RateLimitPolicies.Auth]; i++)
            last = await ExchangeAsync("x", "y");

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        Assert.NotNull(last.Headers.RetryAfter);
        var error = await ErrorAsync(last);
        Assert.Equal(RateLimitingExtensions.TooManyRequests, error.Message);
        Assert.InRange(error.RetryAfterSeconds!.Value, 1, 60);
    }

    /// <summary>A check that no endpoint uses would look like protection and do nothing.</summary>
    [Fact]
    public void Every_request_check_runs()
    {
        var used = ((IEndpointRouteBuilder)_app).DataSources.SelectMany(s => s.Endpoints)
            .Select(e => e.Metadata.GetMetadata<EndpointDefinition>()?.ValidatorType).OfType<Type>().ToHashSet();
        var written = typeof(CreateOrderRequestValidator).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && t.IsAssignableTo(typeof(FluentValidation.IValidator))).ToHashSet();

        Assert.True(written.Count > 30, $"Only {written.Count} checks found.");
        Assert.Equal(written.OrderBy(t => t.Name), used.OrderBy(t => t.Name));
    }

    [Theory]
    [InlineData("""{"name":" ","email":"a@b.test","phoneNumber":"05","streetAddress":"S","cityId":1,"paymentMethod":"COD"}""", "name", "Name is required.")]
    [InlineData("""{"name":"N","email":"a@b.test","phoneNumber":"05","streetAddress":"S","cityId":"x","paymentMethod":"COD"}""", "cityId", "Check the value of 'cityId'.")]
    [InlineData("""{"name":"N"}""", "generalErrors", ApiEndpoints.Unreadable)]
    [InlineData("{", "generalErrors", ApiEndpoints.Unreadable)]
    [InlineData("", "generalErrors", ApiEndpoints.Unreadable)]
    public async Task A_wrong_order_is_refused_with_a_sentence_for_the_field(string json, string field, string sentence)
    {
        var response = await _client.PostAsync("/api/checkout", new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await ErrorAsync(response);
        Assert.Equal(sentence, error.Message);
        Assert.Equal([sentence], error.Errors[field]);
        Assert.DoesNotContain("IdealWeight", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/refuses", "This order was already sent.")]
    [InlineData("/api/checkout/cities/x/remote-areas", "Invalid city.")]
    [InlineData("/api/products?page=x", "Check the value of 'page'.")]
    public async Task Every_error_has_the_same_shape(string path, string sentence)
    {
        var response = await _client.GetAsync(path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await ErrorAsync(response);
        Assert.Equal((400, sentence), (error.StatusCode, error.Message));
        Assert.Equal(sentence, Assert.Single(error.Errors).Value.Single());
    }

    private static async Task<ApiError> ErrorAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ApiError>())!;

    private Task<HttpResponseMessage> ExchangeAsync(string code, string? verifier) =>
        _client.PostAsJsonAsync("/api/auth/external/exchange", new { code, verifier });

    /// <summary>What the callback stores after Google confirmed the customer.</summary>
    private async Task<string> WaitingCodeAsync(string verifier)
    {
        var code = Guid.NewGuid().ToString("N");
        var waiting = new ExternalAuthEndpointExtensions.WaitingSignIn(
            WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))), new AuthTokenResponse { AccessToken = "a", RefreshToken = "r", ExpiresAt = DateTime.UtcNow, UserId = "u" });
        await _app.Services.GetRequiredService<IDistributedCache>()
            .SetStringAsync(ExternalAuthEndpointExtensions.LoginCodeKey(code), JsonSerializer.Serialize(waiting));
        return code;
    }
}
