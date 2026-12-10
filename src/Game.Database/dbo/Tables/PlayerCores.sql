CREATE TABLE [dbo].[PlayerCores]
(
    [Id]                        UNIQUEIDENTIFIER NOT NULL,
    [CharacterId]               UNIQUEIDENTIFIER NOT NULL,
    [CoreIndex]                 INT              NOT NULL,
    [Name]                      NVARCHAR(64)     NOT NULL,
    [AspectCompositionJson]     NVARCHAR(512)    NOT NULL CONSTRAINT [DF_PlayerCores_AspectCompositionJson] DEFAULT (N'{"Pure":1}'),
    [ActiveCyclingTechnique]    NVARCHAR(32)     NOT NULL CONSTRAINT [DF_PlayerCores_ActiveCyclingTechnique] DEFAULT (N'Balanced'),
    [TargetPurifyAspect]        NVARCHAR(32)     NULL,
    [TargetAspectRatioJson]     NVARCHAR(512)    NULL,
    [MadraCurrent]              REAL             NOT NULL CONSTRAINT [DF_PlayerCores_MadraCurrent] DEFAULT (50),
    [MadraMax]                  REAL             NOT NULL CONSTRAINT [DF_PlayerCores_MadraMax] DEFAULT (100),
    [CoreDensity]               REAL             NOT NULL CONSTRAINT [DF_PlayerCores_CoreDensity] DEFAULT (0),
    [CoreSwingThreshold]        REAL             NOT NULL CONSTRAINT [DF_PlayerCores_CoreSwingThreshold] DEFAULT (0.5),
    [OverchargeLimitRatio]      REAL             NOT NULL CONSTRAINT [DF_PlayerCores_OverchargeLimitRatio] DEFAULT (1.25),
    [UnderchargeLimitRatio]     REAL             NOT NULL CONSTRAINT [DF_PlayerCores_UnderchargeLimitRatio] DEFAULT (0.25),
    [MadraRegenRate]            REAL             NOT NULL CONSTRAINT [DF_PlayerCores_MadraRegenRate] DEFAULT (1.4),
    [CycleEfficiencyMultiplier] REAL             NOT NULL CONSTRAINT [DF_PlayerCores_CycleEfficiencyMultiplier] DEFAULT (1),
    [FocusEfficiencyMultiplier] REAL             NOT NULL CONSTRAINT [DF_PlayerCores_FocusEfficiencyMultiplier] DEFAULT (1),
    [CoreGrowthMultiplier]      REAL             NOT NULL CONSTRAINT [DF_PlayerCores_CoreGrowthMultiplier] DEFAULT (1),
    [OverchargeFatigue]         REAL             NOT NULL CONSTRAINT [DF_PlayerCores_OverchargeFatigue] DEFAULT (0),
    [UnderchargeFatigue]        REAL             NOT NULL CONSTRAINT [DF_PlayerCores_UnderchargeFatigue] DEFAULT (0),
    [CreatedAt]                 DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_PlayerCores] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_PlayerCores_Characters_CharacterId]
        FOREIGN KEY ([CharacterId]) REFERENCES [dbo].[Characters] ([Id])
        ON DELETE CASCADE
);
GO

CREATE UNIQUE NONCLUSTERED INDEX [IX_PlayerCores_CharacterId_CoreIndex]
    ON [dbo].[PlayerCores] ([CharacterId] ASC, [CoreIndex] ASC);
GO
