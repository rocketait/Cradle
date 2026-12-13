using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Flat Runes page (no paper doll) + soulsmith companion awaken / combat helpers.
/// </summary>
public sealed partial class TickEngine
{
    private readonly Dictionary<Guid, float> _companionAttackCooldown = new();

    /// <summary>Practice-draw a known (or discoverable) rune on the flat Runes page.</summary>
    public bool TryPracticeRune(
        string connectionId,
        string runeId,
        IReadOnlyList<PathPoint> pathPoints,
        out string message,
        out float score,
        out bool discovered)
    {
        score = 0f;
        discovered = false;
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                message = "No active character session.";
                return false;
            }

            var rune = RuneCatalog.GetById(runeId);
            if (rune is null)
            {
                message = "Unknown rune.";
                return false;
            }

            SkillCatalog.EnsurePlayerSkills(player.Character);
            // Soft gate applies to craft/inscription; practice-draw stays open for discovery (climb-first).

            score = RuneCatalog.ScorePath(rune, pathPoints);
            if (score < 55f)
            {
                message = $"The stroke falters ({score:0}%). Steady the madra flow and try again.";
                GrantSkillXpLocked(player, SkillActionKinds.CraftRune, difficultyScale: 0.35f);
                return false;
            }

            discovered = RuneCatalog.TryDiscover(player.Character, rune.Id);
            if (discovered)
            {
                // Unlock matching craft recipe when present.
                var recipeId = $"inscribe-{rune.Id}";
                _ = CraftRecipeCatalog.TryMarkDiscovered(player.Character, recipeId);
                EnqueueCelebrationLocked(player, "Rune", "Rune Learned", rune.Name);
            }

            GrantSkillXpLocked(player, SkillActionKinds.CraftRune, difficultyScale: 1f + score / 100f);
            player.IsDirtyForPersistence = true;
            player.Character.LastSeenAt = DateTime.UtcNow;
            message = discovered
                ? $"Learned {rune.Name} ({score:0}% resonance)."
                : $"Practiced {rune.Name} ({score:0}% resonance).";
            return true;
        }
    }

    public RuneBookSnapshot BuildRuneBook(string connectionId)
    {
        lock (_simLock)
        {
            if (!_players.TryGetValue(connectionId, out var player))
            {
                return new RuneBookSnapshot([], false);
            }

            return BuildRuneBookSnapshotLocked(player);
        }
    }

    private RuneBookSnapshot BuildRuneBookSnapshotLocked(SimulatedPlayer player)
    {
        var known = RuneCatalog.GetKnownRunes(player.Character, revealAll: player.IsAdmin);
        var cards = known.Select(r => new RuneCardSnapshot(
            Id: r.Id,
            Name: r.Name,
            Role: r.Role,
            Description: r.Description,
            InscribedItemId: r.InscribedItemId,
            CanonicalPointsJson: PlayerTechnique.SerializePath(r.CanonicalPoints),
            SoftGateSkillLevel: r.SoftGateSkillLevel,
            IsKnown: true)).ToArray();
        return new RuneBookSnapshot(cards, player.IsAdmin);
    }

    private bool TryAwakenCompanionCoreLocked(
        SimulatedPlayer player,
        InventoryContainer container,
        InventoryItem item,
        ItemDefinition def,
        out InventoryActionResult result,
        out InventoryContainer? modifiedContainer)
    {
        var ch = player.Character;
        var companion = SoulsmithCatalog.CreateSoulConstructCompanion(
            ch.Id,
            ch.ZoneId,
            ch.X - 1.1f,
            ch.Y - 0.4f,
            ch.Z,
            haulerProfile: SoulsmithCatalog.SoulConstructHoundProfile);

        item.Quantity -= 1;
        if (item.Quantity <= 0)
        {
            container.Items.Remove(item);
            ReindexSlots(container);
        }

        container.UpdatedAt = DateTime.UtcNow;
        _worldContainers[companion.Id] = companion;
        _dirtyContainerIds.Add(companion.Id);
        player.IsDirtyForPersistence = true;
        ch.LastSeenAt = DateTime.UtcNow;

        EnqueueCelebrationLocked(player, "Companion", "Construct Awakened", companion.Name);
        modifiedContainer = container.Clone();
        result = new InventoryActionResult(
            true,
            $"{companion.Name} rises and follows — it will carry and harry foes.",
            BuildInventorySnapshotLocked(player));
        return true;
    }

    private void StepCompanionCombatLocked(float dt)
    {
        if (_worldContainers.Count == 0 || _npcs.Count == 0)
        {
            return;
        }

        foreach (var container in _worldContainers.Values)
        {
            if (!container.IsFollowing ||
                !container.OwnerCharacterId.HasValue ||
                !SoulsmithCatalog.IsCombatCompanionProfile(container.HaulerProfile))
            {
                continue;
            }

            _companionAttackCooldown.TryGetValue(container.Id, out var cd);
            cd = MathF.Max(0f, cd - dt);
            _companionAttackCooldown[container.Id] = cd;
            if (cd > 0.01f)
            {
                continue;
            }

            SimulatedPlayer? owner = null;
            foreach (var p in _players.Values)
            {
                if (p.Character.Id == container.OwnerCharacterId.Value)
                {
                    owner = p;
                    break;
                }
            }

            if (owner is null || owner.RespawnSecondsRemaining > 0f)
            {
                continue;
            }

            NpcActor? best = null;
            var bestDist = 4.2f;
            foreach (var npc in _npcs.Values)
            {
                if (npc.RespawnSecondsRemaining > 0f ||
                    npc.Health <= 0.05f ||
                    !npc.IsHostile ||
                    !string.Equals(npc.ZoneId, container.ZoneId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Do not farm tameable beasts the companion is bonding with — skip sacred beasts mid-tame.
                if (SacredBeastCatalog.IsSacredBeastRole(npc.Role) &&
                    SacredBeastCatalog.GetByTemplate(npc.TemplateId)?.CanBeTamed == true &&
                    npc.Health / MathF.Max(1f, npc.MaxHealth) <= 0.35f)
                {
                    continue;
                }

                var dx = npc.X - container.X;
                var dy = npc.Y - container.Y;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = npc;
                }
            }

            if (best is null)
            {
                continue;
            }

            var damage = string.Equals(
                container.HaulerProfile,
                HaulerMobilityProfiles.TamedWindFox,
                StringComparison.OrdinalIgnoreCase)
                ? 4.5f
                : 5.5f;
            ApplyDamageToNpcLocked(
                best,
                owner,
                AuraAspects.Force,
                baseDamage: damage,
                casterCoreDensity: owner.Character.EnsureActiveCore().CoreDensity,
                powerMultiplier: 0.85f,
                aspectPotency: 1f,
                now: DateTime.UtcNow,
                physicalDamageType: null);
            _companionAttackCooldown[container.Id] = 1.35f;
        }
    }
}
