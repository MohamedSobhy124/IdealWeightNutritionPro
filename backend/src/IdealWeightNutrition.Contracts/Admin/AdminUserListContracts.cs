namespace IdealWeightNutrition.Contracts.Admin;

public sealed class AdminUserQuery
{
    /// <summary>"staff" (every back-office role), "customers", or empty for everyone.</summary>
    public string? Group { get; init; }
    public string? Search { get; init; }
    /// <summary>"name" or "email".</summary>
    public string? Sort { get; init; }
    public string? Dir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed class AdminUserListResponse
{
    public required IReadOnlyList<AdminUserListItemDto> Items { get; init; }
    public required int TotalCount { get; init; }
    public required int Page { get; init; }
    public required int PageSize { get; init; }
    /// <summary>People who match the search in each group, whatever group the rows are from.</summary>
    public required int StaffCount { get; init; }
    public required int CustomerCount { get; init; }
}
