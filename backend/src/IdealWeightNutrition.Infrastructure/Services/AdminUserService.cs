using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Time;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class AdminUserService : IAdminUserService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly AppDbContext _db;

    public AdminUserService(UserManager<ApplicationUser> userManager, AppDbContext db)
    {
        _userManager = userManager;
        _db = db;
    }

    public async Task<AdminUserListResponse> ListAsync(AdminUserQuery query, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var found = _db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            found = found.Where(u =>
                (u.Name != null && u.Name.Contains(term))
                || (u.Email != null && u.Email.Contains(term))
                || (u.PhoneNumber != null && u.PhoneNumber.Contains(term)));
        }

        // Someone with any role besides Customer works in the back office.
        var staffRoleIds = _db.Roles.Where(r => r.Name != Roles.Customer).Select(r => r.Id);
        var staff = found.Where(u => _db.UserRoles.Any(ur => ur.UserId == u.Id && staffRoleIds.Contains(ur.RoleId)));
        var customers = found.Where(u => !_db.UserRoles.Any(ur => ur.UserId == u.Id && staffRoleIds.Contains(ur.RoleId)));

        var staffCount = await staff.CountAsync(cancellationToken);
        var customerCount = await customers.CountAsync(cancellationToken);

        var (rows, total) = query.Group?.ToLowerInvariant() switch
        {
            "staff" => (staff, staffCount),
            "customers" => (customers, customerCount),
            _ => (found, staffCount + customerCount)
        };

        var descending = ListOrder.Descending(query.Dir);
        var sorted = string.Equals(query.Sort, "email", StringComparison.OrdinalIgnoreCase)
            ? rows.By(u => u.Email, descending)
            : rows.By(u => u.Name, descending).ThenBy(u => u.Email);
        var users = await sorted
            .ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var companyIds = users.Where(u => u.CompanyId is > 0).Select(u => u.CompanyId!.Value).Distinct().ToList();
        var companies = companyIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.Companies.AsNoTracking()
                .Where(c => companyIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

        // One query for all roles instead of GetRolesAsync per user (one round trip each).
        var userIds = users.Select(u => u.Id).ToList();
        var rolesByUser = (await _db.UserRoles.AsNoTracking()
                .Where(ur => userIds.Contains(ur.UserId))
                .Join(_db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
                .ToListAsync(cancellationToken))
            .Where(x => x.Name != null)
            .ToLookup(x => x.UserId, x => x.Name!);

        var items = new List<AdminUserListItemDto>();
        foreach (var user in users)
        {
            var roles = rolesByUser[user.Id];
            companies.TryGetValue(user.CompanyId ?? 0, out var companyName);
            items.Add(new AdminUserListItemDto
            {
                Id = user.Id,
                Email = user.Email ?? string.Empty,
                Name = user.Name ?? string.Empty,
                PhoneNumber = user.PhoneNumber,
                CompanyId = user.CompanyId,
                CompanyName = companyName,
                Roles = roles.ToList(),
                IsActive = !IsDeactivated(user)
            });
        }

        return new AdminUserListResponse
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize,
            StaffCount = staffCount,
            CustomerCount = customerCount
        };
    }

    public async Task<IReadOnlyList<string>> ListRolesAsync(CancellationToken cancellationToken = default) =>
        await _db.Roles.AsNoTracking()
            .Where(r => r.Name != null)
            .OrderBy(r => r.Name)
            .Select(r => r.Name!)
            .ToListAsync(cancellationToken);

    private Task<bool> RoleExistsAsync(string role, CancellationToken cancellationToken)
    {
        var normalized = role.Trim().ToUpperInvariant();
        return _db.Roles.AnyAsync(r => r.NormalizedName == normalized, cancellationToken);
    }

    public async Task<CreateAdminUserResponse> CreateAsync(
        CreateAdminUserRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email)
            || string.IsNullOrWhiteSpace(request.Password)
            || string.IsNullOrWhiteSpace(request.Name)
            || string.IsNullOrWhiteSpace(request.Role))
            throw new InvalidOperationException("Email, name, password, and role are required.");

        if (!await RoleExistsAsync(request.Role, cancellationToken))
            throw new InvalidOperationException("Invalid role.");

        if (await _userManager.FindByEmailAsync(request.Email.Trim()) is not null)
            throw new InvalidOperationException("Email is already registered.");

        var companyId = await ResolveCompanyIdAsync(request.Role, request.CompanyId, cancellationToken);

        var user = new ApplicationUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            Name = request.Name.Trim(),
            PhoneNumber = request.PhoneNumber?.Trim(),
            CompanyId = companyId,
            EmailConfirmed = true
        };

        var result = await _userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            throw new InvalidOperationException(result.Errors.First().Description);

        await _userManager.AddToRoleAsync(user, request.Role);

        return new CreateAdminUserResponse
        {
            UserId = user.Id,
            Message = $"{request.Role} user created successfully."
        };
    }
    public async Task<AdminUserListItemDto> UpdateAsync(
        string userId,
        UpdateAdminUserRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email)
            || string.IsNullOrWhiteSpace(request.Name)
            || string.IsNullOrWhiteSpace(request.Role))
            throw new InvalidOperationException("Email, name, and role are required.");

        if (!await RoleExistsAsync(request.Role, cancellationToken))
            throw new InvalidOperationException("Invalid role.");

        var user = await FindUserAsync(userId);
        var email = request.Email.Trim();

        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            var other = await _userManager.FindByEmailAsync(email);
            if (other is not null && other.Id != user.Id)
                throw new InvalidOperationException("Email is already registered.");
        }

        var companyId = await ResolveCompanyIdAsync(request.Role, request.CompanyId, cancellationToken);

        user.Email = email;
        user.UserName = email;
        user.Name = request.Name.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        user.CompanyId = companyId;

        var update = await _userManager.UpdateAsync(user);
        if (!update.Succeeded)
            throw new InvalidOperationException(update.Errors.First().Description);

        var currentRoles = await _userManager.GetRolesAsync(user);
        var roleChanged = currentRoles.Count != 1
            || !string.Equals(currentRoles[0], request.Role, StringComparison.OrdinalIgnoreCase);
        if (roleChanged)
        {
            if (currentRoles.Count > 0)
            {
                var remove = await _userManager.RemoveFromRolesAsync(user, currentRoles);
                if (!remove.Succeeded)
                    throw new InvalidOperationException(remove.Errors.First().Description);
            }

            var add = await _userManager.AddToRoleAsync(user, request.Role);
            if (!add.Succeeded)
                throw new InvalidOperationException(add.Errors.First().Description);

            // Roles live in the access token; force a fresh sign-in.
            await RevokeSessionsAsync(user, cancellationToken);
        }

        string? companyName = null;
        if (companyId is > 0)
            companyName = await _db.Companies.AsNoTracking()
                .Where(c => c.Id == companyId)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(cancellationToken);

        return new AdminUserListItemDto
        {
            Id = user.Id,
            Email = user.Email ?? string.Empty,
            Name = user.Name ?? string.Empty,
            PhoneNumber = user.PhoneNumber,
            CompanyId = user.CompanyId,
            CompanyName = companyName,
            Roles = (await _userManager.GetRolesAsync(user)).ToList(),
            IsActive = !IsDeactivated(user)
        };
    }

    public async Task SetStatusAsync(string userId, bool isActive, CancellationToken cancellationToken = default)
    {
        var user = await FindUserAsync(userId);

        if (isActive)
        {
            await _userManager.SetLockoutEndDateAsync(user, null);
            await _userManager.ResetAccessFailedCountAsync(user);
            return;
        }

        // Identity lockout with no end date = deactivated; login, refresh and Google sign-in all refuse it.
        await _userManager.SetLockoutEnabledAsync(user, true);
        var result = await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        if (!result.Succeeded)
            throw new InvalidOperationException(result.Errors.First().Description);

        await RevokeSessionsAsync(user, cancellationToken);
    }

    public async Task SetPasswordAsync(string userId, string newPassword, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(newPassword))
            throw new InvalidOperationException("New password is required.");

        var user = await FindUserAsync(userId);
        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
            throw new InvalidOperationException(result.Errors.First().Description);

        await RevokeSessionsAsync(user, cancellationToken);
    }

    // TEMPORARY admin tool for cleaning up accounts; prefer deactivation for real customers.
    public async Task HardDeleteAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await FindUserAsync(userId);

        await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

        // These FKs are NO ACTION in the database. Keep business records, just unlink them.
        await _db.OrderHeaders.Where(o => o.ApplicationUserId == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ApplicationUserId, (string?)null), cancellationToken);
        await _db.ReturnRequests.Where(r => r.ApplicationUserId == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ApplicationUserId, (string?)null), cancellationToken);
        await _db.ServicePurchases.Where(p => p.ApplicationUserId == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.ApplicationUserId, (string?)null), cancellationToken);

        // Personal data that only makes sense for this account.
        await _db.InAppNotifications.Where(n => n.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        await _db.StockNotifications.Where(n => n.ApplicationUserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        await _db.RefreshTokens.Where(t => t.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);

        // Roles, logins, claims, carts, wishlist, reviews and promo usages cascade in the database.
        var result = await _userManager.DeleteAsync(user);
        if (!result.Succeeded)
            throw new InvalidOperationException(result.Errors.First().Description);

        await tx.CommitAsync(cancellationToken);
    }

    /// <summary>A user locked out "forever" was deactivated by an admin (not a temporary failed-login lockout).</summary>
    internal static bool IsDeactivated(ApplicationUser user) =>
        user.LockoutEnd is { } end && end.UtcDateTime.Year >= 9999;

    private async Task<ApplicationUser> FindUserAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new KeyNotFoundException("User not found.");
        return await _userManager.FindByIdAsync(userId)
            ?? throw new KeyNotFoundException("User not found.");
    }

    private async Task<int?> ResolveCompanyIdAsync(string role, int? requestedCompanyId, CancellationToken cancellationToken)
    {
        if (!string.Equals(role, Roles.Company, StringComparison.OrdinalIgnoreCase))
            return null;

        if (requestedCompanyId is not > 0)
            throw new InvalidOperationException("Company is required for Company role users.");

        var exists = await _db.Companies.AnyAsync(c => c.Id == requestedCompanyId, cancellationToken);
        if (!exists)
            throw new InvalidOperationException("Company not found.");

        return requestedCompanyId;
    }

    private async Task RevokeSessionsAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        var now = UaeDateTime.Now;
        var tokens = await _db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var t in tokens) t.RevokedAt = now;
        await _db.SaveChangesAsync(cancellationToken);
        await _userManager.UpdateSecurityStampAsync(user);
    }
}
