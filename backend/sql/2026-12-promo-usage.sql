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
