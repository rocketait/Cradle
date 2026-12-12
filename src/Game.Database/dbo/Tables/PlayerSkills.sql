CREATE TABLE [dbo].[PlayerSkills]
(
    [Id]          UNIQUEIDENTIFIER NOT NULL,
    [CharacterId] UNIQUEIDENTIFIER NOT NULL,
    [SkillId]     NVARCHAR(64)     NOT NULL,
    [Value]       REAL             NOT NULL,
    [Experience]  REAL             NOT NULL,
    [UpdatedAt]   DATETIME2(7)     NOT NULL,

    CONSTRAINT [PK_PlayerSkills] PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_PlayerSkills_Characters_CharacterId]
        FOREIGN KEY ([CharacterId]) REFERENCES [dbo].[Characters] ([Id])
        ON DELETE CASCADE
);
GO

CREATE UNIQUE NONCLUSTERED INDEX [IX_PlayerSkills_CharacterId_SkillId]
    ON [dbo].[PlayerSkills] ([CharacterId] ASC, [SkillId] ASC);
GO
