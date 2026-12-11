CREATE TABLE [dbo].[AuraSources]
(
    [Id]              UNIQUEIDENTIFIER NOT NULL,
    [ZoneId]          NVARCHAR(64)     NOT NULL,
    [Name]            NVARCHAR(80)     NOT NULL,
    [SourceKind]      NVARCHAR(32)     NOT NULL CONSTRAINT [DF_AuraSources_SourceKind] DEFAULT (N'Landmark'),
    [X]               REAL             NOT NULL,
    [Y]               REAL             NOT NULL,
    [Z]               REAL             NOT NULL CONSTRAINT [DF_AuraSources_Z] DEFAULT (0),
    [Aspect]          NVARCHAR(32)     NOT NULL,
    [SecondaryAspect] NVARCHAR(32)     NULL,
    [SecondaryRatio]  REAL             NOT NULL CONSTRAINT [DF_AuraSources_SecondaryRatio] DEFAULT (0),
    [PeakDensity]     REAL             NOT NULL CONSTRAINT [DF_AuraSources_PeakDensity] DEFAULT (1),
    [PeakAmount]      REAL             NOT NULL CONSTRAINT [DF_AuraSources_PeakAmount] DEFAULT (1500),
    [Radius]          REAL             NOT NULL CONSTRAINT [DF_AuraSources_Radius] DEFAULT (6.5),
    [RegenPerSecond]  REAL             NOT NULL CONSTRAINT [DF_AuraSources_RegenPerSecond] DEFAULT (0),
    [IsActive]        BIT              NOT NULL CONSTRAINT [DF_AuraSources_IsActive] DEFAULT (1),
    [UpdatedAt]       DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_AuraSources] PRIMARY KEY CLUSTERED ([Id] ASC)
);
GO

CREATE NONCLUSTERED INDEX [IX_AuraSources_ZoneId_IsActive]
    ON [dbo].[AuraSources] ([ZoneId] ASC, [IsActive] ASC);
GO
