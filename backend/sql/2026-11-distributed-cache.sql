-- Distributed cache table for Microsoft.Extensions.Caching.SqlServer (Cache:Provider = "SqlServer").
-- Holds email OTPs, OTP send cooldowns and one-time Google login codes so they survive app restarts.
-- Same schema as `dotnet sql-cache create`. Idempotent; the project has no EF migrations (legacy DB),
-- so apply this by hand BEFORE deploying a build with Cache:Provider = "SqlServer".
IF OBJECT_ID(N'dbo.DistributedCache', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.DistributedCache
    (
        Id                         NVARCHAR(449)   COLLATE SQL_Latin1_General_CP1_CS_AS NOT NULL,
        Value                      VARBINARY(MAX)  NOT NULL,
        ExpiresAtTime              DATETIMEOFFSET  NOT NULL,
        SlidingExpirationInSeconds BIGINT          NULL,
        AbsoluteExpiration         DATETIMEOFFSET  NULL,
        CONSTRAINT PK_DistributedCache PRIMARY KEY (Id)
    );

    CREATE NONCLUSTERED INDEX IX_DistributedCache_ExpiresAtTime ON dbo.DistributedCache (ExpiresAtTime);
END
GO
