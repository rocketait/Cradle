CREATE TABLE [dbo].[Characters]
(
    [Id]            UNIQUEIDENTIFIER NOT NULL,
    [AccountId]     UNIQUEIDENTIFIER NOT NULL,
    [Name]          NVARCHAR(64)     NOT NULL,
    [Stage]         NVARCHAR(32)     NOT NULL,
    [ZoneId]        NVARCHAR(64)     NOT NULL,
    [X]             REAL             NOT NULL,
    [Y]             REAL             NOT NULL,
    [CoreAspect]         NVARCHAR(32)     NOT NULL CONSTRAINT [DF_Characters_CoreAspect] DEFAULT (N'Pure'),
    [AttunementAspect]   NVARCHAR(32)     NULL,
    [AttunementProgress] REAL             NOT NULL CONSTRAINT [DF_Characters_AttunementProgress] DEFAULT (0),
    [MadraCurrent]       REAL             NOT NULL CONSTRAINT [DF_Characters_MadraCurrent] DEFAULT (50),
    [MadraMax]      REAL             NOT NULL CONSTRAINT [DF_Characters_MadraMax] DEFAULT (100),
    [CoreDensity]   REAL             NOT NULL CONSTRAINT [DF_Characters_CoreDensity] DEFAULT (0),
    [ChannelHeat]   REAL             NOT NULL CONSTRAINT [DF_Characters_ChannelHeat] DEFAULT (0),
    [ResonanceSeed] INT              NOT NULL CONSTRAINT [DF_Characters_ResonanceSeed] DEFAULT (0),
    [Version]       INT              NOT NULL,
    [CreatedAt]     DATETIME2(7)     NOT NULL,
    [LastSeenAt]    DATETIME2(7)     NOT NULL,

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
