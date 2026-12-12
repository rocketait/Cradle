namespace Game.Core.Models;

/// <summary>
/// Recipe shape: combine multiple materials vs process one material line into another.
/// </summary>
public static class CraftRecipeKinds
{
    public const string Combine = "combine";
    public const string Process = "process";

    public static bool IsKnown(string? kind) =>
        string.Equals(kind, Combine, StringComparison.OrdinalIgnoreCase)
        || string.Equals(kind, Process, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string? kind) =>
        IsKnown(kind) ? kind!.Trim().ToLowerInvariant() : Combine;
}

/// <summary>
/// Matching world station for a recipe. Maps to <see cref="ContainerTypes"/> craft-station containers.
/// Hard requirement unless the recipe sets <c>AllowsHandCraft</c>.
/// </summary>
public static class CraftStationKinds
{
    public const string None = "none";
    public const string Workbench = "workbench";
    public const string Sawmill = "sawmill";
    public const string Forge = "forge";

    public static string Normalize(string? kind) =>
        string.IsNullOrWhiteSpace(kind) ? None : kind.Trim().ToLowerInvariant();

    public static bool IsStation(string? kind)
    {
        var normalized = Normalize(kind);
        return !string.Equals(normalized, None, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when the recipe hard-requires a matching station in reach.</summary>
    public static bool HardRequiresStation(string? requiredStationKind, bool allowsHandCraft) =>
        IsStation(requiredStationKind) && !allowsHandCraft;

    /// <summary>Maps catalog station kind → world <see cref="ContainerTypes"/> string.</summary>
    public static string? ToContainerType(string? kind) =>
        Normalize(kind) switch
        {
            Workbench => ContainerTypes.Workbench,
            Sawmill => ContainerTypes.Sawmill,
            Forge => ContainerTypes.Forge,
            _ => null
        };

    public static string? FromContainerType(string? containerType)
    {
        if (string.Equals(containerType, ContainerTypes.Workbench, StringComparison.OrdinalIgnoreCase))
        {
            return Workbench;
        }

        if (string.Equals(containerType, ContainerTypes.Sawmill, StringComparison.OrdinalIgnoreCase))
        {
            return Sawmill;
        }

        if (string.Equals(containerType, ContainerTypes.Forge, StringComparison.OrdinalIgnoreCase))
        {
            return Forge;
        }

        return null;
    }
}

/// <summary>
/// One input or output stack for a craft recipe.
/// </summary>
public sealed record CraftIngredient(string ItemDefinitionId, int Quantity);

/// <summary>
/// Declarative mundane craft recipe. Live list lives in <see cref="Simulation.CraftRecipeCatalog"/>.
/// </summary>
/// <param name="RequiredStationKind">Matching station kind (<see cref="CraftStationKinds"/>).</param>
/// <param name="AllowsHandCraft">When true, station is optional (IRL-reasonable hand craft); station still grants bonuses.</param>
/// <param name="StationSpeedBonus">Fraction of cast time removed when at matching station (0.25 = 25% faster).</param>
/// <param name="StationQualityBonus">Quality mult bump when at matching station (XP difficulty scale / future output quality).</param>
/// <param name="RequiresDiscovery">When true, hide until discovery even if the player has materials.</param>
public sealed record CraftRecipeDefinition(
    string Id,
    string Name,
    string Description,
    string Kind,
    string SkillActionKind,
    IReadOnlyList<CraftIngredient> Inputs,
    IReadOnlyList<CraftIngredient> Outputs,
    string RequiredStationKind = CraftStationKinds.None,
    bool AllowsHandCraft = false,
    float StationSpeedBonus = 0.25f,
    float StationQualityBonus = 0.1f,
    float SoftGateSkillLevel = 1f,
    bool RequiresDiscovery = false,
    float DefaultCastSeconds = 2f,
    int SortOrder = 0);
