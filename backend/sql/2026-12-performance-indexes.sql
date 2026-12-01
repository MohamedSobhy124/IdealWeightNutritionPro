-- Performance indexes for the busiest lookups (cart, notifications, orders, catalogue, reviews, wishlist).
-- Idempotent; the project has no EF migrations (legacy DB), so apply this by hand.
--
-- For each index below the script creates it only when:
--   * the table and every column exist,
--   * no existing index already starts with the same leading column(s), and
--   * no key column is nvarchar(max)/varbinary(max) (those cannot be index keys).
-- Anything skipped is reported with PRINT, so read the Messages output after running it.

SET NOCOUNT ON;

DECLARE @Wanted TABLE (
    TableName  sysname       NOT NULL,
    IndexName  sysname       NOT NULL,
    KeyColumns nvarchar(400) NOT NULL  -- comma-separated, in key order
);

INSERT INTO @Wanted (TableName, IndexName, KeyColumns) VALUES
    ('ShoppingCarts',  'IX_ShoppingCarts_ApplicationUserId',       'ApplicationUserId'),
    ('Notifications',  'IX_Notifications_UserId_IsRead',           'UserId,IsRead'),
    ('orderHeaders',   'IX_orderHeaders_ApplicationUserId_OrderDate', 'ApplicationUserId,OrderDate'),
    ('orderHeaders',   'IX_orderHeaders_PaymentStatus_OrderDate',  'PaymentStatus,OrderDate'),
    ('orderHeaders',   'IX_orderHeaders_OrderDate',                'OrderDate'),
    ('orderDetails',   'IX_orderDetails_OrderHeaderId',            'OrderHeaderId'),
    ('Products',       'IX_Products_IsDeleted_CategryId',          'IsDeleted,CategryId'),
    ('Products',       'IX_Products_SlugEn',                       'SlugEn'),
    ('ProductImages',  'IX_ProductImages_ProductId',               'ProductId'),
    ('ProductVariants','IX_ProductVariants_ProductId',             'ProductId'),
    ('Reviews',        'IX_Reviews_ProductId_IsApproved',          'ProductId,IsApproved'),
    ('Wishlists',      'IX_Wishlists_ApplicationUserId',           'ApplicationUserId');

DECLARE @Table sysname, @Index sysname, @Cols nvarchar(400);
DECLARE wanted CURSOR LOCAL FAST_FORWARD FOR SELECT TableName, IndexName, KeyColumns FROM @Wanted;
OPEN wanted;
FETCH NEXT FROM wanted INTO @Table, @Index, @Cols;

WHILE @@FETCH_STATUS = 0
BEGIN
    DECLARE @ObjectId int = OBJECT_ID(QUOTENAME(@Table));
    DECLARE @Keys TABLE (Ordinal int IDENTITY(1,1), ColumnName sysname);
    DELETE FROM @Keys;
    INSERT INTO @Keys (ColumnName) SELECT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@Cols, ',');
    DECLARE @KeyCount int = (SELECT COUNT(*) FROM @Keys);

    IF @ObjectId IS NULL
        PRINT 'SKIP ' + @Index + ': table ' + @Table + ' not found.';
    ELSE IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = @ObjectId AND name = @Index)
        PRINT 'SKIP ' + @Index + ': already exists.';
    ELSE IF EXISTS (
        SELECT 1 FROM @Keys k
        WHERE NOT EXISTS (SELECT 1 FROM sys.columns c WHERE c.object_id = @ObjectId AND c.name = k.ColumnName))
        PRINT 'SKIP ' + @Index + ': a key column is missing on ' + @Table + '.';
    ELSE IF EXISTS (
        SELECT 1 FROM @Keys k
        JOIN sys.columns c ON c.object_id = @ObjectId AND c.name = k.ColumnName
        WHERE c.max_length = -1)
        PRINT 'SKIP ' + @Index + ': a key column is (n)varchar(max); change its type first if you want this index.';
    ELSE IF EXISTS (
        -- An existing index whose leading key columns already match ours covers these lookups.
        SELECT 1 FROM sys.indexes i
        WHERE i.object_id = @ObjectId
          AND i.type IN (1, 2)
          AND @KeyCount = (
              SELECT COUNT(*) FROM @Keys k
              JOIN sys.index_columns ic
                ON ic.object_id = i.object_id AND ic.index_id = i.index_id
               AND ic.key_ordinal = k.Ordinal
              JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
              WHERE c.name = k.ColumnName))
        PRINT 'SKIP ' + @Index + ': an existing index already starts with (' + @Cols + ').';
    ELSE
    BEGIN
        DECLARE @ColList nvarchar(max) = (
            SELECT STRING_AGG(QUOTENAME(ColumnName), ', ') WITHIN GROUP (ORDER BY Ordinal) FROM @Keys);
        DECLARE @Sql nvarchar(max) =
            N'CREATE NONCLUSTERED INDEX ' + QUOTENAME(@Index) + N' ON ' + QUOTENAME(@Table) + N' (' + @ColList + N');';
        EXEC sys.sp_executesql @Sql;
        PRINT 'CREATED ' + @Index + ' ON ' + @Table + ' (' + @Cols + ').';
    END

    FETCH NEXT FROM wanted INTO @Table, @Index, @Cols;
END

CLOSE wanted;
DEALLOCATE wanted;
GO
