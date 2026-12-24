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
