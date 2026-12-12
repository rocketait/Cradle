CREATE TABLE [dbo].[ItemDefinitions]
(
    [Id]                  NVARCHAR(64)  NOT NULL,
    [Name]                NVARCHAR(80)  NOT NULL,
    [Description]         NVARCHAR(256) NOT NULL,
    [Category]            NVARCHAR(32)  NOT NULL,
    [SizeCategory]        NVARCHAR(16)  NOT NULL,
    [Bulk]                INT           NOT NULL,
    [Weight]              REAL          NOT NULL,
    [MaxStack]            INT           NOT NULL,
    [HealHealth]          REAL          NOT NULL CONSTRAINT [DF_ItemDefinitions_HealHealth] DEFAULT (0),
    [RestoreMadra]        REAL          NOT NULL CONSTRAINT [DF_ItemDefinitions_RestoreMadra] DEFAULT (0),
    [EmittedAuraAspect]   NVARCHAR(32)  NULL,
    [EmittedAuraStrength] REAL          NOT NULL CONSTRAINT [DF_ItemDefinitions_EmittedAuraStrength] DEFAULT (0),
    [IconGlyph]           NVARCHAR(16)  NOT NULL,
    [ColorHex]            NVARCHAR(16)  NOT NULL,
    [ActionsJson]         NVARCHAR(MAX) NULL,
    [EquipSlot]           NVARCHAR(16)  NULL,

    CONSTRAINT [PK_ItemDefinitions] PRIMARY KEY CLUSTERED ([Id] ASC)
);
GO
