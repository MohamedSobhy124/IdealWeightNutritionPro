-- Stores prices and order amounts as decimal(18,2) instead of float (PAY-23). A float cannot hold most
-- amounts exactly, so sums could be a fils off.
--
-- RUN THIS BY HAND, and only when BOTH of these are true. The API never runs it.
--   1. The API from December 2026 (batch 16) or a newer one is live. It works before and after this
--      file, so there is no hurry.
--   2. Nothing else uses this database any more: not the old MVC shop, not an older copy of the API.
--      Those stop working the moment this file has run.
-- Make a backup first. Then change the 0 below to 1 and run the whole file at once. It changes
-- everything or nothing, and running it again does no harm.
DECLARE @OnlyTheNewApiUsesThisDatabase bit = 0;

SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

IF @OnlyTheNewApiUsesThisDatabase = 0
BEGIN
    RAISERROR(N'Nothing was changed. Please read the first lines of this file.', 16, 1);
    RETURN;
END;

DROP TABLE IF EXISTS #Money, #Indexes, #Defaults, #Rounded;
CREATE TABLE #Money (
    TableName sysname NOT NULL,
    ColumnName sysname NOT NULL,
    TableId int NULL,
    ColumnId int NULL,
    Nullability nvarchar(8) NULL,
    SumBefore decimal(38,2) NULL,
    SumAfter decimal(38,2) NULL);
INSERT #Money (TableName, ColumnName) VALUES
    (N'Products', N'Price'), (N'Products', N'ListPrice'), (N'Products', N'FreeDeliveryMinimumAmount'),
    (N'ComboOffers', N'FreeDeliveryMinimumAmount'),
    (N'Cities', N'DeliveryCharge'), (N'RemoteAreas', N'DeliveryCharge'),
    (N'orderHeaders', N'OrderTotal'), (N'orderHeaders', N'OrderSubtotal'), (N'orderHeaders', N'DiscountAmount'),
    (N'orderDetails', N'Price');

UPDATE m SET TableId = c.object_id, ColumnId = c.column_id,
    Nullability = CASE WHEN c.is_nullable = 1 THEN N'NULL' ELSE N'NOT NULL' END
FROM #Money m
JOIN sys.columns c ON c.object_id = OBJECT_ID(N'dbo.' + QUOTENAME(m.TableName)) AND c.name = m.ColumnName
WHERE TYPE_NAME(c.system_type_id) = N'float';
DELETE #Money WHERE TableId IS NULL;

IF NOT EXISTS (SELECT 1 FROM #Money)
BEGIN
    PRINT N'All amounts are already stored as decimal. Nothing to do.';
    DROP TABLE #Money;
    RETURN;
END;

-- Indexes that contain one of these columns. They are dropped and made again as they were.
CREATE TABLE #Indexes (TableId int NOT NULL, IndexId int NOT NULL, DropSql nvarchar(max) NOT NULL, CreateSql nvarchar(max) NULL);
INSERT #Indexes (TableId, IndexId, DropSql, CreateSql)
SELECT i.object_id, i.index_id,
    N'DROP INDEX ' + QUOTENAME(i.name) + N' ON dbo.' + QUOTENAME(OBJECT_NAME(i.object_id)) + N';',
    N'CREATE ' + CASE WHEN i.is_unique = 1 THEN N'UNIQUE ' ELSE N'' END + N'NONCLUSTERED INDEX ' + QUOTENAME(i.name)
    + N' ON dbo.' + QUOTENAME(OBJECT_NAME(i.object_id)) + N' ('
    + STUFF((SELECT N', ' + QUOTENAME(c.name) + CASE WHEN ic.is_descending_key = 1 THEN N' DESC' ELSE N'' END
             FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
             WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
             ORDER BY ic.key_ordinal FOR XML PATH(N''), TYPE).value(N'.', N'nvarchar(max)'), 1, 2, N'') + N')'
    + ISNULL(N' INCLUDE (' + STUFF((SELECT N', ' + QUOTENAME(c.name)
             FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
             WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 1
             ORDER BY ic.index_column_id FOR XML PATH(N''), TYPE).value(N'.', N'nvarchar(max)'), 1, 2, N'') + N')', N'')
    + ISNULL(N' WHERE ' + i.filter_definition, N'')
    + CASE WHEN i.fill_factor > 0 THEN N' WITH (FILLFACTOR = ' + CAST(i.fill_factor AS nvarchar(3)) + N')' ELSE N'' END
    + N';'
FROM sys.indexes i
WHERE i.index_id > 0
    AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN #Money m ON m.TableId = ic.object_id AND m.ColumnId = ic.column_id
                WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id);

-- Default values of these columns, dropped and added again in the same way.
CREATE TABLE #Defaults (DropSql nvarchar(max) NOT NULL, CreateSql nvarchar(max) NOT NULL);
INSERT #Defaults (DropSql, CreateSql)
SELECT
    N'ALTER TABLE dbo.' + QUOTENAME(m.TableName) + N' DROP CONSTRAINT ' + QUOTENAME(d.name) + N';',
    N'ALTER TABLE dbo.' + QUOTENAME(m.TableName) + N' ADD CONSTRAINT ' + QUOTENAME(d.name)
        + N' DEFAULT ' + d.definition + N' FOR ' + QUOTENAME(m.ColumnName) + N';'
FROM sys.default_constraints d JOIN #Money m ON m.TableId = d.parent_object_id AND m.ColumnId = d.parent_column_id;

-- Anything this file does not know how to put back stops it here, before the first change.
DECLARE @Unusual nvarchar(max) = N'';
SELECT @Unusual += N' index ' + i.name + N';'
FROM #Indexes x JOIN sys.indexes i ON i.object_id = x.TableId AND i.index_id = x.IndexId
JOIN sys.data_spaces s ON s.data_space_id = i.data_space_id
WHERE i.type <> 2 OR i.is_primary_key = 1 OR i.is_unique_constraint = 1 OR i.is_disabled = 1
    OR i.ignore_dup_key = 1 OR s.type <> N'FG' OR s.is_default = 0;
SELECT @Unusual += N' statistics ' + s.name + N';'
FROM sys.stats s JOIN sys.stats_columns sc ON sc.object_id = s.object_id AND sc.stats_id = s.stats_id
JOIN #Money m ON m.TableId = sc.object_id AND m.ColumnId = sc.column_id
WHERE s.user_created = 1;
SELECT @Unusual += N' ' + ISNULL(OBJECT_NAME(d.referencing_id), N'object ' + CAST(d.referencing_id AS nvarchar(20))) + N';'
FROM sys.sql_expression_dependencies d
JOIN #Money m ON m.TableId = d.referenced_id AND m.ColumnId = d.referenced_minor_id
WHERE d.is_schema_bound_reference = 1 AND d.referencing_class_desc <> N'INDEX'
    AND NOT EXISTS (SELECT 1 FROM sys.default_constraints x WHERE x.object_id = d.referencing_id);
IF @Unusual <> N''
BEGIN
    RAISERROR(N'Nothing was changed. These also use the columns and need a look first:%s', 16, 1, @Unusual);
    RETURN;
END;

DECLARE @Sql nvarchar(max);
BEGIN TRY
    BEGIN TRANSACTION;

    -- Amounts with more than two decimals are rounded, half up, as the shop does. They are listed at the end.
    CREATE TABLE #Rounded (TableName sysname NOT NULL, ColumnName sysname NOT NULL, Id int NOT NULL, OldAmount float NOT NULL, NewAmount decimal(18,2) NOT NULL);
    SET @Sql = N'';
    SELECT @Sql += REPLACE(REPLACE(N'
        INSERT #Rounded (TableName, ColumnName, Id, OldAmount, NewAmount)
        SELECT N''{table}'', N''{column}'', Id, [{column}], ROUND(CAST([{column}] AS decimal(28,10)), 2)
        FROM dbo.[{table}] WITH (TABLOCKX) WHERE ABS([{column}] - ROUND([{column}], 2)) > 0.000001;
        UPDATE t SET [{column}] = r.NewAmount
        FROM dbo.[{table}] t JOIN #Rounded r ON r.TableName = N''{table}'' AND r.ColumnName = N''{column}'' AND r.Id = t.Id;
        UPDATE #Money SET SumBefore = (SELECT SUM(CAST(ROUND(CAST([{column}] AS decimal(28,10)), 2) AS decimal(38,2))) FROM dbo.[{table}])
        WHERE TableName = N''{table}'' AND ColumnName = N''{column}'';',
        N'{table}', TableName), N'{column}', ColumnName)
    FROM #Money;
    EXEC sys.sp_executesql @Sql;

    SET @Sql = N'';
    SELECT @Sql += DropSql FROM #Indexes;
    SELECT @Sql += DropSql FROM #Defaults;
    SELECT @Sql += N'ALTER TABLE dbo.' + QUOTENAME(TableName) + N' ALTER COLUMN ' + QUOTENAME(ColumnName)
        + N' decimal(18,2) ' + Nullability + N';' FROM #Money;
    SELECT @Sql += CreateSql FROM #Defaults;
    SELECT @Sql += CreateSql FROM #Indexes;
    EXEC sys.sp_executesql @Sql;

    SET @Sql = N'';
    SELECT @Sql += REPLACE(REPLACE(N'
        UPDATE #Money SET SumAfter = (SELECT SUM(CAST([{column}] AS decimal(38,2))) FROM dbo.[{table}])
        WHERE TableName = N''{table}'' AND ColumnName = N''{column}'';',
        N'{table}', TableName), N'{column}', ColumnName)
    FROM #Money;
    EXEC sys.sp_executesql @Sql;

    IF EXISTS (SELECT 1 FROM #Money WHERE ISNULL(SumBefore, 0) <> ISNULL(SumAfter, 0))
        RAISERROR(N'A total changed, so everything was put back as it was.', 16, 1);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;

SELECT TableName, ColumnName, N'now decimal(18,2)' AS Result, SumAfter AS Total FROM #Money ORDER BY TableName, ColumnName;
SELECT TableName, ColumnName, Id, OldAmount, NewAmount FROM #Rounded ORDER BY TableName, ColumnName, Id;
DROP TABLE #Rounded, #Defaults, #Indexes, #Money;
