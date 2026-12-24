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
