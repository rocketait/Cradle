using Game.Core.Simulation;

namespace Game.Server.Contracts;

public sealed record SaveTuningRequest(
    GameTuningOptions Values,
    string? PresetId = null);

public sealed record CreateTuningPresetRequest(
    string Name,
    GameTuningOptions? Values = null);
