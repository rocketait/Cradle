CREATE TABLE [dbo].[InventoryItems]
(
    [Id]               UNIQUEIDENTIFIER NOT NULL,
    [ContainerId]      UNIQUEIDENTIFIER NOT NULL,
    [ItemDefinitionId] NVARCHAR(64)     NOT NULL,
    [Quantity]         INT              NOT NULL,
    [SlotIndex]        INT              NOT NULL,
    [UpdatedAt]        DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_InventoryItems] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_InventoryItems_InventoryContainers_ContainerId]
        FOREIGN KEY ([ContainerId]) REFERENCES [dbo].[InventoryContainers]([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_InventoryItems_ItemDefinitions_ItemDefinitionId]
        FOREIGN KEY ([ItemDefinitionId]) REFERENCES [dbo].[ItemDefinitions]([Id]) ON DELETE NO ACTION
);
GO

CREATE NONCLUSTERED INDEX [IX_InventoryItems_ContainerId_SlotIndex]
    ON [dbo].[InventoryItems] ([ContainerId] ASC, [SlotIndex] ASC);
GO

CREATE NONCLUSTERED INDEX [IX_InventoryItems_ItemDefinitionId]
    ON [dbo].[InventoryItems] ([ItemDefinitionId] ASC);
GO
