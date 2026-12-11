namespace Game.Core.Models;

/// <summary>
/// Persistent SQL-backed Vital Aura generator in the world (<c>dbo.AuraSources</c>).
/// Designed to represent both environmental landmarks and future dynamic aura-emitting world items/props
/// (e.g., a burning hearth emitting Fire aura, a shrine of blades emitting Sword aura, or an admin-placed field).
/// </summary>
public sealed class WorldAuraSource
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string ZoneId { get; set; } = "StartingValley_Center";

    public string Name { get; set; } = "Vital Aura Source";

    /// <summary>
    /// Categorizes what produces this aura (e.g., "Landmark", "Prop", "Item", "AdminField").
    /// </summary>
    public string SourceKind { get; set; } = "Landmark";

    public float X { get; set; }

    public float Y { get; set; }

    /// <summary>
    /// Elevation Z relative to local ground surface (0 = ground/hill surface, -1 = cellar, +1 = 2nd floor, +2 = watchtower).
    /// </summary>
    public float Z { get; set; }

    public string Aspect { get; set; } = AuraAspects.Fire;

    public string? SecondaryAspect { get; set; }

    public float SecondaryRatio { get; set; }

    public float PeakDensity { get; set; } = 1.0f;

    public float PeakAmount { get; set; } = 1500f;

    public float Radius { get; set; } = 6.5f;

    /// <summary>
    /// Optional ambient regeneration rate (aura amount per second) for active physical sources such as
    /// campfires or sword shrines; 0 means finite reservoir.
    /// </summary>
    public float RegenPerSecond { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public WorldAuraSource Clone() => new()
    {
        Id = Id,
        ZoneId = ZoneId,
        Name = Name,
        SourceKind = SourceKind,
        X = X,
        Y = Y,
        Z = Z,
        Aspect = Aspect,
        SecondaryAspect = SecondaryAspect,
        SecondaryRatio = SecondaryRatio,
        PeakDensity = PeakDensity,
        PeakAmount = PeakAmount,
        Radius = Radius,
        RegenPerSecond = RegenPerSecond,
        IsActive = IsActive,
        UpdatedAt = UpdatedAt
    };
}
