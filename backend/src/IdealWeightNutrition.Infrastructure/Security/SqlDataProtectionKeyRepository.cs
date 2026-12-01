using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Security;

/// <summary>
/// Stores ASP.NET Data Protection keys in the app database instead of a folder on disk, so deploys
/// that replace the site folder don't wipe them. Losing the keys breaks every secure order link that
/// was already emailed (plus sign-in cookies). The table is created on first use; keys that still
/// exist in the old DataProtection-Keys folder are copied in once, so existing links keep working.
/// </summary>
public sealed class SqlDataProtectionKeyRepository : IXmlRepository
{
    private const string Table = "[dbo].[DataProtectionKeys]";

    private readonly string _connectionString;
    private readonly DirectoryInfo? _legacyKeyFolder;
    private readonly ILogger<SqlDataProtectionKeyRepository> _logger;
    private readonly object _initLock = new();
    private bool _initialized;

    public SqlDataProtectionKeyRepository(
        string connectionString,
        DirectoryInfo? legacyKeyFolder,
        ILogger<SqlDataProtectionKeyRepository> logger)
    {
        _connectionString = connectionString;
        _legacyKeyFolder = legacyKeyFolder;
        _logger = logger;
    }

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        EnsureInitialized();

        var elements = new List<XElement>();
        using var connection = new SqlConnection(_connectionString);
        connection.Open();
        using var command = new SqlCommand($"SELECT [Xml] FROM {Table} ORDER BY [Id]", connection);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            try
            {
                elements.Add(XElement.Parse(reader.GetString(0)));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Skipping an unreadable data protection key row.");
            }
        }

        return elements;
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        EnsureInitialized();
        Insert(element, friendlyName);
    }

    private void Insert(XElement element, string friendlyName)
    {
        using var connection = new SqlConnection(_connectionString);
        connection.Open();
        using var command = new SqlCommand(
            $"""
            IF NOT EXISTS (SELECT 1 FROM {Table} WHERE [FriendlyName] = @name)
                INSERT INTO {Table} ([FriendlyName], [Xml], [CreatedAt]) VALUES (@name, @xml, SYSUTCDATETIME());
            """,
            connection);
        command.Parameters.Add(new SqlParameter("@name", System.Data.SqlDbType.NVarChar, 450) { Value = friendlyName });
        command.Parameters.Add(new SqlParameter("@xml", System.Data.SqlDbType.NVarChar, -1) { Value = element.ToString(SaveOptions.DisableFormatting) });
        command.ExecuteNonQuery();
    }

    private void EnsureInitialized()
    {
        if (_initialized)
            return;

        lock (_initLock)
        {
            if (_initialized)
                return;

            using (var connection = new SqlConnection(_connectionString))
            {
                connection.Open();
                using var command = new SqlCommand(
                    $"""
                    IF OBJECT_ID(N'{Table}', N'U') IS NULL
                    BEGIN
                        CREATE TABLE {Table}
                        (
                            [Id]           INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_DataProtectionKeys] PRIMARY KEY,
                            [FriendlyName] NVARCHAR(450)     NOT NULL,
                            [Xml]          NVARCHAR(MAX)     NOT NULL,
                            [CreatedAt]    DATETIME2         NOT NULL
                        );
                        CREATE UNIQUE INDEX [IX_DataProtectionKeys_FriendlyName] ON {Table} ([FriendlyName]);
                    END
                    """,
                    connection);
                command.ExecuteNonQuery();
            }

            ImportLegacyFileKeys();
            _initialized = true;
        }
    }

    /// <summary>Copies key files left in the old folder into the table (skips ones already there).</summary>
    private void ImportLegacyFileKeys()
    {
        if (_legacyKeyFolder is not { Exists: true })
            return;

        foreach (var file in _legacyKeyFolder.EnumerateFiles("key-*.xml"))
        {
            try
            {
                var friendlyName = Path.GetFileNameWithoutExtension(file.Name);
                Insert(XElement.Load(file.FullName), friendlyName);
                _logger.LogInformation("Data protection key {Key} copied from disk to the database.", friendlyName);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not import data protection key file {File}.", file.Name);
            }
        }
    }
}
