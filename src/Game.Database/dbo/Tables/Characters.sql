CREATE TABLE [dbo].[Characters]
(
    [Id]         UNIQUEIDENTIFIER NOT NULL,
    [AccountId]  UNIQUEIDENTIFIER NOT NULL,
    [Name]       NVARCHAR(64)     NOT NULL,
    [Stage]      NVARCHAR(32)     NOT NULL,
    [ZoneId]     NVARCHAR(64)     NOT NULL,
    [X]          REAL             NOT NULL,
    [Y]          REAL             NOT NULL,
    [Version]    INT              NOT NULL,
    [CreatedAt]  DATETIME2(7)     NOT NULL,
    [LastSeenAt] DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_Characters] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_Characters_Accounts_AccountId]
        FOREIGN KEY ([AccountId]) REFERENCES [dbo].[Accounts] ([Id])
        ON DELETE CASCADE
);
GO

CREATE NONCLUSTERED INDEX [IX_Characters_AccountId]
    ON [dbo].[Characters] ([AccountId] ASC);
GO

CREATE UNIQUE NONCLUSTERED INDEX [IX_Characters_Name]
    ON [dbo].[Characters] ([Name] ASC);
GO
