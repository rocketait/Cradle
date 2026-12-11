CREATE TABLE [dbo].[PlayerTechniques]
(
    [Id]              UNIQUEIDENTIFIER NOT NULL,
    [CharacterId]     UNIQUEIDENTIFIER NOT NULL,
    [CoreId]          UNIQUEIDENTIFIER NOT NULL,
    [SlotIndex]       INT              NOT NULL,
    [Name]            NVARCHAR(64)     NOT NULL,
    [TechniqueType]   NVARCHAR(24)     NOT NULL,
    [Aspect]          NVARCHAR(32)     NOT NULL,
    [EnforcerTarget]  NVARCHAR(24)     NOT NULL,
    [ForgerShape]     NVARCHAR(24)     NOT NULL,
    [PathPointsJson]  NVARCHAR(4000)   NOT NULL,
    [ResonanceScore]  REAL             NOT NULL,
    [BindingMastery]  REAL             NOT NULL,
    [MadraCost]       REAL             NOT NULL,
    [StrainCost]      REAL             NOT NULL,
    [PowerMultiplier] REAL             NOT NULL,
    [CreatedAt]       DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_PlayerTechniques] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_PlayerTechniques_Characters_CharacterId]
        FOREIGN KEY ([CharacterId]) REFERENCES [dbo].[Characters] ([Id])
        ON DELETE CASCADE
);
GO

CREATE NONCLUSTERED INDEX [IX_PlayerTechniques_CharacterId_CoreId_SlotIndex]
    ON [dbo].[PlayerTechniques] ([CharacterId] ASC, [CoreId] ASC, [SlotIndex] ASC);
GO
