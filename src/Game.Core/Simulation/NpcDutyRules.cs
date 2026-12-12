using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>Pure duty schedule resolution and waypoint stepping helpers for NPCs.</summary>
public static class NpcDutyRules
{
    public const float DefaultMoveSpeed = 1.35f;
    public const float ArrivalEpsilon = 0.18f;

    /// <summary>
    /// Resolves the active schedule entry for <paramref name="hourOfDay"/> (0–24).
    /// Windows may wrap midnight (Start &gt; End).
    /// </summary>
    public static NpcScheduleEntry? ResolveScheduleEntry(
        IReadOnlyList<NpcScheduleEntry> schedule,
        float hourOfDay)
    {
        if (schedule.Count == 0)
        {
            return null;
        }

        var hour = hourOfDay % 24f;
        if (hour < 0f)
        {
            hour += 24f;
        }

        foreach (var entry in schedule)
        {
            if (ContainsHour(entry.StartHourInclusive, entry.EndHourExclusive, hour))
            {
                return entry;
            }
        }

        return schedule[0];
    }

    public static bool ContainsHour(float startInclusive, float endExclusive, float hour)
    {
        if (MathF.Abs(endExclusive - startInclusive) < 0.0001f)
        {
            return true; // full-day window
        }

        if (startInclusive <= endExclusive)
        {
            return hour >= startInclusive && hour < endExclusive;
        }

        // Wraps midnight: e.g. 20 → 6
        return hour >= startInclusive || hour < endExclusive;
    }

    public static void ApplyDutyTargets(NpcActor npc, NpcScheduleEntry entry)
    {
        npc.CurrentDuty = entry.DutyKind;
        npc.TargetX = entry.WaypointX;
        npc.TargetY = entry.WaypointY;
        npc.TargetZ = entry.WaypointZ;
    }

    /// <summary>Steps the NPC toward its duty waypoint. Returns true when still moving.</summary>
    public static bool StepTowardTarget(NpcActor npc, float dt, float speed = DefaultMoveSpeed)
    {
        if (npc.RespawnSecondsRemaining > 0f || npc.Health <= 0.05f)
        {
            return false;
        }

        var dx = npc.TargetX - npc.X;
        var dy = npc.TargetY - npc.Y;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        if (dist <= ArrivalEpsilon)
        {
            npc.X = npc.TargetX;
            npc.Y = npc.TargetY;
            npc.Z = npc.TargetZ;
            return false;
        }

        var step = MathF.Min(dist, speed * MathF.Max(0f, dt));
        var nx = dx / dist;
        var ny = dy / dist;
        npc.X += nx * step;
        npc.Y += ny * step;
        npc.Z = npc.TargetZ;
        npc.FacingX = nx;
        npc.FacingY = ny;
        return true;
    }
}
