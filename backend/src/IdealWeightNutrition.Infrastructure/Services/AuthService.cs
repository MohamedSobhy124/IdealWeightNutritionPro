using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Auth;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class AuthService : IAuthService
{
    /// <summary>
    /// How long a refresh token that was just replaced may be presented again. It covers a reply that
    /// got lost on a bad connection; after this, a second use means the token was copied.
    /// </summary>
    internal static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    /// <summary>One answer for an unknown email, a wrong password and a paused account.</summary>
    internal const string LoginRefused =
        "The email or password is not correct. After several wrong tries, sign-in is paused for 15 minutes.";

    private static readonly ApplicationUser NoUser = new();
    private static readonly Lazy<string> NoUserPassword =
        new(() => new PasswordHasher<ApplicationUser>().HashPassword(NoUser, Guid.NewGuid().ToString()));

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly AppDbContext _db;
    private readonly JwtSettings _jwt;
    private readonly AppUrlOptions _urls;
    private readonly IEmailService _email;
    private readonly IOtpService _otp;
    private readonly PasswordResetQueue _passwordResets;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<ApplicationUser> userManager,
        AppDbContext db,
        IOptions<JwtSettings> jwt,
        IOptions<AppUrlOptions> urls,
        IEmailService email,
        IOtpService otp,
        PasswordResetQueue passwordResets,
        IDateTimeProvider clock,
        ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _db = db;
        _jwt = jwt.Value;
        _urls = urls.Value;
        _email = email;
        _otp = otp;
        _passwordResets = passwordResets;
        _clock = clock;
        _logger = logger;
    }
    public async Task<AuthResult<AuthTokenResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            // Costs the same time as a real check, so the wait does not tell that there is no account.
            _userManager.PasswordHasher.VerifyHashedPassword(NoUser, NoUserPassword.Value, request.Password);
            return AuthResult<AuthTokenResponse>.Fail(LoginRefused, 401);
        }

        var isDeactivated = AdminUserService.IsDeactivated(user);
        var isLockedOut = !isDeactivated && await _userManager.IsLockedOutAsync(user);
        var passwordMatches = await _userManager.CheckPasswordAsync(user, request.Password);

        // Only someone who knows the password learns anything about the account.
        if (isDeactivated && passwordMatches)
            return AuthResult<AuthTokenResponse>.Fail("Account is deactivated. Please contact support.", 423);

        if (isDeactivated || isLockedOut || !passwordMatches)
        {
            // Counting a wrong try could replace the end date that keeps an account deactivated.
            if (!isDeactivated && !isLockedOut)
                await _userManager.AccessFailedAsync(user);
            return AuthResult<AuthTokenResponse>.Fail(LoginRefused, 401);
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<AuthResult<AuthTokenResponse>> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (!await _otp.IsEmailVerifiedAsync(email, OtpPurpose.Registration, cancellationToken))
            return AuthResult<AuthTokenResponse>.Fail("Please verify your email address before registering.");

        var existing = await _userManager.FindByEmailAsync(email);
        if (existing is not null)
            return AuthResult<AuthTokenResponse>.Fail("Email is already registered.");

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            Name = request.FullName,
            PhoneNumber = request.Phone,
            EmailConfirmed = true
        };

        var create = await _userManager.CreateAsync(user, request.Password);
        if (!create.Succeeded)
        {
            var message = string.Join("; ", create.Errors.Select(e => e.Description));
            return AuthResult<AuthTokenResponse>.Fail(message);
        }

        await _userManager.AddToRoleAsync(user, Roles.Customer);
        // Single use: the verification can't back a second registration.
        await _otp.ConsumeVerificationAsync(email, OtpPurpose.Registration, cancellationToken);
        return await IssueTokensAsync(user, cancellationToken);
    }

    public async Task<AuthResult<MessageResponse>> SendRegistrationOtpAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email))
            return AuthResult<MessageResponse>.Fail("Email is required.");

        var normalized = email.Trim().ToLowerInvariant();
        if (!normalized.Contains('@'))
            return AuthResult<MessageResponse>.Fail("Enter a valid email address.");

        // Same response whether or not the email is registered, so this endpoint can't be used to find accounts.
        const string genericMessage = "If this email can be used to register, a verification code has been sent.";

        var existing = await _userManager.FindByEmailAsync(normalized);
        if (existing is not null)
        {
            await SendAlreadyRegisteredNoticeAsync(normalized, cancellationToken);
            return AuthResult<MessageResponse>.Ok(new MessageResponse { Message = genericMessage });
        }

        await OtpMailer.SendAsync(
            _otp,
            _email,
            _logger,
            normalized,
            OtpPurpose.Registration,
            "Verify your email — Ideal Weight Nutrition",
            otp => OtpMailer.CodeBody("Thank you for registering with Ideal Weight Nutrition.", otp),
            cancellationToken);

        return AuthResult<MessageResponse>.Ok(new MessageResponse { Message = genericMessage });
    }

    private async Task SendAlreadyRegisteredNoticeAsync(string normalizedEmail, CancellationToken cancellationToken)
    {
        // Apply the same cooldown/cap as a real code so the notice can't be used to flood an inbox
        // and the 429 behaviour is identical for registered and unregistered emails.
        var issued = await _otp.IssueOtpAsync(normalizedEmail, OtpPurpose.Registration, cancellationToken);
        await _otp.DiscardOtpAsync(normalizedEmail, OtpPurpose.Registration, cancellationToken);
        if (!issued.Succeeded)
        {
            throw new OtpSendException(
                issued.Message ?? "Please wait before requesting another code.",
                Microsoft.AspNetCore.Http.StatusCodes.Status429TooManyRequests,
                issued.RetryAfterSeconds);
        }

        var baseUrl = _urls.FrontendBaseUrl.TrimEnd('/');
        var body = $"""
            <p>Someone (hopefully you) tried to create an Ideal Weight Nutrition account with this email address.</p>
            <p>You already have an account. You can <a href="{baseUrl}/auth/login">sign in</a>
            or <a href="{baseUrl}/auth/forgot-password">reset your password</a> if you've forgotten it.</p>
            <p>If this wasn't you, you can ignore this email.</p>
            """;

        try
        {
            await _email.SendAsync(normalizedEmail, "You already have an account — Ideal Weight Nutrition", body, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to send already-registered notice to {Email}", LogMask.Email(normalizedEmail));
            throw new OtpSendException(
                "We couldn't send the verification code right now. Please try again shortly.",
                Microsoft.AspNetCore.Http.StatusCodes.Status503ServiceUnavailable);
        }
    }

    public async Task<AuthResult<MessageResponse>> VerifyRegistrationOtpAsync(
        string email,
        string otp,
        CancellationToken cancellationToken = default)
    {
        var result = await _otp.VerifyOtpAsync(email, otp, OtpPurpose.Registration, cancellationToken);
        if (!result.IsValid)
            return AuthResult<MessageResponse>.Fail(result.Message ?? "Invalid verification code.");

        return AuthResult<MessageResponse>.Ok(new MessageResponse
        {
            Message = result.Message ?? "Email verified successfully."
        });
    }

    public async Task<AuthResult<AuthTokenResponse>> RefreshAsync(
        RefreshTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        var hash = HashToken(request.RefreshToken);
        var stored = await _db.RefreshTokens
            .FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);

        if (stored is null || stored.ExpiresAt <= _clock.Now)
            return AuthResult<AuthTokenResponse>.Fail("Invalid refresh token.", 401);

        var user = await _userManager.FindByIdAsync(stored.UserId);
        if (user is null)
            return AuthResult<AuthTokenResponse>.Fail("Invalid refresh token.", 401);

        if (AdminUserService.IsDeactivated(user))
            return AuthResult<AuthTokenResponse>.Fail("Account is deactivated.", 401);

        var rotated = await TryRotateAsync(stored.Id, user, cancellationToken);
        if (rotated is not null)
            return rotated;

        // Already used or ended. Only a token that was replaced can say anything about its successors.
        await _db.Entry(stored).ReloadAsync(cancellationToken);
        if (stored.ReplacedByTokenHash is not null)
        {
            var latest = await FindLatestInChainAsync(stored, cancellationToken);
            if (_clock.Now - stored.RevokedAt <= ReuseGrace)
            {
                rotated = await TryRotateAsync(latest, user, cancellationToken);
                if (rotated is not null)
                    return rotated;
            }
            else if (await RevokeAsync(latest, cancellationToken))
            {
                _logger.LogWarning("A replaced refresh token of user {UserId} was used again. That session was ended.", user.Id);
            }
        }

        return AuthResult<AuthTokenResponse>.Fail("Invalid refresh token.", 401);
    }

    /// <summary>
    /// Swaps an active token for a new one, or returns null when it is no longer active. The database
    /// update decides who wins, so two requests with the same token cannot both get a session from it.
    /// Rows are always locked by primary key: any other route lets parallel renewals deadlock.
    /// </summary>
    private async Task<AuthResult<AuthTokenResponse>?> TryRotateAsync(
        Guid tokenId,
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        if (!await RevokeAsync(tokenId, cancellationToken))
            return null;

        var issued = await IssueTokensAsync(user, cancellationToken);
        if (!issued.Succeeded)
            return issued;

        var newHash = HashToken(issued.Value!.RefreshToken);
        await _db.RefreshTokens
            .Where(t => t.Id == tokenId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReplacedByTokenHash, newHash), cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return issued;
    }

    private async Task<bool> RevokeAsync(Guid tokenId, CancellationToken cancellationToken)
    {
        var now = _clock.Now;
        return await _db.RefreshTokens
            .Where(t => t.Id == tokenId && t.RevokedAt == null && t.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken) == 1;
    }

    /// <summary>The newest token that came out of <paramref name="token"/>, which may be the token itself.</summary>
    private async Task<Guid> FindLatestInChainAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        if (token.ReplacedByTokenHash is null)
            return token.Id;

        var successors = await _db.RefreshTokens.AsNoTracking()
            .Where(t => t.UserId == token.UserId && t.CreatedAt >= token.CreatedAt)
            .Select(t => new { t.Id, t.TokenHash, t.ReplacedByTokenHash })
            .ToDictionaryAsync(t => t.TokenHash, cancellationToken);

        var latest = token.Id;
        var nextHash = token.ReplacedByTokenHash;
        while (nextHash is not null && successors.Remove(nextHash, out var next))
        {
            latest = next.Id;
            nextHash = next.ReplacedByTokenHash;
        }

        return latest;
    }

    /// <summary>Signs the user out everywhere, except in the session that holds <paramref name="keepRefreshToken"/>.</summary>
    private Task RevokeSessionsAsync(string userId, string? keepRefreshToken, CancellationToken cancellationToken)
    {
        var now = _clock.Now;
        var keepHash = string.IsNullOrEmpty(keepRefreshToken) ? null : HashToken(keepRefreshToken);
        return _db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null && t.TokenHash != keepHash)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    public async Task<AuthResult<UserProfileResponse>> GetProfileAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return AuthResult<UserProfileResponse>.Fail("User not found.", 404);

        var roles = await _userManager.GetRolesAsync(user);
        return AuthResult<UserProfileResponse>.Ok(new UserProfileResponse
        {
            Id = user.Id,
            Email = user.Email ?? string.Empty,
            FullName = user.Name,
            Roles = roles.ToList()
        });
    }

    public async Task RevokeRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        var hash = HashToken(refreshToken);
        var stored = await _db.RefreshTokens.AsNoTracking()
            .FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);

        // A renewal may have been under way during logout: end whatever this token turned into.
        if (stored is not null)
            await RevokeAsync(await FindLatestInChainAsync(stored, cancellationToken), cancellationToken);
    }

    public Task<AuthResult<MessageResponse>> RequestPasswordResetAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        _passwordResets.Add(email.Trim().ToLowerInvariant());

        return Task.FromResult(AuthResult<MessageResponse>.Ok(new MessageResponse
        {
            Message = "If an account exists for that email, a reset link has been sent."
        }));
    }

    public async Task<AuthResult<MessageResponse>> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByEmailAsync(request.Email.Trim().ToLowerInvariant());
        if (user is null)
            return AuthResult<MessageResponse>.Fail("Invalid reset link.", 400);

        string token;
        try
        {
            token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(request.Token));
        }
        catch
        {
            return AuthResult<MessageResponse>.Fail("Invalid reset link.", 400);
        }

        var result = await _userManager.ResetPasswordAsync(user, token, request.Password);
        if (!result.Succeeded)
        {
            var message = string.Join("; ", result.Errors.Select(e => e.Description));
            return AuthResult<MessageResponse>.Fail(message);
        }

        // The link came by email, so this is the owner: wrong tries before it no longer keep them out.
        // An account that staff deactivated stays closed.
        if (!AdminUserService.IsDeactivated(user))
        {
            await _userManager.SetLockoutEndDateAsync(user, null);
            await _userManager.ResetAccessFailedCountAsync(user);
        }

        await RevokeSessionsAsync(user.Id, null, cancellationToken);

        return AuthResult<MessageResponse>.Ok(new MessageResponse
        {
            Message = "Password updated. You can sign in now."
        });
    }

    public async Task<AuthResult<MessageResponse>> ChangePasswordAsync(
        string userId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return AuthResult<MessageResponse>.Fail("User not found.", 404);

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            var message = string.Join("; ", result.Errors.Select(e => e.Description));
            return AuthResult<MessageResponse>.Fail(message);
        }

        await RevokeSessionsAsync(user.Id, request.RefreshToken, cancellationToken);

        return AuthResult<MessageResponse>.Ok(new MessageResponse { Message = "Password changed successfully." });
    }

    public async Task<AuthResult<PersonalDataExportResponse>> ExportPersonalDataAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return AuthResult<PersonalDataExportResponse>.Fail("User not found.", 404);

        var roles = await _userManager.GetRolesAsync(user);
        var orders = await _db.OrderHeaders.AsNoTracking()
            .Where(x => x.ApplicationUserId == userId)
            .Select(x => new { x.Id, x.OrderDate, x.OrderStatus, x.PaymentStatus, x.OrderTotal })
            .ToListAsync(cancellationToken);
        var returns = await _db.ReturnRequests.AsNoTracking()
            .Where(x => x.ApplicationUserId == userId)
            .Select(x => new { x.Id, x.OrderHeaderId, x.Status, x.RequestDate, x.RefundAmount })
            .ToListAsync(cancellationToken);
        var wishlist = await _db.WishlistItems.AsNoTracking()
            .Where(x => x.ApplicationUserId == userId)
            .Select(x => new { x.Id, x.ProductId })
            .ToListAsync(cancellationToken);

        var chat = await _db.ChatMessages.AsNoTracking()
            .Where(m => _db.ChatConversations.Any(c => c.Id == m.ConversationId && c.UserId == userId))
            .OrderBy(m => m.Id)
            .Select(m => new { m.SentAt, From = m.FromStaff ? "Shop" : "You", m.Text })
            .ToListAsync(cancellationToken);

        var payload = JsonSerializer.Serialize(new
        {
            user = new { user.Id, user.Email, user.Name, user.PhoneNumber, roles },
            orders,
            returns,
            wishlist,
            chat
        });
        return AuthResult<PersonalDataExportResponse>.Ok(new PersonalDataExportResponse { Json = payload });
    }

    public async Task<AuthResult<MessageResponse>> DeletePersonalDataAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user is null)
            return AuthResult<MessageResponse>.Fail("User not found.", 404);

        // Orders stay for the shop's books, and the database keeps the account they belong to.
        if (await _db.OrderHeaders.AnyAsync(x => x.ApplicationUserId == userId, cancellationToken)
            || await _db.ServicePurchases.AnyAsync(x => x.ApplicationUserId == userId, cancellationToken)
            || await _db.ReturnRequests.AnyAsync(x => x.ApplicationUserId == userId, cancellationToken))
        {
            return AuthResult<MessageResponse>.Fail(
                "An account with orders or services cannot be deleted here. Please contact us.");
        }

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);
        _db.WishlistItems.RemoveRange(_db.WishlistItems.Where(x => x.ApplicationUserId == userId));
        _db.RefreshTokens.RemoveRange(_db.RefreshTokens.Where(x => x.UserId == userId));
        _db.InAppNotifications.RemoveRange(_db.InAppNotifications.Where(x => x.UserId == userId));
        // The messages go with it.
        await _db.ChatMessages.Where(m => _db.ChatConversations.Any(c => c.Id == m.ConversationId && c.UserId == userId))
            .ExecuteDeleteAsync(cancellationToken);
        await _db.ChatConversations.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        _db.StockNotifications.RemoveRange(_db.StockNotifications.Where(x => x.ApplicationUserId == userId));
        await _db.SaveChangesAsync(cancellationToken);

        var del = await _userManager.DeleteAsync(user);
        if (!del.Succeeded)
        {
            var message = string.Join("; ", del.Errors.Select(e => e.Description));
            return AuthResult<MessageResponse>.Fail(message);
        }

        await tx.CommitAsync(cancellationToken);
        return AuthResult<MessageResponse>.Ok(new MessageResponse { Message = "Account deleted." });
    }

    public async Task<AuthResult<AuthTokenResponse>> LoginWithGoogleAsync(
        ClaimsPrincipal principal,
        CancellationToken cancellationToken = default)
    {
        var email = principal.FindFirstValue(ClaimTypes.Email)
            ?? principal.FindFirstValue("email");
        var providerKey = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(providerKey))
            return AuthResult<AuthTokenResponse>.Fail("Google account did not return required profile information.", 400);

        // Only trust Google's email when Google says it is verified: it is used to create the
        // account and to auto-link to an existing account with the same email.
        var emailVerified = principal.FindFirstValue("email_verified");
        if (!string.Equals(emailVerified, "true", StringComparison.OrdinalIgnoreCase))
            return AuthResult<AuthTokenResponse>.Fail("Your Google email address is not verified.", 400);

        email = email.Trim().ToLowerInvariant();
        const string provider = "Google";
        var user = await _userManager.FindByLoginAsync(provider, providerKey);
        if (user is null)
        {
            user = await _userManager.FindByEmailAsync(email);
            if (user is null)
            {
                var displayName = principal.FindFirstValue(ClaimTypes.Name) ?? email;
                user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    Name = displayName,
                    EmailConfirmed = true
                };

                var create = await _userManager.CreateAsync(user);
                if (!create.Succeeded)
                {
                    var message = string.Join("; ", create.Errors.Select(e => e.Description));
                    return AuthResult<AuthTokenResponse>.Fail(message);
                }

                await _userManager.AddToRoleAsync(user, Roles.Customer);
            }

            var loginResult = await _userManager.AddLoginAsync(user, new UserLoginInfo(provider, providerKey, provider));
            if (!loginResult.Succeeded)
            {
                var message = string.Join("; ", loginResult.Errors.Select(e => e.Description));
                return AuthResult<AuthTokenResponse>.Fail(message);
            }
        }

        if (AdminUserService.IsDeactivated(user))
            return AuthResult<AuthTokenResponse>.Fail("Account is deactivated. Please contact support.", 423);

        return await IssueTokensAsync(user, cancellationToken);
    }

    private async Task<AuthResult<AuthTokenResponse>> IssueTokensAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_jwt.SigningKey) || _jwt.SigningKey.Length < 32)
            return AuthResult<AuthTokenResponse>.Fail("JWT signing key is not configured.", 500);

        var roles = await _userManager.GetRolesAsync(user);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.Name ?? user.Email ?? string.Empty)
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));

        var isStaff = roles.Contains(Roles.Admin) || roles.Contains(Roles.Employee);
        var expiresAt = _clock.UtcNow.AddMinutes(isStaff
            ? Math.Min(_jwt.StaffAccessTokenMinutes, _jwt.AccessTokenMinutes)
            : _jwt.AccessTokenMinutes);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var jwt = new JwtSecurityToken(
            issuer: _jwt.Issuer,
            audience: _jwt.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: creds);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(jwt);
        var refreshToken = GenerateRefreshToken();
        var refreshHash = HashToken(refreshToken);

        _db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshHash,
            CreatedAt = _clock.Now,
            ExpiresAt = _clock.Now.AddDays(_jwt.RefreshTokenDays)
        });

        await _db.SaveChangesAsync(cancellationToken);

        return AuthResult<AuthTokenResponse>.Ok(new AuthTokenResponse
        {
            UserId = user.Id,
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresAt = expiresAt
        });
    }

    private static string GenerateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(bytes);
    }

    private static string HashToken(string token)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(hash);
    }
}
