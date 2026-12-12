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
/// Where a recipe may be crafted. <see cref="None"/> = inventory / anywhere (v1 default).
/// Station kinds are reserved so world workbenches/forges can harden later without catalog rewrites.
/// </summary>
public static class CraftStationKinds
{
    public const string None = "none";
    public const string Workbench = "workbench";
    public const string Forge = "forge";

    public static string Normalize(string? kind) =>
        string.IsNullOrWhiteSpace(kind) ? None : kind.Trim().ToLowerInvariant();

    public static bool RequiresStation(string? kind)
    {
        var normalized = Normalize(kind);
        return !string.Equals(normalized, None, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// One input or output stack for a craft recipe.
/// </summary>
public sealed record CraftIngredient(string ItemDefinitionId, int Quantity);

/// <summary>
/// Declarative mundane craft recipe. Live list lives in <see cref="Simulation.CraftRecipeCatalog"/>.
/// </summary>
/// <param name="RequiresDiscovery">When true, hide until discovery (anti-wiki optional); starter recipes leave this false.</param>
public sealed record CraftRecipeDefinition(
    string Id,
    string Name,
    string Description,
    string Kind,
    string SkillActionKind,
    IReadOnlyList<CraftIngredient> Inputs,
    IReadOnlyList<CraftIngredient> Outputs,
    string RequiredStationKind = CraftStationKinds.None,
    float SoftGateSkillLevel = 1f,
    bool RequiresDiscovery = false,
    float DefaultCastSeconds = 2f,
    int SortOrder = 0);
