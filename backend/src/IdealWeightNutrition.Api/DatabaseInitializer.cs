using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Api;

internal static class DatabaseInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, ILogger logger, IConfiguration configuration)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        using var connectTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        try
        {
            if (await db.Database.CanConnectAsync(connectTimeout.Token))
            {
                if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
                {
                    await db.Database.MigrateAsync();
                    logger.LogInformation("Database migrations applied.");
                }

                await EnsureRefreshTokensTableAsync(db);
                await EnsureDistributedCacheTableAsync(db, configuration, logger);
                await EnsureOrderRefundsTableAsync(db, logger);
                await SeedRolesAsync(roleManager);
                await SeedAdminAsync(scope.ServiceProvider, configuration, logger);
            }
            else
            {
                logger.LogWarning("Database is not reachable; skipping auth schema initialization.");
            }
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Database connection timed out after 5s; skipping auth schema initialization.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Database initialization skipped.");
        }
    }

    private static async Task EnsureRefreshTokensTableAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlRawAsync("""
            IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'RefreshTokens')
            BEGIN
                CREATE TABLE [RefreshTokens] (
                    [Id] uniqueidentifier NOT NULL PRIMARY KEY,
                    [UserId] nvarchar(450) NOT NULL,
                    [TokenHash] nvarchar(128) NOT NULL,
                    [ExpiresAt] datetime2 NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [RevokedAt] datetime2 NULL,
                    [ReplacedByTokenHash] nvarchar(128) NULL
                );
                CREATE UNIQUE INDEX [IX_RefreshTokens_TokenHash] ON [RefreshTokens]([TokenHash]);
                CREATE INDEX [IX_RefreshTokens_UserId] ON [RefreshTokens]([UserId]);
            END
            """);
    }

    /// <summary>
    /// Creates the SQL Server distributed cache table (same schema as backend/sql/2026-11-distributed-cache.sql)
    /// when Cache:Provider is "SqlServer" and it shares the app database. Without it every cached endpoint
    /// (cart, categories, OTP, ...) fails with "Invalid object name 'dbo.DistributedCache'".
    /// </summary>
    private static async Task EnsureDistributedCacheTableAsync(AppDbContext db, IConfiguration configuration, ILogger logger)
    {
        var usesSqlCache = string.IsNullOrWhiteSpace(configuration.GetSection("Redis")["ConnectionString"])
            && string.Equals(configuration["Cache:Provider"], "SqlServer", StringComparison.OrdinalIgnoreCase);
        if (!usesSqlCache)
            return;

        if (!string.IsNullOrWhiteSpace(configuration["Cache:ConnectionString"]))
        {
            logger.LogInformation("Cache:ConnectionString is set; make sure the distributed cache table exists in that database.");
            return;
        }

        var schema = configuration["Cache:SchemaName"] ?? "dbo";
        var table = configuration["Cache:TableName"] ?? "DistributedCache";
        if (!IsPlainIdentifier(schema) || !IsPlainIdentifier(table))
        {
            logger.LogWarning("Cache:SchemaName/TableName must be plain identifiers; skipping cache table creation.");
            return;
        }

        try
        {
            // Names are validated above; SQL identifiers can't be passed as parameters.
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync($"""
                IF OBJECT_ID(N'[{schema}].[{table}]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [{schema}].[{table}]
                    (
                        Id                         NVARCHAR(449)   COLLATE SQL_Latin1_General_CP1_CS_AS NOT NULL,
                        Value                      VARBINARY(MAX)  NOT NULL,
                        ExpiresAtTime              DATETIMEOFFSET  NOT NULL,
                        SlidingExpirationInSeconds BIGINT          NULL,
                        AbsoluteExpiration         DATETIMEOFFSET  NULL,
                        CONSTRAINT [PK_{table}] PRIMARY KEY (Id)
                    );
                    CREATE NONCLUSTERED INDEX [IX_{table}_ExpiresAtTime] ON [{schema}].[{table}] (ExpiresAtTime);
                END
                """);
#pragma warning restore EF1002
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Could not create the distributed cache table [{Schema}].[{Table}]. Run backend/sql/2026-11-distributed-cache.sql on the database.",
                schema, table);
        }
    }

    /// <summary>Runs backend/sql/2026-12-order-refunds.sql, which does nothing when the table exists.</summary>
    internal static async Task EnsureOrderRefundsTableAsync(AppDbContext db, ILogger logger)
    {
        try
        {
            await using var stream = typeof(DatabaseInitializer).Assembly.GetManifestResourceStream("order-refunds.sql")!;
            using var reader = new StreamReader(stream);
            await db.Database.ExecuteSqlRawAsync(await reader.ReadToEndAsync());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not create the OrderRefunds table. Run backend/sql/2026-12-order-refunds.sql on the database.");
        }
    }

    private static bool IsPlainIdentifier(string value) =>
        value.Length is > 0 and <= 128 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static async Task SeedRolesAsync(RoleManager<IdentityRole> roleManager)
    {
        foreach (var role in new[] { Roles.Customer, Roles.Admin, Roles.Employee, Roles.Company })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }
    }

    private static async Task SeedAdminAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        var email = configuration["Seed:AdminEmail"];
        var password = configuration["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return;

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        if ((await userManager.GetUsersInRoleAsync(Roles.Admin)).Count > 0)
            return;

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            Name = "Administrator"
        };
        var created = await userManager.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            logger.LogWarning("Admin seed failed: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
            return;
        }

        await userManager.AddToRoleAsync(user, Roles.Admin);
        logger.LogInformation("Seeded initial admin user {Email}.", email);
    }
}
