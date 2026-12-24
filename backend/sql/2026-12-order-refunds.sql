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
