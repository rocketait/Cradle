using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>Pure quest accept / progress / complete helpers (anti-wiki visibility included).</summary>
public static class QuestRules
{
    public static bool TryAccept(
        PlayerCharacter character,
        string questId,
        out string message,
        out PlayerQuestProgress? row)
    {
        row = null;
        var def = QuestCatalog.Get(questId);
        if (def is null)
        {
            message = "Unknown quest.";
            return false;
        }

        if (def.IsInvisible)
        {
            // Invisible quests are never accepted from UI — they track silently.
            message = "Nothing to accept.";
            return false;
        }

        if (!QuestCatalog.IsEligibleToOffer(character, def))
        {
            message = "That path is not open to you yet.";
            return false;
        }

        var progress = QuestCatalog.EnsureRow(character, questId);
        if (string.Equals(progress.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase))
        {
            message = "You already finished that.";
            row = progress;
            return false;
        }

        if (string.Equals(progress.Status, QuestStatuses.Active, StringComparison.OrdinalIgnoreCase))
        {
            message = "Already on that task.";
            row = progress;
            return false;
        }

        progress.Status = QuestStatuses.Active;
        progress.Discovered = true;
        progress.Progress = 0;
        QuestCatalog.SaveRow(character, progress);
        row = progress;
        message = string.Equals(def.Kind, QuestKinds.Reveal, StringComparison.OrdinalIgnoreCase)
            ? $"Accepted: {def.Title} — dip your hands in the bowl when ready."
            : $"Accepted: {def.Title}";
        return true;
    }

    public static bool TryRegisterKill(
        PlayerCharacter character,
        string killedTemplateId,
        out string? celebration)
    {
        celebration = null;
        var changed = false;
        foreach (var def in QuestCatalog.AllQuests)
        {
            if (!string.Equals(def.Kind, QuestKinds.Kill, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(def.TargetTemplateId, killedTemplateId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var row = QuestCatalog.EnsureRow(character, def.Id);
            if (!string.Equals(row.Status, QuestStatuses.Active, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            row.Progress = Math.Min(def.RequiredCount, row.Progress + 1);
            QuestCatalog.SaveRow(character, row);
            changed = true;
            if (row.Progress >= def.RequiredCount)
            {
                celebration = $"{def.Title}: enough for now — return to the giver.";
            }
        }

        return changed;
    }

    /// <summary>
    /// Attempts a deliver turn-in (visible or invisible). Invisible deliveries discover the quest on success.
    /// </summary>
    public static bool TryDeliver(
        PlayerCharacter character,
        QuestDefinition def,
        Func<string, int, bool> trySpend,
        Func<string, int, bool> tryGrantItem,
        Func<int, bool> tryGrantScales,
        out string message,
        out bool newlyDiscovered)
    {
        newlyDiscovered = false;
        if (string.IsNullOrWhiteSpace(def.DeliverItemDefinitionId) || def.RequiredCount <= 0)
        {
            message = "That quest is not a delivery.";
            return false;
        }

        var row = QuestCatalog.EnsureRow(character, def.Id);
        if (string.Equals(row.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase))
        {
            message = "Already completed.";
            return false;
        }

        // Visible deliver quests must be Active; invisible auto-activates on successful gift.
        if (!def.IsInvisible &&
            !string.Equals(row.Status, QuestStatuses.Active, StringComparison.OrdinalIgnoreCase))
        {
            message = "You have not accepted that task yet.";
            return false;
        }

        if (!trySpend(def.DeliverItemDefinitionId, def.RequiredCount))
        {
            message = $"Need {def.RequiredCount}× {def.DeliverItemDefinitionId}.";
            return false;
        }

        if (!def.IsInvisible && !row.Discovered)
        {
            row.Discovered = true;
        }

        if (def.IsInvisible && !row.Discovered)
        {
            row.Discovered = true;
            newlyDiscovered = true;
        }

        row.Progress = def.RequiredCount;
        row.Status = QuestStatuses.Completed;
        QuestCatalog.SaveRow(character, row);

        GrantRewards(character, def, tryGrantItem, tryGrantScales);
        message = def.CompletionMessage;
        return true;
    }

    public static bool TryCompleteKillQuest(
        PlayerCharacter character,
        QuestDefinition def,
        Func<string, int, bool> tryGrantItem,
        Func<int, bool> tryGrantScales,
        out string message)
    {
        if (!string.Equals(def.Kind, QuestKinds.Kill, StringComparison.OrdinalIgnoreCase))
        {
            message = "Not a kill quest.";
            return false;
        }

        var row = QuestCatalog.EnsureRow(character, def.Id);
        if (string.Equals(row.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase))
        {
            message = "Already completed.";
            return false;
        }

        if (!string.Equals(row.Status, QuestStatuses.Active, StringComparison.OrdinalIgnoreCase) ||
            row.Progress < def.RequiredCount)
        {
            message = $"Progress {row.Progress}/{def.RequiredCount}.";
            return false;
        }

        row.Status = QuestStatuses.Completed;
        row.Discovered = true;
        QuestCatalog.SaveRow(character, row);
        GrantRewards(character, def, tryGrantItem, tryGrantScales);
        message = def.CompletionMessage;
        return true;
    }

    /// <summary>
    /// Completes a bowl-of-madra Reveal quest and returns a typed reveal message for the giver.
    /// </summary>
    public static bool TryCompleteRevealQuest(
        PlayerCharacter character,
        QuestDefinition def,
        string giverName,
        Func<string, int, bool> tryGrantItem,
        Func<int, bool> tryGrantScales,
        out string message,
        out string revealedPathType)
    {
        revealedPathType = MadraBowlReveal.Unsouled;
        if (!string.Equals(def.Kind, QuestKinds.Reveal, StringComparison.OrdinalIgnoreCase))
        {
            message = "Not a madra-bowl quest.";
            return false;
        }

        var row = QuestCatalog.EnsureRow(character, def.Id);
        if (string.Equals(row.Status, QuestStatuses.Completed, StringComparison.OrdinalIgnoreCase))
        {
            message = "Already completed.";
            return false;
        }

        if (!string.Equals(row.Status, QuestStatuses.Active, StringComparison.OrdinalIgnoreCase))
        {
            message = "Accept the bowl test first, then dip your hands.";
            return false;
        }

        revealedPathType = MadraBowlReveal.Reveal(character);
        row.Progress = Math.Max(1, def.RequiredCount);
        row.Status = QuestStatuses.Completed;
        row.Discovered = true;
        QuestCatalog.SaveRow(character, row);
        GrantRewards(character, def, tryGrantItem, tryGrantScales);

        // Also unlock the starter Pure technique for the revealed type (growth + direction).
        var starterTech = MadraBowlReveal.StarterTechniqueId(revealedPathType);
        if (!string.IsNullOrWhiteSpace(starterTech))
        {
            DiscoveryArts.TryDiscoverTechnique(character, starterTech);
            FactionReputationRules.TryAddTeachUnlock(character, starterTech);
        }

        message = MadraBowlReveal.FormatRevealLine(giverName, revealedPathType);
        return true;
    }

    private static void GrantRewards(
        PlayerCharacter character,
        QuestDefinition def,
        Func<string, int, bool> tryGrantItem,
        Func<int, bool> tryGrantScales)
    {
        if (def.RewardScales > 0)
        {
            tryGrantScales(def.RewardScales);
        }

        if (!string.IsNullOrWhiteSpace(def.RewardItemDefinitionId) && def.RewardQuantity > 0)
        {
            tryGrantItem(def.RewardItemDefinitionId, def.RewardQuantity);
        }

        if (!string.IsNullOrWhiteSpace(def.RewardReputationFactionId) && def.RewardReputationAmount != 0)
        {
            FactionReputationRules.Add(character, def.RewardReputationFactionId, def.RewardReputationAmount);
        }

        if (def.RewardTechniqueIds is { Count: > 0 })
        {
            foreach (var techId in def.RewardTechniqueIds)
            {
                DiscoveryArts.TryDiscoverTechnique(character, techId);
            }
        }

        if (def.RewardCyclingIds is { Count: > 0 })
        {
            foreach (var cyclingId in def.RewardCyclingIds)
            {
                DiscoveryArts.TryDiscoverCycling(character, cyclingId);
            }
        }

        if (!string.IsNullOrWhiteSpace(def.RewardUnlockTeachId))
        {
            FactionReputationRules.TryAddTeachUnlock(character, def.RewardUnlockTeachId);
        }
    }

    public static IReadOnlyList<QuestLogEntrySnapshot> BuildVisibleQuestLog(
        PlayerCharacter character,
        Func<string, string?> resolveGiverName)
    {
        var rows = QuestCatalog.ParseProgress(character.QuestProgressJson);
        var list = new List<QuestLogEntrySnapshot>();
        foreach (var row in rows)
        {
            var def = QuestCatalog.Get(row.QuestId);
            if (def is null)
            {
                continue;
            }

            var snap = QuestCatalog.ToVisibleSnapshot(
                row,
                def,
                def.GiverNpcTemplateId is null ? null : resolveGiverName(def.GiverNpcTemplateId));
            if (snap is not null)
            {
                list.Add(snap);
            }
        }

        return list;
    }
}
