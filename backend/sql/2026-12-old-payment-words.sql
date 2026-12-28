-- Gives old orders a payment status that the shop knows (PAY-30). The "recheck payment" button of the
-- old site stored the gateway's own word in ten orders of December 2025 and January 2026.
--
-- BEFORE YOU RUN IT: look up 24, 25, 34 and 36 in the Tabby dashboard. Tabby says "CLOSED" both for a
-- payment it took and for one that was closed without taking money. If one is "cancelled" there, put --
-- in front of its line below and cancel the order in the new admin.
--
-- 116 AND 124 ARE NOT CHANGED YET. Tamara only "approved" them. That is not paid: Tamara drops such an
-- order when the shop does not authorise it within 72 hours. Look both up in the Tamara dashboard.
--   Authorised or captured:            remove the -- in front of their line below, and run this file (again).
--   Refunded:                          the same, but first change N'Paid' to N'Refunded' in that line.
--   Not listed, expired or cancelled:  change nothing here. Cancel the order in the new admin.
--
-- RUN THIS BY HAND on the live database. The API never runs it. The best moment is after the new
-- version is published: the old button can store such a word again. It works before that too, because
-- the old site knows the new statuses as well.
-- Make a backup first, then run the whole file at once. It changes everything or nothing, and running
-- it again does no harm.
--
-- Only the payment status changes, and only while an order still has the word in this list. The order
-- status stays as it is. Every change is added to the history of the order.
--
-- AFTERWARDS
--   24, 25, 34, 36, 136, 137 and 164 are under "Ready to process". If the customer got the goods long
--   ago, press "Force complete" instead of shipping them again. To close 111, press "Force cancel".
--   Stock count, to correct by hand:
--     136, 137: the old site most likely never took their goods out. Shipping one does not lower the
--     count, and cancelling or refunding one adds goods that were never taken off.
--     116, 124, and an order you cancel because Tabby cancelled it: the old site most likely did take
--     their goods out, and cancelling them does not bring them back.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

DECLARE @Words TABLE (
    OrderId int NOT NULL PRIMARY KEY,
    Gateway nvarchar(20) NOT NULL,
    OldWord nvarchar(50) NOT NULL,
    NewStatus nvarchar(50) NOT NULL);
--                    order  gateway     word now           new payment status
INSERT @Words VALUES (24,  N'Tabby',  N'CLOSED',         N'Paid');
INSERT @Words VALUES (25,  N'Tabby',  N'CLOSED',         N'Paid');
INSERT @Words VALUES (34,  N'Tabby',  N'CLOSED',         N'Paid');
INSERT @Words VALUES (36,  N'Tabby',  N'CLOSED',         N'Paid');
INSERT @Words VALUES (111, N'Tamara', N'fully_refunded', N'Refunded');
INSERT @Words VALUES (136, N'Tamara', N'authorised',     N'Paid');
INSERT @Words VALUES (137, N'Tamara', N'authorised',     N'Paid');
INSERT @Words VALUES (164, N'Geidea', N'Success',        N'Paid');
-- INSERT @Words VALUES (116, N'Tamara', N'approved',    N'Paid');
-- INSERT @Words VALUES (124, N'Tamara', N'approved',    N'Paid');

DECLARE @Changed TABLE (OrderId int NOT NULL);
-- The order history is kept in UAE time.
DECLARE @now datetime2 = DATEADD(hour, 4, SYSUTCDATETIME());

BEGIN TRANSACTION;

-- The words must match exactly, capitals included.
UPDATE o SET [PaymentStatus] = w.NewStatus
OUTPUT inserted.[Id] INTO @Changed (OrderId)
FROM [dbo].[orderHeaders] o
JOIN @Words w ON w.OrderId = o.[Id]
    AND w.Gateway = o.[PaymentMethod] COLLATE Latin1_General_BIN2
    AND w.OldWord = o.[PaymentStatus] COLLATE Latin1_General_BIN2;

INSERT INTO [dbo].[OrderAuditLogs]
    ([OrderHeaderId], [Action], [ActionDetails], [OldPaymentStatus], [NewPaymentStatus], [ActionDate], [CreatedDate], [IsDeleted])
SELECT w.OrderId, N'Payment Status Corrected',
       w.Gateway + N' calls this payment "' + w.OldWord + N'". Corrected with 2026-12-old-payment-words.sql.',
       w.OldWord, w.NewStatus, @now, @now, 0
FROM @Changed c
JOIN @Words w ON w.OrderId = c.OrderId;

COMMIT TRANSACTION;

-- 1. What happened to the orders in the list.
SELECT w.OrderId AS [Order], w.Gateway, CAST(o.[OrderTotal] AS decimal(18,2)) AS [Amount],
    o.[OrderStatus] AS [Order status], o.[PaymentStatus] AS [Payment status],
    CASE
        WHEN c.OrderId IS NOT NULL THEN N'Changed. It was "' + w.OldWord + N'".'
        WHEN o.[Id] IS NULL THEN N'Not found.'
        WHEN o.[PaymentStatus] = w.NewStatus THEN N'Nothing to do.'
        ELSE N'Left alone: its gateway or payment status is not the one in the list.'
    END AS [Result]
FROM @Words w
LEFT JOIN [dbo].[orderHeaders] o ON o.[Id] = w.OrderId
LEFT JOIN @Changed c ON c.OrderId = w.OrderId
ORDER BY w.OrderId;

-- 2. Orders that still have a payment status the new version does not know: 116 and 124 until you have
--    looked them up, and any order this file does not mention.
SELECT o.[Id] AS [Not changed], o.[PaymentMethod] AS [Gateway], o.[PaymentStatus] AS [Unknown payment status],
    o.[OrderStatus] AS [Order status], CAST(o.[OrderTotal] AS decimal(18,2)) AS [Amount]
FROM [dbo].[orderHeaders] o
WHERE o.[PaymentStatus] <> N''
    AND o.[PaymentStatus] COLLATE Latin1_General_BIN2 NOT IN (
        N'Pending', N'Paid', N'ApprovedForDelayedPayment', N'Authorized',
        N'Cancelled', N'Rejected', N'Refunded', N'PartiallyRefunded')
ORDER BY o.[Id];
