CREATE TABLE [dbo].[Characters]
(
    [Id]            UNIQUEIDENTIFIER NOT NULL,
    [AccountId]     UNIQUEIDENTIFIER NOT NULL,
    [Name]          NVARCHAR(64)     NOT NULL,
    [Stage]         NVARCHAR(32)     NOT NULL,
    [ZoneId]        NVARCHAR(64)     NOT NULL,
    [X]             REAL             NOT NULL,
    [Y]             REAL             NOT NULL,
    [Z]             REAL             NOT NULL CONSTRAINT [DF_Characters_Z] DEFAULT (0),
    [Health]        REAL             NOT NULL CONSTRAINT [DF_Characters_Health] DEFAULT (100),
    [MaxHealth]     REAL             NOT NULL CONSTRAINT [DF_Characters_MaxHealth] DEFAULT (100),
    [Hunger]        REAL             NOT NULL CONSTRAINT [DF_Characters_Hunger] DEFAULT (100),
    [MaxHunger]     REAL             NOT NULL CONSTRAINT [DF_Characters_MaxHunger] DEFAULT (100),
    [Thirst]        REAL             NOT NULL CONSTRAINT [DF_Characters_Thirst] DEFAULT (100),
    [MaxThirst]     REAL             NOT NULL CONSTRAINT [DF_Characters_MaxThirst] DEFAULT (100),
    [CoreAspect]         NVARCHAR(32)     NOT NULL CONSTRAINT [DF_Characters_CoreAspect] DEFAULT (N'Pure'),
    [AttunementAspect]   NVARCHAR(32)     NULL,
    [AttunementProgress] REAL             NOT NULL CONSTRAINT [DF_Characters_AttunementProgress] DEFAULT (0),
    [MadraCurrent]       REAL             NOT NULL CONSTRAINT [DF_Characters_MadraCurrent] DEFAULT (50),
    [MadraMax]      REAL             NOT NULL CONSTRAINT [DF_Characters_MadraMax] DEFAULT (100),
    [CoreDensity]   REAL             NOT NULL CONSTRAINT [DF_Characters_CoreDensity] DEFAULT (0),
    [ChannelHeat]   REAL             NOT NULL CONSTRAINT [DF_Characters_ChannelHeat] DEFAULT (0),
    [ResonanceSeed] INT              NOT NULL CONSTRAINT [DF_Characters_ResonanceSeed] DEFAULT (0),
    [ClanId]        NVARCHAR(32)     NOT NULL CONSTRAINT [DF_Characters_ClanId] DEFAULT (N'clanless'),
    [SchoolId]      NVARCHAR(32)     NULL,
    [FactionReputationJson] NVARCHAR(4000) NOT NULL CONSTRAINT [DF_Characters_FactionReputationJson] DEFAULT (N'{}'),
    [UnlockedTeachIdsJson]  NVARCHAR(4000) NOT NULL CONSTRAINT [DF_Characters_UnlockedTeachIdsJson] DEFAULT (N'[]'),
    [CoreSwingThreshold]        REAL NOT NULL CONSTRAINT [DF_Characters_CoreSwingThreshold] DEFAULT (0.5),
    [OverchargeLimitRatio]      REAL NOT NULL CONSTRAINT [DF_Characters_OverchargeLimitRatio] DEFAULT (1.25),
    [UnderchargeLimitRatio]     REAL NOT NULL CONSTRAINT [DF_Characters_UnderchargeLimitRatio] DEFAULT (0.25),
    [MadraRegenRate]            REAL NOT NULL CONSTRAINT [DF_Characters_MadraRegenRate] DEFAULT (1.4),
    [CycleEfficiencyMultiplier] REAL NOT NULL CONSTRAINT [DF_Characters_CycleEfficiencyMultiplier] DEFAULT (1),
    [FocusEfficiencyMultiplier] REAL NOT NULL CONSTRAINT [DF_Characters_FocusEfficiencyMultiplier] DEFAULT (1),
    [ChannelStrainMultiplier]   REAL NOT NULL CONSTRAINT [DF_Characters_ChannelStrainMultiplier] DEFAULT (1),
    [ChannelRecoveryRate]       REAL NOT NULL CONSTRAINT [DF_Characters_ChannelRecoveryRate] DEFAULT (22),
    [CoreGrowthMultiplier]      REAL NOT NULL CONSTRAINT [DF_Characters_CoreGrowthMultiplier] DEFAULT (1),
    [OverchargeFatigue]         REAL NOT NULL CONSTRAINT [DF_Characters_OverchargeFatigue] DEFAULT (0),
    [UnderchargeFatigue]        REAL NOT NULL CONSTRAINT [DF_Characters_UnderchargeFatigue] DEFAULT (0),
    [ActiveCoreId]              UNIQUEIDENTIFIER NULL,
    [CoreSplitRetentionRatio]   REAL NOT NULL CONSTRAINT [DF_Characters_CoreSplitRetentionRatio] DEFAULT (0.4),
    [CoreSwitchStrainCost]      REAL NOT NULL CONSTRAINT [DF_Characters_CoreSwitchStrainCost] DEFAULT (14),
    [DiscoveredRecipesJson] NVARCHAR(4000) NOT NULL CONSTRAINT [DF_Characters_DiscoveredRecipesJson] DEFAULT (N'[]'),
    [DiscoveredTechniqueIdsJson] NVARCHAR(4000) NOT NULL CONSTRAINT [DF_Characters_DiscoveredTechniqueIdsJson] DEFAULT (N'[]'),
    [DiscoveredRuneIdsJson] NVARCHAR(4000) NOT NULL CONSTRAINT [DF_Characters_DiscoveredRuneIdsJson] DEFAULT (N'[]'),
    [DiscoveredCyclingIdsJson] NVARCHAR(4000) NOT NULL CONSTRAINT [DF_Characters_DiscoveredCyclingIdsJson] DEFAULT (N'[]'),
    [QuestProgressJson] NVARCHAR(4000) NOT NULL CONSTRAINT [DF_Characters_QuestProgressJson] DEFAULT (N'[]'),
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
