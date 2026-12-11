CREATE TABLE [dbo].[TerrainVertices]
(
    [Id]        UNIQUEIDENTIFIER NOT NULL,
    [ZoneId]    NVARCHAR(64)     NOT NULL,
    [VertexX]   INT              NOT NULL,
    [VertexY]   INT              NOT NULL,
    [Z]         REAL             NOT NULL CONSTRAINT [DF_TerrainVertices_Z] DEFAULT (0),
    [UpdatedAt] DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_TerrainVertices] PRIMARY KEY CLUSTERED ([Id] ASC)
);
GO

CREATE UNIQUE NONCLUSTERED INDEX [IX_TerrainVertices_ZoneId_VertexX_VertexY]
    ON [dbo].[TerrainVertices] ([ZoneId] ASC, [VertexX] ASC, [VertexY] ASC);
GO
