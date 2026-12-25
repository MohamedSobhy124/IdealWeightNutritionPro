using System.Security.Claims;
using FastEndpoints;
using AppRoles = IdealWeightNutrition.Domain.Constants.Roles;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using AuthPolicies = IdealWeightNutrition.Domain.Constants.Policies;

namespace IdealWeightNutrition.Api.Features.Admin;

public sealed class ListAdminCompaniesEndpoint : EndpointWithoutRequest<IReadOnlyList<AdminCompanyDto>>
{
    private readonly IAdminCompanyService _companies;
    public ListAdminCompaniesEndpoint(IAdminCompanyService companies) => _companies = companies;
    public override void Configure() { Get("admin/companies"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(await _companies.ListAsync(ct), ct);
}

public sealed class GetAdminCompanyEndpoint : EndpointWithoutRequest<AdminCompanyDto>
{
    private readonly IAdminCompanyService _companies;
    public GetAdminCompanyEndpoint(IAdminCompanyService companies) => _companies = companies;
    public override void Configure() { Get("admin/companies/{id}"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!int.TryParse(Route<string>("id"), out var id) || id <= 0)
            ThrowError("Invalid company id.", StatusCodes.Status400BadRequest);
        var company = await _companies.GetAsync(id, ct);
        if (company is null) ThrowError("Company not found.", StatusCodes.Status404NotFound);
        else await Send.OkAsync(company, ct);
    }
}

public sealed class CreateAdminCompanyEndpoint : Endpoint<UpsertAdminCompanyRequest, AdminCompanyDto>
{
    private readonly IAdminCompanyService _companies;
    public CreateAdminCompanyEndpoint(IAdminCompanyService companies) => _companies = companies;
    public override void Configure() { Post("admin/companies"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(UpsertAdminCompanyRequest req, CancellationToken ct)
    {
        try
        {
            var company = await _companies.CreateAsync(req, ct);
            HttpContext.Response.StatusCode = StatusCodes.Status201Created;
            await Send.OkAsync(company, ct);
        }
        catch (InvalidOperationException ex) when (ex.IsForCaller()) { ThrowError(ex.Message, StatusCodes.Status400BadRequest); }
    }
}

public sealed class UpdateAdminCompanyEndpoint : Endpoint<UpsertAdminCompanyRequest, AdminCompanyDto>
{
    private readonly IAdminCompanyService _companies;
    public UpdateAdminCompanyEndpoint(IAdminCompanyService companies) => _companies = companies;
    public override void Configure() { Put("admin/companies/{id}"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(UpsertAdminCompanyRequest req, CancellationToken ct)
    {
        if (!int.TryParse(Route<string>("id"), out var id) || id <= 0)
            ThrowError("Invalid company id.", StatusCodes.Status400BadRequest);
        try { await Send.OkAsync(await _companies.UpdateAsync(id, req, ct), ct); }
        catch (InvalidOperationException ex) when (ex.IsForCaller()) { ThrowError(ex.Message, StatusCodes.Status400BadRequest); }
    }
}

public sealed class DeleteAdminCompanyEndpoint : EndpointWithoutRequest
{
    private readonly IAdminCompanyService _companies;
    public DeleteAdminCompanyEndpoint(IAdminCompanyService companies) => _companies = companies;
    public override void Configure() { Delete("admin/companies/{id}"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(CancellationToken ct)
    {
        if (!int.TryParse(Route<string>("id"), out var id) || id <= 0)
            ThrowError("Invalid company id.", StatusCodes.Status400BadRequest);
        try { await _companies.DeleteAsync(id, ct); await Send.NoContentAsync(ct); }
        catch (InvalidOperationException ex) when (ex.IsForCaller()) { ThrowError(ex.Message, StatusCodes.Status400BadRequest); }
    }
}

public sealed class ListAdminUsersEndpoint : Endpoint<AdminUserQuery, AdminUserListResponse>
{
    private readonly IAdminUserService _users;
    public ListAdminUsersEndpoint(IAdminUserService users) => _users = users;
    public override void Configure() { Get("admin/users"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(AdminUserQuery req, CancellationToken ct) =>
        await Send.OkAsync(await _users.ListAsync(req, ct), ct);
}

public sealed class CreateAdminUserEndpoint : Endpoint<CreateAdminUserRequest, CreateAdminUserResponse>
{
    private readonly IAdminUserService _users;
    public CreateAdminUserEndpoint(IAdminUserService users) => _users = users;
    public override void Configure() { Post("admin/users"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(CreateAdminUserRequest req, CancellationToken ct)
    {
        try
        {
            var result = await _users.CreateAsync(req, ct);
            HttpContext.Response.StatusCode = StatusCodes.Status201Created;
            await Send.OkAsync(result, ct);
        }
        catch (InvalidOperationException ex) when (ex.IsForCaller()) { ThrowError(ex.Message, StatusCodes.Status400BadRequest); }
    }
}

public sealed class UpdateAdminUserEndpoint : Endpoint<UpdateAdminUserRequest, AdminUserListItemDto>
{
    private readonly IAdminUserService _users;
    public UpdateAdminUserEndpoint(IAdminUserService users) => _users = users;
    public override void Configure() { Put("admin/users/{id}"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(UpdateAdminUserRequest req, CancellationToken ct)
    {
        var id = Route<string>("id") ?? string.Empty;
        if (id == User.FindFirstValue(ClaimTypes.NameIdentifier)
            && !string.Equals(req.Role, AppRoles.Admin, StringComparison.OrdinalIgnoreCase))
            ThrowError("You cannot remove the Admin role from your own account.", StatusCodes.Status400BadRequest);
        try { await Send.OkAsync(await _users.UpdateAsync(id, req, ct), ct); }
        catch (KeyNotFoundException ex) { ThrowError(ex.Message, StatusCodes.Status404NotFound); }
        catch (InvalidOperationException ex) when (ex.IsForCaller()) { ThrowError(ex.Message, StatusCodes.Status400BadRequest); }
    }
}

public sealed class SetAdminUserStatusEndpoint : Endpoint<SetAdminUserStatusRequest>
{
    private readonly IAdminUserService _users;
    public SetAdminUserStatusEndpoint(IAdminUserService users) => _users = users;
    public override void Configure() { Put("admin/users/{id}/status"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(SetAdminUserStatusRequest req, CancellationToken ct)
    {
        var id = Route<string>("id") ?? string.Empty;
        if (!req.IsActive && id == User.FindFirstValue(ClaimTypes.NameIdentifier))
            ThrowError("You cannot deactivate your own account.", StatusCodes.Status400BadRequest);
        try { await _users.SetStatusAsync(id, req.IsActive, ct); await Send.NoContentAsync(ct); }
        catch (KeyNotFoundException ex) { ThrowError(ex.Message, StatusCodes.Status404NotFound); }
        catch (InvalidOperationException ex) when (ex.IsForCaller()) { ThrowError(ex.Message, StatusCodes.Status400BadRequest); }
    }
}

public sealed class SetAdminUserPasswordEndpoint : Endpoint<SetAdminUserPasswordRequest>
{
    private readonly IAdminUserService _users;
    public SetAdminUserPasswordEndpoint(IAdminUserService users) => _users = users;
    public override void Configure() { Put("admin/users/{id}/password"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(SetAdminUserPasswordRequest req, CancellationToken ct)
    {
        var id = Route<string>("id") ?? string.Empty;
        try { await _users.SetPasswordAsync(id, req.NewPassword, ct); await Send.NoContentAsync(ct); }
        catch (KeyNotFoundException ex) { ThrowError(ex.Message, StatusCodes.Status404NotFound); }
        catch (InvalidOperationException ex) when (ex.IsForCaller()) { ThrowError(ex.Message, StatusCodes.Status400BadRequest); }
    }
}

// TEMPORARY: permanent user delete for cleaning up accounts. Prefer deactivation.
public sealed class DeleteAdminUserEndpoint : EndpointWithoutRequest
{
    private readonly IAdminUserService _users;
    public DeleteAdminUserEndpoint(IAdminUserService users) => _users = users;
    public override void Configure() { Delete("admin/users/{id}"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(CancellationToken ct)
    {
        var id = Route<string>("id") ?? string.Empty;
        if (id == User.FindFirstValue(ClaimTypes.NameIdentifier))
            ThrowError("You cannot delete your own account.", StatusCodes.Status400BadRequest);
        try { await _users.HardDeleteAsync(id, ct); await Send.NoContentAsync(ct); }
        catch (KeyNotFoundException ex) { ThrowError(ex.Message, StatusCodes.Status404NotFound); }
        catch (InvalidOperationException ex) when (ex.IsForCaller()) { ThrowError(ex.Message, StatusCodes.Status400BadRequest); }
    }
}

public sealed class ListAdminRolesEndpoint : EndpointWithoutRequest<IReadOnlyList<string>>
{
    private readonly IAdminUserService _users;
    public ListAdminRolesEndpoint(IAdminUserService users) => _users = users;
    public override void Configure() { Get("admin/roles"); Policies(AuthPolicies.Admin); }
    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(await _users.ListRolesAsync(ct), ct);
}
