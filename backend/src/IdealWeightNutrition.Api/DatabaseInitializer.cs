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
                await EnsureStockReservationAsync(db, logger);
                await EnsurePaymentReferencesAsync(db, logger);
                await EnsurePromoUsageAsync(db, logger);
                await EnsureCheckoutKeyAsync(db, logger);
                await EnsureReturnWindowAsync(db, logger);
                await EnsureLiveChatAsync(db, logger);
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
    internal static Task EnsureOrderRefundsTableAsync(AppDbContext db, ILogger logger) =>
        RunScriptAsync(db, logger, "order-refunds.sql", "backend/sql/2026-12-order-refunds.sql");

    /// <summary>Adds the columns that record which orders hold stock (backend/sql/2026-12-stock-reservation.sql).</summary>
    internal static Task EnsureStockReservationAsync(AppDbContext db, ILogger logger) =>
        RunScriptAsync(db, logger, "stock-reservation.sql", "backend/sql/2026-12-stock-reservation.sql");

    /// <summary>Adds the columns that tie an order to its payment (backend/sql/2026-12-payment-references.sql).</summary>
    internal static Task EnsurePaymentReferencesAsync(AppDbContext db, ILogger logger) =>
        RunScriptAsync(db, logger, "payment-references.sql", "backend/sql/2026-12-payment-references.sql");

    /// <summary>Lets guests and services use up promo codes (backend/sql/2026-12-promo-usage.sql).</summary>
    internal static Task EnsurePromoUsageAsync(AppDbContext db, ILogger logger) =>
        RunScriptAsync(db, logger, "promo-usage.sql", "backend/sql/2026-12-promo-usage.sql");

    /// <summary>Adds the key that stops one order from being placed twice (backend/sql/2026-12-checkout-key.sql).</summary>
    internal static Task EnsureCheckoutKeyAsync(AppDbContext db, ILogger logger) =>
        RunScriptAsync(db, logger, "checkout-key.sql", "backend/sql/2026-12-checkout-key.sql");

    /// <summary>Adds the delivery date that starts the return window (backend/sql/2026-12-return-window.sql).</summary>
    internal static Task EnsureReturnWindowAsync(AppDbContext db, ILogger logger) =>
        RunScriptAsync(db, logger, "return-window.sql", "backend/sql/2026-12-return-window.sql");

    /// <summary>Creates the two tables of the live chat (backend/sql/2026-12-live-chat.sql).</summary>
    internal static Task EnsureLiveChatAsync(AppDbContext db, ILogger logger) =>
        RunScriptAsync(db, logger, "live-chat.sql", "backend/sql/2026-12-live-chat.sql");

    private static async Task RunScriptAsync(AppDbContext db, ILogger logger, string resource, string file)
    {
        try
        {
            await using var stream = typeof(DatabaseInitializer).Assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            await db.Database.ExecuteSqlRawAsync(await reader.ReadToEndAsync());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "A database script failed. Run {File} on the database by hand.", file);
        }
    }

    /// <summary>
    /// For servers that skip the startup scripts (Production): says plainly which file is missing,
    /// because without these columns every order page fails.
    /// </summary>
    public static async Task WarnAboutMissingScriptsAsync(IServiceProvider services, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            var missing = await FindMissingScriptsAsync(db, timeout.Token);
            if (missing.Count > 0)
            {
                logger.LogCritical(
                    "The database is not up to date. Orders or the live chat will fail until these files are run on it: {Files}",
                    string.Join(", ", missing));
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not check whether the database is up to date.");
        }
    }

    internal static async Task<IReadOnlyList<string>> FindMissingScriptsAsync(AppDbContext db, CancellationToken cancellationToken) =>
        await db.Database.SqlQuery<string>($"""
            SELECT N'backend/sql/2026-12-order-refunds.sql' AS [Value] WHERE OBJECT_ID(N'dbo.OrderRefunds', N'U') IS NULL
            UNION ALL
            SELECT N'backend/sql/2026-12-stock-reservation.sql' WHERE COL_LENGTH(N'dbo.orderHeaders', N'StockTaken') IS NULL
            UNION ALL
            SELECT N'backend/sql/2026-12-payment-references.sql' WHERE COL_LENGTH(N'dbo.orderHeaders', N'GatewayOrderId') IS NULL
            UNION ALL
            SELECT N'backend/sql/2026-12-promo-usage.sql' WHERE COL_LENGTH(N'dbo.PromoCodeUsages', N'Email') IS NULL
            UNION ALL
            SELECT N'backend/sql/2026-12-checkout-key.sql' WHERE COL_LENGTH(N'dbo.orderHeaders', N'CheckoutKey') IS NULL
            UNION ALL
            SELECT N'backend/sql/2026-12-return-window.sql' WHERE COL_LENGTH(N'dbo.orderHeaders', N'DeliveredDate') IS NULL
            UNION ALL
            SELECT N'backend/sql/2026-12-live-chat.sql' WHERE OBJECT_ID(N'dbo.ChatMessages', N'U') IS NULL
            """).ToListAsync(cancellationToken);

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
        logger.LogInformation("Seeded the initial admin user.");
    }
}
