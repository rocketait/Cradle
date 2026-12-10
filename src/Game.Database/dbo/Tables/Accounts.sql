CREATE TABLE [dbo].[Accounts]
(
    [Id]                  UNIQUEIDENTIFIER NOT NULL,
    [DisplayName]         NVARCHAR(64)     NOT NULL,
    [HighestStageReached] NVARCHAR(32)     NOT NULL,
    [IsAdmin]             BIT              NOT NULL CONSTRAINT [DF_Accounts_IsAdmin] DEFAULT (0),
    [CreatedAt]           DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_Accounts] PRIMARY KEY CLUSTERED ([Id] ASC)
);
GO

CREATE UNIQUE NONCLUSTERED INDEX [IX_Accounts_DisplayName]
    ON [dbo].[Accounts] ([DisplayName] ASC);
GO
