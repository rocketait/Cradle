CREATE TABLE [dbo].[WorldTiles]
(
    [Id]        UNIQUEIDENTIFIER NOT NULL,
    [ZoneId]    NVARCHAR(64)     NOT NULL,
    [TileX]     INT              NOT NULL,
    [TileY]     INT              NOT NULL,
    [Z]         REAL             NOT NULL CONSTRAINT [DF_WorldTiles_Z] DEFAULT (0),
    [TileType]  NVARCHAR(32)     NOT NULL,
    [Health]    REAL             NOT NULL CONSTRAINT [DF_WorldTiles_Health] DEFAULT (180),
    [MaxHealth] REAL             NOT NULL CONSTRAINT [DF_WorldTiles_MaxHealth] DEFAULT (180),
    [UpdatedAt] DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_WorldTiles] PRIMARY KEY CLUSTERED ([Id] ASC)
);
GO

CREATE UNIQUE NONCLUSTERED INDEX [IX_WorldTiles_ZoneId_TileX_TileY_Z]
    ON [dbo].[WorldTiles] ([ZoneId] ASC, [TileX] ASC, [TileY] ASC, [Z] ASC);
GO
