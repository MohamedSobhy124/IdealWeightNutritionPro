-- Stock is held from the moment an order is placed (STK-01), and a variant product's own count
-- follows its variants (STK-03). Run this BEFORE publishing the API that needs it: the version
-- already running ignores the new columns. It can be run more than once.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

IF COL_LENGTH(N'dbo.orderHeaders', N'StockTaken') IS NULL
BEGIN
    BEGIN TRANSACTION;

    -- 1 = this order's goods are out of the stock count, 0 = they were given back,
    -- NULL = an older order: decided by its payment method and status, as before.
    ALTER TABLE [dbo].[orderHeaders] ADD [StockTaken] bit NULL;

    -- Units that were already sold to someone else when this order's payment arrived.
    ALTER TABLE [dbo].[orderDetails] ADD [StockShort] int NOT NULL
        CONSTRAINT [DF_orderDetails_StockShort] DEFAULT 0;

    -- Once: the counts of variant products had drifted away from their variants.
    UPDATE p
    SET [StockQuantity] = v.[Total]
    FROM [dbo].[Products] p
    CROSS APPLY (
        SELECT COALESCE(SUM([StockQuantity]), 0) AS [Total]
        FROM [dbo].[ProductVariants]
        WHERE [ProductId] = p.[Id] AND [IsDeleted] = 0
    ) v
    WHERE p.[ProductType] = 1 AND p.[StockQuantity] <> v.[Total];

    COMMIT TRANSACTION;
END
