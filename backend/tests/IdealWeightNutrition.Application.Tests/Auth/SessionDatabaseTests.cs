using System.Text;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Auth;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Time;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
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

    [Fact]
    public async Task Resetting_the_password_ends_every_session()
    {
        var token = await LoginAsync();
        var reset = await AsUserManager(async users =>
            await users.GeneratePasswordResetTokenAsync((await users.FindByEmailAsync(_email))!));

        var result = await UseAuthAsync(auth => auth.ResetPasswordAsync(new ResetPasswordRequest
        {
            Email = _email,
            Token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(reset)),
            Password = NewPassword
        }));

        Assert.True(result.Succeeded, result.Error);
        Assert.Null(await RenewAsync(token));
        Assert.Equal(0, await ActiveSessionsAsync());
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
            _clock,
            NullLogger<AuthService>.Instance));
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now { get; set; } = UaeDateTime.Now;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
