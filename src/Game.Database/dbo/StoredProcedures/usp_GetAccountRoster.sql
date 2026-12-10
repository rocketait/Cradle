CREATE PROCEDURE [dbo].[usp_GetAccountRoster]
    @AccountId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        c.[Id],
        c.[AccountId],
        c.[Name],
        c.[Stage],
        c.[ZoneId],
        c.[X],
        c.[Y],
        c.[Version],
        c.[CreatedAt],
        c.[LastSeenAt]
    FROM [dbo].[Characters] AS c
    WHERE c.[AccountId] = @AccountId
    ORDER BY c.[LastSeenAt] DESC, c.[CreatedAt] DESC;
END;
GO
