-- All seven database scripts the new API needs, in order (docs/RELEASE-CHECKLIST.md). MAKE A BACKUP FIRST.
-- Run the whole file on the live database. It can run more than once, and the old shop keeps working.
-- The last part answers with one row per script: every row must say OK.

-- ===== 2026-12-order-refunds.sql =====
-- One row per refund attempt (PAY-02), plus the refunds already made, read from the order history.
-- The API runs this file at startup. It can also be run by hand, and more than once.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.OrderRefunds', N'U') IS NULL
BEGIN
    BEGIN TRANSACTION;

    CREATE TABLE [dbo].[OrderRefunds] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_OrderRefunds] PRIMARY KEY,
        [OrderHeaderId] int NOT NULL,
        [ReturnRequestId] int NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [RecordedOnly] bit NOT NULL,
        [Restock] bit NOT NULL,
        [GatewayRefundId] nvarchar(200) NULL,
        [Reason] nvarchar(500) NULL,
        [Note] nvarchar(500) NULL,
        [RequestKey] nvarchar(64) NULL,
        [CreatedByUserId] nvarchar(450) NULL,
        [CreatedByEmail] nvarchar(256) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CompletedAt] datetime2 NULL,
        CONSTRAINT [FK_OrderRefunds_OrderHeaders_OrderHeaderId] FOREIGN KEY ([OrderHeaderId])
            REFERENCES [dbo].[OrderHeaders] ([Id])
    );

    CREATE INDEX [IX_OrderRefunds_OrderHeaderId] ON [dbo].[OrderRefunds] ([OrderHeaderId]);

    -- Only one refund per order can be in progress.
    CREATE UNIQUE INDEX [IX_OrderRefunds_Open] ON [dbo].[OrderRefunds] ([OrderHeaderId])
        WHERE [Status] IN (N'Processing', N'NeedsCheck');

    -- The same click sent twice is one refund. A failed one may be tried again.
    CREATE UNIQUE INDEX [IX_OrderRefunds_RequestKey] ON [dbo].[OrderRefunds] ([OrderHeaderId], [RequestKey])
        WHERE [RequestKey] IS NOT NULL AND [Status] <> N'Failed';

    -- "Amount: AED 300.00, Reason: x" (this API) and "Amount: $1,300.00, Full: ..." (the old shop).
    INSERT INTO [dbo].[OrderRefunds]
        ([OrderHeaderId], [Amount], [Status], [RecordedOnly], [Restock], [Reason], [CreatedByUserId], [CreatedByEmail], [CreatedAt], [CompletedAt])
    SELECT l.[OrderHeaderId], v.[Amount], N'Succeeded', 0, 0, N'Imported from the order history',
           l.[PerformedByUserId], l.[PerformedByUserEmail], l.[ActionDate], l.[ActionDate]
    FROM [dbo].[OrderAuditLogs] l
    JOIN [dbo].[OrderHeaders] o ON o.[Id] = l.[OrderHeaderId]
    CROSS APPLY (SELECT SUBSTRING(l.[ActionDetails], CHARINDEX(N'Amount:', l.[ActionDetails]) + 7, 60) AS [Tail]) t
    CROSS APPLY (SELECT SUBSTRING(t.[Tail], PATINDEX(N'%[0-9]%', t.[Tail]), 60) + N' ' AS [FromDigit]) d
    CROSS APPLY (SELECT LEFT(d.[FromDigit], PATINDEX(N'%[^0-9.,]%', d.[FromDigit]) - 1) AS [Digits]) n
    CROSS APPLY (SELECT TRY_CONVERT(decimal(18,2), REPLACE(n.[Digits], N',', N'')) AS [Amount]) v
    WHERE l.[Action] IN (N'Refund Order', N'OrderRefunded')
      AND CHARINDEX(N'Amount:', l.[ActionDetails]) > 0
      AND o.[PaymentStatus] IN (N'PartiallyRefunded', N'Refunded')
      AND v.[Amount] > 0;

    COMMIT TRANSACTION;
END
GO

-- ===== 2026-12-stock-reservation.sql =====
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
GO

-- ===== 2026-12-payment-references.sql =====
-- Payment checks (PAY-05, PAY-06) and card refunds (SUS-03): remembers which payment at the gateway
-- belongs to which order or service purchase, and when staff were told about an unclear payment.
-- Run this BEFORE publishing the API that needs it: the version already running ignores the new
-- columns. It can be run more than once.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

IF COL_LENGTH(N'dbo.orderHeaders', N'GatewayOrderId') IS NULL
BEGIN
    BEGIN TRANSACTION;

    -- Geidea's own order id. Older orders get it when they are refunded.
    ALTER TABLE [dbo].[orderHeaders] ADD
        [GatewayOrderId] nvarchar(100) NULL,
        [PaymentCheckAlertAt] datetime2 NULL;

    -- GatewayReference: the number sent to the gateway. NULL = an older purchase, which used its id.
    ALTER TABLE [dbo].[ServicePurchases] ADD
        [GatewayReference] nvarchar(50) NULL,
        [GatewayOrderId] nvarchar(100) NULL,
        [PaymentCheckAlertAt] datetime2 NULL;

    COMMIT TRANSACTION;
END
GO

-- ===== 2026-12-promo-usage.sql =====
-- Offers and promo codes (PAY-08, PAY-09, PAY-19, ADM-05): a promo code use can belong to a guest
-- (by email) and to a service purchase, and an offer runs until the end of its last day.
-- Run this BEFORE publishing the API that needs it: the version already running ignores the new
-- columns. It can be run more than once.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

IF COL_LENGTH(N'dbo.PromoCodeUsages', N'Email') IS NULL
BEGIN
    BEGIN TRANSACTION;

    -- UserId is empty for a guest. OrderId is empty when the code was used on a service.
    ALTER TABLE [dbo].[PromoCodeUsages] ALTER COLUMN [UserId] nvarchar(450) NULL;
    ALTER TABLE [dbo].[PromoCodeUsages] ALTER COLUMN [OrderId] int NULL;
    ALTER TABLE [dbo].[PromoCodeUsages] ADD
        [Email] nvarchar(256) NULL,
        [ServicePurchaseId] int NULL
            CONSTRAINT [FK_PromoCodeUsages_ServicePurchases_ServicePurchaseId]
            REFERENCES [dbo].[ServicePurchases] ([Id]);

    ALTER TABLE [dbo].[ServicePurchases] ADD
        [PromoCodeId] int NULL,
        [PromoCodeText] nvarchar(50) NULL;

    EXEC(N'CREATE INDEX [IX_PromoCodeUsages_PromoCodeId_Email] ON [dbo].[PromoCodeUsages] ([PromoCodeId], [Email]);');
    EXEC(N'CREATE INDEX [IX_PromoCodeUsages_ServicePurchaseId] ON [dbo].[PromoCodeUsages] ([ServicePurchaseId]);');

    COMMIT TRANSACTION;
END

-- The admin forms saved the last day as 00:00, so an offer stopped when that day began. This moves
-- the end of offers that are still to come, or that end today (UAE time), to 23:59:59 of that day.
-- Offers that ended before today are not touched.
DECLARE @today datetime2 = CAST(CAST(DATEADD(hour, 4, SYSUTCDATETIME()) AS date) AS datetime2);

UPDATE [dbo].[PromoCodes] SET [EndDate] = DATEADD(second, 86399, [EndDate])
WHERE [EndDate] >= @today AND CAST([EndDate] AS time) = '00:00:00';
UPDATE [dbo].[FlashSales] SET [EndDate] = DATEADD(second, 86399, [EndDate])
WHERE [EndDate] >= @today AND CAST([EndDate] AS time) = '00:00:00';
UPDATE [dbo].[ComboOffers] SET [EndDate] = DATEADD(second, 86399, [EndDate])
WHERE [EndDate] >= @today AND CAST([EndDate] AS time) = '00:00:00';
UPDATE [dbo].[ServiceOffers] SET [EndDate] = DATEADD(second, 86399, [EndDate])
WHERE [EndDate] >= @today AND CAST([EndDate] AS time) = '00:00:00';
GO

-- ===== 2026-12-checkout-key.sql =====
-- Checkout (CUS-05): a one-time key from the checkout page, so the same order sent twice (a slow
-- connection, two tabs, a repeated click) is placed once.
-- Run this BEFORE publishing the API that needs it: the version already running ignores the new
-- column. It can be run more than once.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

IF COL_LENGTH(N'dbo.orderHeaders', N'CheckoutKey') IS NULL
BEGIN
    BEGIN TRANSACTION;

    ALTER TABLE [dbo].[orderHeaders] ADD [CheckoutKey] nvarchar(64) NULL;

    -- Older orders have no key and are left out of the index.
    EXEC(N'CREATE UNIQUE INDEX [IX_orderHeaders_CheckoutKey] ON [dbo].[orderHeaders] ([CheckoutKey]) WHERE [CheckoutKey] IS NOT NULL;');

    COMMIT TRANSACTION;
END
GO

-- ===== 2026-12-return-window.sql =====
-- Returns (PAY-13, PAY-14): when each order was delivered, so the 14 days start at delivery.
-- Run this BEFORE publishing the API that needs it: the version already running ignores the new
-- column. It can be run more than once.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

IF COL_LENGTH(N'dbo.orderHeaders', N'DeliveredDate') IS NULL
BEGIN
    BEGIN TRANSACTION;

    ALTER TABLE [dbo].[orderHeaders] ADD [DeliveredDate] datetime2 NULL;

    -- Orders delivered before: the date is in the order history. Without one, the 14 days keep
    -- counting from the shipping date.
    EXEC(N'
        UPDATE o SET [DeliveredDate] = d.[ActionDate]
        FROM [dbo].[orderHeaders] o
        JOIN (
            SELECT [OrderHeaderId], MIN([ActionDate]) AS [ActionDate]
            FROM [dbo].[OrderAuditLogs]
            WHERE [NewOrderStatus] = N''Delivered'' AND ISNULL([OldOrderStatus], N'''') <> N''Delivered''
            GROUP BY [OrderHeaderId]
        ) d ON d.[OrderHeaderId] = o.[Id];');

    -- Until now a rejected return left its order at "ReturnRequested" for good. Give those orders
    -- back the last status staff set.
    UPDATE o SET [OrderStatus] = ISNULL((
            SELECT TOP (1) l.[NewOrderStatus]
            FROM [dbo].[OrderAuditLogs] l
            WHERE l.[OrderHeaderId] = o.[Id]
              AND l.[NewOrderStatus] IN (N'Shipped', N'OutForDelivery', N'Delivered')
            ORDER BY l.[Id] DESC), N'Delivered')
    FROM [dbo].[orderHeaders] o
    WHERE o.[OrderStatus] = N'ReturnRequested'
      AND EXISTS (SELECT 1 FROM [dbo].[ReturnRequests] r
                  WHERE r.[OrderHeaderId] = o.[Id] AND r.[Status] = N'Rejected')
      AND NOT EXISTS (SELECT 1 FROM [dbo].[ReturnRequests] r
                      WHERE r.[OrderHeaderId] = o.[Id] AND r.[Status] IN (N'Pending', N'Approved', N'Processing'));

    COMMIT TRANSACTION;
END
GO

-- ===== 2026-12-live-chat.sql =====
-- Live chat between customers and staff: one row per customer's chat, and one per message.
-- Run this BEFORE publishing the API that needs it: the version already running ignores the new tables.
-- It changes no existing table and can be run more than once. All times are UTC.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.ChatConversations', N'U') IS NULL
BEGIN
    BEGIN TRANSACTION;

    CREATE TABLE [dbo].[ChatConversations] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_ChatConversations] PRIMARY KEY,
        [UserId] nvarchar(450) NULL,
        [GuestKeyHash] nvarchar(64) NULL,
        [CustomerName] nvarchar(100) NOT NULL,
        [Email] nvarchar(256) NULL,
        [Phone] nvarchar(30) NULL,
        [IsClosed] bit NOT NULL,
        [AnsweredBy] nvarchar(100) NULL,
        [Language] nvarchar(2) NOT NULL,
        [Page] nvarchar(300) NULL,
        [CreatedAt] datetime2 NOT NULL,
        [LastMessageAt] datetime2 NOT NULL,
        [CustomerReadId] int NOT NULL,
        [StaffReadId] int NOT NULL,
        [EmailedId] int NOT NULL
    );

    -- One chat per account, and one per guest key.
    CREATE UNIQUE INDEX [IX_ChatConversations_UserId] ON [dbo].[ChatConversations] ([UserId]) WHERE [UserId] IS NOT NULL;
    CREATE UNIQUE INDEX [IX_ChatConversations_GuestKeyHash] ON [dbo].[ChatConversations] ([GuestKeyHash]) WHERE [GuestKeyHash] IS NOT NULL;
    CREATE INDEX [IX_ChatConversations_LastMessageAt] ON [dbo].[ChatConversations] ([LastMessageAt]);

    CREATE TABLE [dbo].[ChatMessages] (
        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_ChatMessages] PRIMARY KEY,
        [ConversationId] int NOT NULL,
        [FromStaff] bit NOT NULL,
        [StaffUserId] nvarchar(450) NULL,
        [StaffName] nvarchar(100) NULL,
        [Text] nvarchar(1000) NOT NULL,
        [ClientId] nvarchar(64) NOT NULL,
        [SentAt] datetime2 NOT NULL,
        CONSTRAINT [FK_ChatMessages_ChatConversations_ConversationId] FOREIGN KEY ([ConversationId])
            REFERENCES [dbo].[ChatConversations] ([Id]) ON DELETE CASCADE
    );

    CREATE INDEX [IX_ChatMessages_ConversationId_Id] ON [dbo].[ChatMessages] ([ConversationId], [Id]);

    -- The same message sent again after a lost answer is stored once.
    CREATE UNIQUE INDEX [IX_ChatMessages_ConversationId_ClientId] ON [dbo].[ChatMessages] ([ConversationId], [ClientId]);

    COMMIT TRANSACTION;
END
GO

SELECT N'order-refunds' AS [Script], CASE WHEN OBJECT_ID(N'dbo.OrderRefunds', N'U') IS NULL THEN N'MISSING' ELSE N'OK' END AS [Result]
UNION ALL
SELECT N'stock-reservation' AS [Script], CASE WHEN COL_LENGTH(N'dbo.orderHeaders', N'StockTaken') IS NULL THEN N'MISSING' ELSE N'OK' END AS [Result]
UNION ALL
SELECT N'payment-references' AS [Script], CASE WHEN COL_LENGTH(N'dbo.orderHeaders', N'GatewayOrderId') IS NULL THEN N'MISSING' ELSE N'OK' END AS [Result]
UNION ALL
SELECT N'promo-usage' AS [Script], CASE WHEN COL_LENGTH(N'dbo.PromoCodeUsages', N'Email') IS NULL THEN N'MISSING' ELSE N'OK' END AS [Result]
UNION ALL
SELECT N'checkout-key' AS [Script], CASE WHEN COL_LENGTH(N'dbo.orderHeaders', N'CheckoutKey') IS NULL THEN N'MISSING' ELSE N'OK' END AS [Result]
UNION ALL
SELECT N'return-window' AS [Script], CASE WHEN COL_LENGTH(N'dbo.orderHeaders', N'DeliveredDate') IS NULL THEN N'MISSING' ELSE N'OK' END AS [Result]
UNION ALL
SELECT N'live-chat' AS [Script], CASE WHEN OBJECT_ID(N'dbo.ChatMessages', N'U') IS NULL THEN N'MISSING' ELSE N'OK' END AS [Result];
GO
