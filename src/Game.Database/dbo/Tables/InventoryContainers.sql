CREATE TABLE [dbo].[InventoryContainers]
(
    [Id]               UNIQUEIDENTIFIER NOT NULL,
    [OwnerCharacterId] UNIQUEIDENTIFIER NULL,
    [ContainerType]    NVARCHAR(32)     NOT NULL,
    [Name]             NVARCHAR(64)     NOT NULL,
    [MaxSlots]         INT              NOT NULL,
    [MaxWeight]        REAL             NOT NULL,
    [MaxItemBulk]      INT              NOT NULL,
    [IsStealable]      BIT              NOT NULL,
    [IsPrivate]        BIT              NOT NULL,
    [IsEquipped]       BIT              NOT NULL,
    [IsFollowing]      BIT              NOT NULL,
    [HaulerProfile]    NVARCHAR(32)     NULL,
    [ExpiresAtUtc]     DATETIME2(7)     NULL,
    [ZoneId]           NVARCHAR(64)     NULL,
    [X]                REAL             NOT NULL,
    [Y]                REAL             NOT NULL,
    [Z]                REAL             NOT NULL,
    [UpdatedAt]        DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_InventoryContainers] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_InventoryContainers_Characters_OwnerCharacterId]
        FOREIGN KEY ([OwnerCharacterId]) REFERENCES [dbo].[Characters]([Id]) ON DELETE CASCADE
);
GO

CREATE NONCLUSTERED INDEX [IX_InventoryContainers_OwnerCharacterId]
    ON [dbo].[InventoryContainers] ([OwnerCharacterId] ASC);
GO

CREATE NONCLUSTERED INDEX [IX_InventoryContainers_ZoneId_ContainerType]
    ON [dbo].[InventoryContainers] ([ZoneId] ASC, [ContainerType] ASC);
GO
