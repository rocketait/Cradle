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

    /// <summary>
    /// Steps the NPC toward its duty waypoint. Returns true when still moving.
    /// When <paramref name="stopDistance"/> &gt; 0, the NPC holds that standoff ring and faces the target
    /// instead of snapping onto it (combat chase). Waypoint arrivals still use <see cref="ArrivalEpsilon"/>.
    /// </summary>
    public static bool StepTowardTarget(
        NpcActor npc,
        float dt,
        float speed = DefaultMoveSpeed,
        float stopDistance = 0f)
    {
        if (npc.RespawnSecondsRemaining > 0f || npc.Health <= 0.05f)
        {
            return false;
        }

        var dx = npc.TargetX - npc.X;
        var dy = npc.TargetY - npc.Y;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        var holdDistance = stopDistance > ArrivalEpsilon ? stopDistance : ArrivalEpsilon;
        if (dist <= holdDistance)
        {
            if (dist > 0.0001f)
            {
                npc.FacingX = dx / dist;
                npc.FacingY = dy / dist;
            }

            // Only snap onto the waypoint for non-combat arrivals.
            if (stopDistance <= ArrivalEpsilon)
            {
                npc.X = npc.TargetX;
                npc.Y = npc.TargetY;
                npc.Z = npc.TargetZ;
            }
            else
            {
                // Combat standoff: small creatures stay on their floor (no tower Z-teleport).
                // Large creatures may loom / match target Z.
                ApplyCombatVerticalStep(npc);
            }

            return false;
        }

        var step = MathF.Min(dist - (stopDistance > ArrivalEpsilon ? stopDistance : 0f), speed * MathF.Max(0f, dt));
        if (step <= 0f)
        {
            if (dist > 0.0001f)
            {
                npc.FacingX = dx / dist;
                npc.FacingY = dy / dist;
            }

            return false;
        }

        var nx = dx / dist;
        var ny = dy / dist;
        npc.X += nx * step;
        npc.Y += ny * step;
        if (stopDistance <= ArrivalEpsilon)
        {
            npc.Z = npc.TargetZ;
        }
        else
        {
            ApplyCombatVerticalStep(npc);
        }

        npc.FacingX = nx;
        npc.FacingY = ny;
        return true;
    }

    /// <summary>
    /// Combat chase vertical policy: large creatures may match <see cref="NpcActor.TargetZ"/>;
    /// everyone else keeps current Z so foxes cannot pop from tower bottom to top.
    /// </summary>
    private static void ApplyCombatVerticalStep(NpcActor npc)
    {
        if (npc.IsLarge)
        {
            npc.Z = npc.TargetZ;
        }
    }
}
