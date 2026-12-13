using Game.Core.Models;

namespace Game.Server.Contracts;

public sealed record LoginRequest(string DisplayName);

public sealed record CreateAccountRequest(string DisplayName);

public sealed record AdminCreateAccountRequest(string DisplayName, bool IsAdmin = false);

public sealed record SetAdminStatusRequest(bool IsAdmin);

public sealed record UpdateTickRateRequest(int TickRatePerSecond);

public sealed record ServerSettingsDto(int TickRatePerSecond, string StartingZoneId);

public sealed record CreateCharacterRequest(
    Guid AccountId,
    string Name,
    string? ClanId = null,
    string? SchoolId = null);

public sealed record AffiliationDto(
    string Id,
    string Name,
    string Kind,
    string PathName,
    string Summary,
    IReadOnlyDictionary<string, float> PathGoalWeights,
    IReadOnlyList<string> SignatureTechniqueIds,
    string PrimaryColor,
    string SecondaryColor);

public sealed record SacredValleyZoneDto(
    string ZoneId,
    string DisplayName,
    string Kind,
    string Summary,
    string? AffiliationId,
    IReadOnlyList<string> PrimaryAuraAspects,
    IReadOnlyList<string> ConnectedZoneIds);

public sealed record TravelZoneResult(
    bool Success,
    string Message,
    PlayerCharacter? Character);

public sealed record EnterWorldResult(
    bool Success,
    string Message,
    PlayerCharacter? Character);

public sealed record BreakthroughResult(
    bool Success,
    string Message,
    PlayerCharacter? Character);

public sealed record StrikerCastResult(
    bool Success,
    string Message,
    StrikerEffectSnapshot? Effect);

public sealed record UpdateCultivationRequest(
    string? Stage,
    string? CoreAspect,
    float? CoreDensity,
    Guid? CoreId = null,
    string? SecondaryAspect = null,
    float? SecondaryWeight = null,
    float? MadraCurrent = null,
    float? MadraMax = null,
    bool FillMadra = false,
    float? Health = null,
    bool FillHealth = false,
    float? ChannelHeat = null,
    bool ClearChannelBurn = false,
    float? X = null,
    float? Y = null,
    float? Z = null,
    bool ActivateCore = false,
    string? ClanId = null,
    string? SchoolId = null,
    bool ClearSchool = false);

public sealed record ClientNetLogWorldSampleDto(
    double AtMs,
    long ServerTick,
    int ApproxBytes,
    double ApplyMs,
    double? GapMs,
    int Entities,
    int Npcs,
    int Tiles,
    string? TileStream,
    int Stride,
    string Quality);

public sealed record ClientNetLogPingSampleDto(
    double AtMs,
    int RttMs,
    bool Ok,
    bool Spike);

public sealed record ClientNetLogDumpDto(
    bool Enabled,
    IReadOnlyList<ClientNetLogWorldSampleDto>? World,
    IReadOnlyList<ClientNetLogPingSampleDto>? Ping);

public sealed record NetLogUploadResult(
    bool Success,
    string Message,
    string? FileName,
    string? RelativePath,
    string? FullPath,
    string? FetchUrl);
