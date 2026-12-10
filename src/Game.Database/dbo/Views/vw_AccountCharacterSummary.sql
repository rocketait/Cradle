CREATE VIEW [dbo].[vw_AccountCharacterSummary]
AS
SELECT
    a.[Id]                  AS [AccountId],
    a.[DisplayName],
    a.[HighestStageReached],
    a.[IsAdmin],
    a.[CreatedAt],
    COUNT(c.[Id])           AS [CharacterCount],
    MAX(c.[LastSeenAt])     AS [LastCharacterSeenAt]
FROM [dbo].[Accounts] AS a
LEFT JOIN [dbo].[Characters] AS c
    ON c.[AccountId] = a.[Id]
GROUP BY
    a.[Id],
    a.[DisplayName],
    a.[HighestStageReached],
    a.[IsAdmin],
    a.[CreatedAt];
GO
