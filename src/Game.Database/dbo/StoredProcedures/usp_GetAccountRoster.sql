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
        c.[CoreAspect],
        c.[AttunementAspect],
        c.[AttunementProgress],
        c.[MadraCurrent],
        c.[MadraMax],
        c.[CoreDensity],
        c.[ChannelHeat],
        c.[ResonanceSeed],
        c.[CoreSwingThreshold],
        c.[OverchargeLimitRatio],
        c.[UnderchargeLimitRatio],
        c.[MadraRegenRate],
        c.[CycleEfficiencyMultiplier],
        c.[FocusEfficiencyMultiplier],
        c.[ChannelStrainMultiplier],
        c.[ChannelRecoveryRate],
        c.[CoreGrowthMultiplier],
        c.[OverchargeFatigue],
        c.[UnderchargeFatigue],
        c.[ActiveCoreId],
        c.[CoreSplitRetentionRatio],
        c.[CoreSwitchStrainCost],
        c.[Version],
        c.[CreatedAt],
        c.[LastSeenAt]
    FROM [dbo].[Characters] AS c
    WHERE c.[AccountId] = @AccountId
    ORDER BY c.[LastSeenAt] DESC, c.[CreatedAt] DESC;
END;
GO
