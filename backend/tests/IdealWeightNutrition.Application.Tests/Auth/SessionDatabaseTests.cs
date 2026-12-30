using System.Text;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Auth;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Engagement;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Time;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Infrastructure.Services.Hosted;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Auth;

[Trait("Category", "Database")]
public sealed class SessionDatabaseTests : IClassFixture<LocalDbFixture>, IAsyncLifetime
{
    private const string Password = "Test-Passw0rd1";
    private const string NewPassword = "Test-Passw0rd2";

    private readonly ServiceProvider _services;
    private readonly Clock _clock = new();
    private readonly PasswordResetQueue _resets = new();
    private readonly IEmailService _mail = NoOp<IEmailService>.Create();
    private readonly string _email = $"{Guid.NewGuid():N}@example.com";

    public SessionDatabaseTests(LocalDbFixture fixture)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(fixture.ConnectionString));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();
        services.AddOptions<AppUrlOptions>();
        services.AddSingleton(_mail);
        services.AddScoped<PasswordResetSender>();
        _services = services.BuildServiceProvider();
    }

    public Task InitializeAsync() => AsUserManager(async users =>
    {
        var user = new ApplicationUser { UserName = _email, Email = _email, Name = "Test" };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        return true;
    });

    public async Task DisposeAsync() => await _services.DisposeAsync();

    [Fact]
    public async Task Renewal_replaces_the_token()
    {
        var first = await LoginAsync();
        var second = await RenewAsync(first);

        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.NotNull(await RenewAsync(second));
    }

    [Fact]
    public async Task A_lost_reply_can_be_retried_and_leaves_one_working_token()
    {
        var first = await LoginAsync();
        var lost = await RenewAsync(first);

        _clock.Now += AuthService.ReuseGrace - TimeSpan.FromSeconds(5);
        var retried = await RenewAsync(first);

        Assert.NotNull(retried);
        Assert.Equal(1, await ActiveSessionsAsync());
        Assert.NotEqual(lost, retried);
        Assert.NotNull(await RenewAsync(retried));
    }

    [Fact]
    public async Task Using_a_replaced_token_later_ends_that_session_only()
    {
        var otherDevice = await LoginAsync();
        var copied = await LoginAsync();
        var current = await RenewAsync(await RenewAsync(copied));

        _clock.Now += AuthService.ReuseGrace + TimeSpan.FromSeconds(5);

        Assert.Null(await RenewAsync(copied));
        Assert.Null(await RenewAsync(current));
        Assert.NotNull(await RenewAsync(otherDevice));
    }

    [Fact]
    public async Task Parallel_renewals_never_leave_two_working_tokens()
    {
        for (var round = 1; round <= 10; round++)
        {
            var first = await LoginAsync();
            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => RenewAsync(first))));
            Assert.Equal(round, await ActiveSessionsAsync());
        }
    }

    [Fact]
    public async Task An_expired_token_is_refused()
    {
        var token = await LoginAsync();
        _clock.Now += TimeSpan.FromDays(8);

        Assert.Null(await RenewAsync(token));
    }

    [Fact]
    public async Task Logout_ends_the_session_even_when_it_was_just_renewed()
    {
        var token = await LoginAsync();
        var renewed = await RenewAsync(token);

        await UseAuthAsync(async auth => { await auth.RevokeRefreshTokenAsync(token!); return true; });

        Assert.Null(await RenewAsync(token));
        Assert.Null(await RenewAsync(renewed));
    }

    [Fact]
    public async Task Changing_the_password_keeps_only_the_current_session()
    {
        var current = await LoginAsync();
        var other = await LoginAsync();
        var userId = await AsUserManager(async users => (await users.FindByEmailAsync(_email))!.Id);

        var result = await UseAuthAsync(auth => auth.ChangePasswordAsync(userId, new ChangePasswordRequest
        {
            CurrentPassword = Password,
            NewPassword = NewPassword,
            RefreshToken = current
        }));

        Assert.True(result.Succeeded, result.Error);
        Assert.Null(await RenewAsync(other));
        Assert.NotNull(await RenewAsync(current));
    }

    // ---- SEC-25

    [Fact]
    public async Task The_password_email_is_sent_after_the_answer_and_its_link_works()
    {
        var unknown = $"{Guid.NewGuid():N}@example.com";
        var answers = new List<string>();
        foreach (var email in new[] { unknown, $" {_email.ToUpperInvariant()} " })
            answers.Add((await UseAuthAsync(auth => auth.RequestPasswordResetAsync(email))).Value!.Message);

        Assert.Single(answers.Distinct());
        Assert.Empty(NoOp<IEmailService>.Calls(_mail));

        using var sender = new PasswordResetBackgroundService(_resets, _services, NullLogger<PasswordResetBackgroundService>.Instance);
        await sender.StartAsync(CancellationToken.None);
        for (var i = 0; i < 100 && NoOp<IEmailService>.Calls(_mail).Count == 0; i++)
            await Task.Delay(50);
        await sender.StopAsync(CancellationToken.None);

        // The unknown address came first, so it was handled too: only the account got an email.
        var sent = Assert.Single(NoOp<IEmailService>.Calls(_mail)).Args;
        Assert.Equal(_email, sent[0]);
        var result = await UseAuthAsync(auth => auth.ResetPasswordAsync(new ResetPasswordRequest
        {
            Email = _email,
            Token = ((string)sent[2]!).Split("&token=")[1].Split('"')[0],
            Password = NewPassword
        }));
        Assert.True(result.Succeeded, result.Error);
    }

    [Fact]
    public async Task Resetting_the_password_ends_every_session()
    {
        var token = await LoginAsync();

        await ResetPasswordAsync();

        Assert.Null(await RenewAsync(token));
        Assert.Equal(0, await ActiveSessionsAsync());
    }

    /// <summary>CUS-60. "You can sign in now" was not true while wrong tries still paused the account.</summary>
    [Fact]
    public async Task Resetting_the_password_ends_the_pause_after_wrong_tries()
    {
        for (var i = 0; i < 5; i++)
            await TryLoginAsync(_email, "Wrong-Passw0rd");
        Assert.False((await TryLoginAsync(_email, Password)).Succeeded);

        await ResetPasswordAsync();

        Assert.True((await TryLoginAsync(_email, NewPassword)).Succeeded);
    }

    [Fact]
    public async Task Resetting_the_password_does_not_open_a_deactivated_account()
    {
        await AsUserManager(async users =>
        {
            var user = (await users.FindByEmailAsync(_email))!;
            await users.SetLockoutEnabledAsync(user, true);
            return await users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        });

        await ResetPasswordAsync();

        Assert.Equal(423, (await TryLoginAsync(_email, NewPassword)).StatusCode);
    }

    private async Task ResetPasswordAsync()
    {
        var reset = await AsUserManager(async users =>
            await users.GeneratePasswordResetTokenAsync((await users.FindByEmailAsync(_email))!));
        var result = await UseAuthAsync(auth => auth.ResetPasswordAsync(new ResetPasswordRequest
        {
            Email = _email,
            Token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(reset)),
            Password = NewPassword
        }));
        Assert.True(result.Succeeded, result.Error);
    }

    private async Task<string?> LoginAsync()
    {
        var result = await UseAuthAsync(auth => auth.LoginAsync(new LoginRequest
        {
            Email = _email,
            Password = Password
        }));
        Assert.True(result.Succeeded, result.Error);
        return result.Value!.RefreshToken;
    }

    [Fact]
    public async Task Login_gives_one_answer_for_an_unknown_email_a_wrong_password_and_a_paused_account()
    {
        var unknown = await TryLoginAsync("nobody@example.com", Password);
        var wrong = await TryLoginAsync(_email, "Wrong-Passw0rd");
        for (var i = 0; i < 5; i++)
            await TryLoginAsync(_email, "Wrong-Passw0rd");
        var paused = await TryLoginAsync(_email, Password);

        foreach (var answer in new[] { unknown, wrong, paused })
            Assert.Equal((false, 401, AuthService.LoginRefused), (answer.Succeeded, answer.StatusCode, answer.Error));
        Assert.True(await AsUserManager(async users => await users.IsLockedOutAsync((await users.FindByEmailAsync(_email))!)));
    }

    [Fact]
    public async Task Only_the_right_password_tells_that_an_account_is_deactivated()
    {
        var forever = DateTimeOffset.MaxValue;
        await AsUserManager(async users =>
        {
            var user = (await users.FindByEmailAsync(_email))!;
            await users.SetLockoutEnabledAsync(user, true);
            return await users.SetLockoutEndDateAsync(user, forever);
        });

        for (var i = 0; i < 6; i++)
            Assert.Equal(AuthService.LoginRefused, (await TryLoginAsync(_email, "Wrong-Passw0rd")).Error);
        Assert.Equal(423, (await TryLoginAsync(_email, Password)).StatusCode);

        // Wrong tries must not replace the date that keeps the account closed.
        Assert.True(await AsUserManager(async users => AdminUserService.IsDeactivated((await users.FindByEmailAsync(_email))!)));
    }

    [Theory]
    [InlineData(null, 60)]
    [InlineData("Employee", 10)]
    [InlineData("Admin", 10)]
    public async Task Staff_rights_in_a_token_last_ten_minutes(string? role, int minutes)
    {
        if (role is not null)
        {
            await using (var scope = _services.CreateAsyncScope())
            {
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                if (!await roles.RoleExistsAsync(role))
                    await roles.CreateAsync(new IdentityRole(role));
            }

            await AsUserManager(async users => await users.AddToRoleAsync((await users.FindByEmailAsync(_email))!, role));
        }

        var expires = (await TryLoginAsync(_email, Password)).Value!.ExpiresAt;
        Assert.InRange((expires - DateTime.UtcNow).TotalMinutes, minutes - 1, minutes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_account_can_be_deleted_unless_it_has_orders(bool hasOrder)
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = (await db.Users.SingleAsync(u => u.Email == _email)).Id;
        var category = new Category { Name = "Test", NameAr = "Test", Description = "Test", DescriptionAr = "Test" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        var product = new Product { Title = "Test", TitleAr = "Test", Description = "Test", DescriptionAr = "Test", CategryId = category.Id };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        db.InAppNotifications.Add(new InAppNotification { UserId = userId, Title = "Test", Message = "Test", Type = "Order", Link = "/" });
        db.StockNotifications.Add(new StockNotification { ApplicationUserId = userId, Email = _email, ProductId = product.Id });
        db.ChatConversations.Add(new ChatConversation
        {
            UserId = userId, CustomerName = "Test", CreatedAt = DateTime.UtcNow, LastMessageAt = DateTime.UtcNow,
            Messages = [new ChatMessage { Text = "Hello there", ClientId = "1", SentAt = DateTime.UtcNow }]
        });
        if (hasOrder)
        {
            db.OrderHeaders.Add(new OrderHeader
            {
                ApplicationUserId = userId, Email = _email, Name = "Test", PhoneNumber = "0", StreetAddress = "Test",
                City = "Dubai", State = "Dubai", PostalCode = "00000", OrderStatus = "Cancelled", PaymentStatus = "Rejected"
            });
        }

        await db.SaveChangesAsync();

        var export = await UseAuthAsync(auth => auth.ExportPersonalDataAsync(userId));
        Assert.Contains("Hello there", System.Text.Json.JsonSerializer.Serialize(export.Value));

        var result = await UseAuthAsync(auth => auth.DeletePersonalDataAsync(userId));

        // The live database refuses to let go of an account with orders, alerts or notifications.
        Assert.Equal(!hasOrder, result.Succeeded);
        Assert.Equal(
            hasOrder ? "An account with orders or services cannot be deleted here. Please contact us." : "Account deleted.",
            result.Value?.Message ?? result.Error);
        Assert.Equal(hasOrder, await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId));
        Assert.Equal(hasOrder, await db.InAppNotifications.AnyAsync(n => n.UserId == userId));
        Assert.Equal(hasOrder, await db.StockNotifications.AnyAsync(n => n.ApplicationUserId == userId));
        Assert.Equal(hasOrder, await db.ChatConversations.AnyAsync(c => c.UserId == userId));
        Assert.Equal(hasOrder, await db.ChatMessages.AnyAsync(m => m.Text == "Hello there"
            && db.ChatConversations.Any(c => c.Id == m.ConversationId && c.UserId == userId)));
    }

    private Task<AuthResult<AuthTokenResponse>> TryLoginAsync(string email, string password) =>
        UseAuthAsync(auth => auth.LoginAsync(new LoginRequest { Email = email, Password = password }));

    /// <summary>The new refresh token, or null when the server refuses.</summary>
    private async Task<string?> RenewAsync(string? token)
    {
        var result = await UseAuthAsync(auth => auth.RefreshAsync(new RefreshTokenRequest { RefreshToken = token! }));
        Assert.True(result.Succeeded || result.StatusCode == 401);
        return result.Value?.RefreshToken;
    }

    private async Task<int> ActiveSessionsAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.RefreshTokens.CountAsync(t =>
            t.RevokedAt == null && db.Users.Any(u => u.Id == t.UserId && u.Email == _email));
    }

    private async Task<T> AsUserManager<T>(Func<UserManager<ApplicationUser>, Task<T>> use)
    {
        await using var scope = _services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
    }

    /// <summary>Each call gets its own scope, like a real request.</summary>
    private async Task<T> UseAuthAsync<T>(Func<AuthService, Task<T>> use)
    {
        await using var scope = _services.CreateAsyncScope();
        return await use(new AuthService(
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            MsOptions.Create(new JwtSettings { SigningKey = new string('k', 64) }),
            MsOptions.Create(new AppUrlOptions()),
            NoOp<IEmailService>.Create(),
            NoOp<IOtpService>.Create(),
            _resets,
            _clock,
            NullLogger<AuthService>.Instance));
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now { get; set; } = UaeDateTime.Now;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
