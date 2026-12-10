using Game.Core.Models;

namespace Game.Server.Contracts;

public sealed record CreateAccountRequest(string DisplayName);

public sealed record CreateCharacterRequest(Guid AccountId, string Name);

public sealed record EnterWorldResult(
    bool Success,
    string Message,
    PlayerCharacter? Character);
