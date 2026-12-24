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
