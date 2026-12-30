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
