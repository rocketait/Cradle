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
    float? CoreDensity);
