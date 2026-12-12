using Game.Core.Models;

namespace Game.Server.Contracts;

public sealed record LoginRequest(string DisplayName);

public sealed record CreateAccountRequest(string DisplayName);

public sealed record AdminCreateAccountRequest(string DisplayName, bool IsAdmin = false);

public sealed record SetAdminStatusRequest(bool IsAdmin);

public sealed record UpdateTickRateRequest(int TickRatePerSecond);

public sealed record ServerSettingsDto(int TickRatePerSecond, string StartingZoneId);

public sealed record CreateCharacterRequest(Guid AccountId, string Name);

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
    bool ActivateCore = false);
