using Game.Core.Models;
using Game.Core.Spatial;

namespace Game.Core.Simulation;

/// <summary>
/// Sacred Valley road network: within-zone StoneFloor corridors, named Signposts,
/// sparse roadside flora/fauna, traveling NPCs, and seamless corridor handoffs
/// (walk the road — zone changes at the tip; no travel dropdown required).
/// Seed once via <see cref="SeedFlag"/> / <see cref="ContinuousSeedFlag"/> — additive;
/// clears natural props only on corridor cells so Wei forest density stays net-conscious.
/// </summary>
public static class SacredValleyPathNetworkCatalog
{
    public const string SeedFlag = "SacredValleyPathNetworkV1Seeded";

    /// <summary>
    /// Lengthened corridors + walkable zone handoffs (Wei↔Floor↔Li/Kazan triangle + stubs).
    /// </summary>
    public const string ContinuousSeedFlag = "SacredValleyPathNetworkV2Seeded";

    /// <summary>
    /// Curved reconnect trails through complex zone polygons (Floor NE lobes, border approaches).
    /// </summary>
    public const string ComplexShapesSeedFlag = "SacredValleyPathNetworkV3Seeded";

    /// <summary>
    /// Cardinal corridor tip distance from zone origin (~5 chunks at <see cref="ChunkCoord.ChunkSize"/>).
    /// Clan heart → Floor hub is ~10 chunks of walking including the destination approach.
    /// </summary>
    public const int CorridorReach = 80;

    /// <summary>Shorter border/school/festival stubs (~2.5 chunks).</summary>
    public const int StubReach = 40;

    /// <summary>Seconds before a corridor handoff can fire again (prevents bounce).</summary>
    public const float HandoffCooldownSeconds = 1.25f;

    /// <summary>
    /// Distance from a corridor tip (tiles) where destination-mouth ghost tiles may stream.
    /// ~1.75 chunks — keeps seam work localized so Wei dense net stays on dirty patches.
    /// </summary>
    public const float SeamProximityTiles = 28f;

    /// <summary>Stable sign text keyed by zone + tile for client inspect / HUD.</summary>
    public sealed record PathSignDefinition(
        string ZoneId,
        int TileX,
        int TileY,
        string Text);

    /// <summary>
    /// Walk-into trigger that transfers the player to a connected zone's matching corridor mouth.
    /// </summary>
    public sealed record CorridorHandoff(
        string FromZoneId,
        int TriggerX,
        int TriggerY,
        string ToZoneId,
        float ArriveX,
        float ArriveY,
        /// <summary>Outward axis for past-end detection: (dx,dy) unit step beyond the tip.</summary>
        int OutwardX,
        int OutwardY,
        string Label);

    /// <summary>
    /// Road sign texts — source of truth for inspect labels.
    /// Client mirrors these keys as <c>zoneId:x,y</c>.
    /// </summary>
    public static IReadOnlyList<PathSignDefinition> Signs { get; } =
    [
        // Signposts sit ONE tile off the road so they don't collide with StoneFloor cells.
        // Wei — north gate / Festival & Floor
        new(SacredValleyZoneCatalog.Ids.Wei, 1, 15, "← Wei Clan · Festival grounds & Valley Floor →"),
        new(SacredValleyZoneCatalog.Ids.Wei, 12, 1, "→ Samara Border · Heaven's Glory"),
        new(SacredValleyZoneCatalog.Ids.Wei, -12, 1, "→ Yoma Border · Fallen Leaf"),
        new(SacredValleyZoneCatalog.Ids.Wei, 1, -12, "→ Valley Floor crossroads"),

        // Li — south gate approach (Dragon River / Floor / Holy Wind)
        new(SacredValleyZoneCatalog.Ids.Li, 2, -15, "← Li Clan gate · Valley Floor & Holy Wind →"),
        new(SacredValleyZoneCatalog.Ids.Li, 1, 12, "→ Greatfather Border · Holy Wind Heights"),
        new(SacredValleyZoneCatalog.Ids.Li, -12, 1, "→ Venture Border · Kazan mines"),

        // Kazan — Venture road north of adit plaza
        new(SacredValleyZoneCatalog.Ids.Kazan, 1, 12, "← Kazan adit · Venture Border & Valley Floor →"),
        new(SacredValleyZoneCatalog.Ids.Kazan, 8, 1, "→ Valley Floor · Golden Sword Peak"),
        new(SacredValleyZoneCatalog.Ids.Kazan, -3, 2, "← Main adit · Heartstone & forge"),

        // Floor triangle hub
        new(SacredValleyZoneCatalog.Ids.Floor, 1, 10, "→ Wei Clan Lands · Festival grounds"),
        new(SacredValleyZoneCatalog.Ids.Floor, 1, -10, "→ Li Clan Lands · Dragon River"),
        new(SacredValleyZoneCatalog.Ids.Floor, -10, 1, "→ Kazan Mines · Mount Venture"),
        new(SacredValleyZoneCatalog.Ids.Floor, 10, 1, "→ Samara / Yoma borders"),
        // Well off the NE/NW lobe roads so Dedup keeps Signpost over StoneFloor.
        new(SacredValleyZoneCatalog.Ids.Floor, 88, 108, "→ Samara Border trail (NE lobe)"),
        new(SacredValleyZoneCatalog.Ids.Floor, -88, 108, "→ Yoma Border trail (NW lobe)"),
        new(SacredValleyZoneCatalog.Ids.Floor, 1, 1, "Valley Floor Crossroads — Wei · Li · Kazan"),

        // Festival
        new(SacredValleyZoneCatalog.Ids.SevenYearFestival, 8, 1, "→ Wei Clan Lands"),
        new(SacredValleyZoneCatalog.Ids.SevenYearFestival, 1, -14, "→ Valley Floor via Wei road"),

        // Borders
        // Signs sit off cardinal stub roads and curved reconnects so Dedup keeps Signpost tiles.
        new(SacredValleyZoneCatalog.Ids.BorderYoma, 4, -6, "Yoma Border — Wei ↔ Fallen Leaf"),
        new(SacredValleyZoneCatalog.Ids.BorderSamara, 4, -6, "Samara Border — Wei ↔ Heaven's Glory"),
        new(SacredValleyZoneCatalog.Ids.BorderGreatfather, 4, 6, "Greatfather Border — Li ↔ Holy Wind"),
        new(SacredValleyZoneCatalog.Ids.BorderVenture, 4, 6, "Venture Border — Kazan ↔ Golden Sword · Li link"),

        // Schools (closest-clan approaches)
        new(SacredValleyZoneCatalog.Ids.FallenLeaf, 1, -8, "← Fallen Leaf · Yoma Border → Wei"),
        new(SacredValleyZoneCatalog.Ids.HeavensGlory, 1, -8, "← Heaven's Glory · Samara Border → Wei"),
        new(SacredValleyZoneCatalog.Ids.HolyWind, 1, -8, "← Holy Wind · Greatfather Border → Li"),
        new(SacredValleyZoneCatalog.Ids.GoldenSword, 1, -8, "← Golden Sword · Venture Border → Kazan"),

        // Corridor tips (continuous travel)
        new(SacredValleyZoneCatalog.Ids.Wei, 1, -(CorridorReach - 1), "Valley Floor road — keep walking"),
        new(SacredValleyZoneCatalog.Ids.Li, 2, -(CorridorReach - 1), "Valley Floor road — keep walking"),
        new(SacredValleyZoneCatalog.Ids.Kazan, CorridorReach - 1, 1, "Valley Floor road — keep walking"),
        new(SacredValleyZoneCatalog.Ids.Floor, 1, CorridorReach - 1, "Wei Clan road — keep walking"),
        new(SacredValleyZoneCatalog.Ids.Floor, 1, -(CorridorReach - 1), "Li Clan road — keep walking"),
        new(SacredValleyZoneCatalog.Ids.Floor, -(CorridorReach - 1), 1, "Kazan road — keep walking")
    ];

    /// <summary>
    /// Seamless walk handoffs along corridor tips. Arrival is one step inward so the
    /// player continues along the destination road without immediately re-triggering.
    /// </summary>
    public static IReadOnlyList<CorridorHandoff> Handoffs { get; } =
    [
        // --- Wei ↔ Floor (south / north) ---
        new(SacredValleyZoneCatalog.Ids.Wei, 0, -CorridorReach, SacredValleyZoneCatalog.Ids.Floor,
            0f, CorridorReach - 2f, 0, -1, "Wei → Valley Floor"),
        new(SacredValleyZoneCatalog.Ids.Floor, 0, CorridorReach, SacredValleyZoneCatalog.Ids.Wei,
            0f, -(CorridorReach - 2f), 0, 1, "Valley Floor → Wei"),

        // --- Li ↔ Floor (south gate / south arm) ---
        new(SacredValleyZoneCatalog.Ids.Li, 0, -CorridorReach, SacredValleyZoneCatalog.Ids.Floor,
            0f, -(CorridorReach - 2f), 0, -1, "Li → Valley Floor"),
        new(SacredValleyZoneCatalog.Ids.Floor, 0, -CorridorReach, SacredValleyZoneCatalog.Ids.Li,
            0f, -(CorridorReach - 2f), 0, -1, "Valley Floor → Li"),

        // --- Kazan ↔ Floor (east / west) ---
        new(SacredValleyZoneCatalog.Ids.Kazan, CorridorReach, 0, SacredValleyZoneCatalog.Ids.Floor,
            -(CorridorReach - 2f), 0f, 1, 0, "Kazan → Valley Floor"),
        new(SacredValleyZoneCatalog.Ids.Floor, -CorridorReach, 0, SacredValleyZoneCatalog.Ids.Kazan,
            CorridorReach - 2f, 0f, -1, 0, "Valley Floor → Kazan"),

        // --- Wei ↔ Festival (north / east stub) ---
        new(SacredValleyZoneCatalog.Ids.Wei, 0, CorridorReach, SacredValleyZoneCatalog.Ids.SevenYearFestival,
            StubReach - 2f, 0f, 0, 1, "Wei → Festival"),
        new(SacredValleyZoneCatalog.Ids.SevenYearFestival, StubReach, 0, SacredValleyZoneCatalog.Ids.Wei,
            0f, CorridorReach - 2f, 1, 0, "Festival → Wei"),

        // --- Festival ↔ Floor (south stub ↔ NE Floor spur; does not steal Floor east arm) ---
        new(SacredValleyZoneCatalog.Ids.SevenYearFestival, 0, -StubReach, SacredValleyZoneCatalog.Ids.Floor,
            StubReach - 2f, StubReach - 2f, 0, -1, "Festival → Valley Floor"),
        new(SacredValleyZoneCatalog.Ids.Floor, StubReach, StubReach, SacredValleyZoneCatalog.Ids.SevenYearFestival,
            0f, -(StubReach - 2f), 1, 1, "Valley Floor → Festival"),

        // --- Wei ↔ Border Samara / Yoma ---
        new(SacredValleyZoneCatalog.Ids.Wei, CorridorReach, 0, SacredValleyZoneCatalog.Ids.BorderSamara,
            0f, -(StubReach - 2f), 1, 0, "Wei → Samara Border"),
        new(SacredValleyZoneCatalog.Ids.BorderSamara, 0, -StubReach, SacredValleyZoneCatalog.Ids.Wei,
            CorridorReach - 2f, 0f, 0, -1, "Samara Border → Wei"),
        new(SacredValleyZoneCatalog.Ids.Wei, -CorridorReach, 0, SacredValleyZoneCatalog.Ids.BorderYoma,
            0f, -(StubReach - 2f), -1, 0, "Wei → Yoma Border"),
        new(SacredValleyZoneCatalog.Ids.BorderYoma, 0, -StubReach, SacredValleyZoneCatalog.Ids.Wei,
            -(CorridorReach - 2f), 0f, 0, -1, "Yoma Border → Wei"),

        // --- Borders ↔ schools ---
        new(SacredValleyZoneCatalog.Ids.BorderSamara, 0, StubReach, SacredValleyZoneCatalog.Ids.HeavensGlory,
            0f, -(StubReach - 2f), 0, 1, "Samara Border → Heaven's Glory"),
        new(SacredValleyZoneCatalog.Ids.HeavensGlory, 0, -StubReach, SacredValleyZoneCatalog.Ids.BorderSamara,
            0f, StubReach - 2f, 0, -1, "Heaven's Glory → Samara Border"),
        new(SacredValleyZoneCatalog.Ids.BorderYoma, 0, StubReach, SacredValleyZoneCatalog.Ids.FallenLeaf,
            0f, -(StubReach - 2f), 0, 1, "Yoma Border → Fallen Leaf"),
        new(SacredValleyZoneCatalog.Ids.FallenLeaf, 0, -StubReach, SacredValleyZoneCatalog.Ids.BorderYoma,
            0f, StubReach - 2f, 0, -1, "Fallen Leaf → Yoma Border"),
        new(SacredValleyZoneCatalog.Ids.BorderGreatfather, 0, StubReach, SacredValleyZoneCatalog.Ids.HolyWind,
            0f, -(StubReach - 2f), 0, 1, "Greatfather Border → Holy Wind"),
        new(SacredValleyZoneCatalog.Ids.HolyWind, 0, -StubReach, SacredValleyZoneCatalog.Ids.BorderGreatfather,
            0f, StubReach - 2f, 0, -1, "Holy Wind → Greatfather Border"),
        new(SacredValleyZoneCatalog.Ids.BorderVenture, 0, StubReach, SacredValleyZoneCatalog.Ids.GoldenSword,
            0f, -(StubReach - 2f), 0, 1, "Venture Border → Golden Sword"),
        new(SacredValleyZoneCatalog.Ids.GoldenSword, 0, -StubReach, SacredValleyZoneCatalog.Ids.BorderVenture,
            0f, StubReach - 2f, 0, -1, "Golden Sword → Venture Border"),

        // --- Li / Kazan ↔ borders ---
        new(SacredValleyZoneCatalog.Ids.Li, 0, CorridorReach, SacredValleyZoneCatalog.Ids.BorderGreatfather,
            0f, -(StubReach - 2f), 0, 1, "Li → Greatfather Border"),
        new(SacredValleyZoneCatalog.Ids.BorderGreatfather, 0, -StubReach, SacredValleyZoneCatalog.Ids.Li,
            0f, CorridorReach - 2f, 0, -1, "Greatfather Border → Li"),
        new(SacredValleyZoneCatalog.Ids.Li, -CorridorReach, 0, SacredValleyZoneCatalog.Ids.BorderVenture,
            StubReach - 2f, 0f, -1, 0, "Li → Venture Border"),
        new(SacredValleyZoneCatalog.Ids.BorderVenture, StubReach, 0, SacredValleyZoneCatalog.Ids.Li,
            -(CorridorReach - 2f), 0f, 1, 0, "Venture Border → Li"),
        new(SacredValleyZoneCatalog.Ids.Kazan, 0, CorridorReach, SacredValleyZoneCatalog.Ids.BorderVenture,
            0f, -(StubReach - 2f), 0, 1, "Kazan → Venture Border"),
        new(SacredValleyZoneCatalog.Ids.BorderVenture, 0, -StubReach, SacredValleyZoneCatalog.Ids.Kazan,
            0f, CorridorReach - 2f, 0, -1, "Venture Border → Kazan")
    ];

    public static string? TryGetSignText(string? zoneId, int tileX, int tileY)
    {
        if (string.IsNullOrWhiteSpace(zoneId))
        {
            return null;
        }

        return Signs.FirstOrDefault(s =>
            string.Equals(s.ZoneId, zoneId, StringComparison.OrdinalIgnoreCase) &&
            s.TileX == tileX &&
            s.TileY == tileY)?.Text;
    }

    /// <summary>
    /// True when the player stands on (or just past) a corridor tip that hands off to another zone.
    /// </summary>
    public static bool TryFindHandoff(string? zoneId, float x, float y, out CorridorHandoff handoff)
    {
        handoff = null!;
        if (string.IsNullOrWhiteSpace(zoneId))
        {
            return false;
        }

        var tx = (int)MathF.Floor(x);
        var ty = (int)MathF.Floor(y);
        foreach (var h in Handoffs)
        {
            if (!string.Equals(h.FromZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // On the tip tile (and 1-wide side pads so thin roads still catch).
            if (Math.Abs(tx - h.TriggerX) <= 1 && Math.Abs(ty - h.TriggerY) <= 1 &&
                (tx == h.TriggerX || ty == h.TriggerY))
            {
                handoff = h;
                return true;
            }

            // Past the tip along the outward axis (walked off the last floor onto hills).
            if (h.OutwardX == 0 && h.OutwardY != 0)
            {
                var past = h.OutwardY > 0 ? y >= h.TriggerY + 0.05f : y < h.TriggerY;
                if (past && MathF.Abs(x - h.TriggerX) <= 1.25f)
                {
                    handoff = h;
                    return true;
                }
            }
            else if (h.OutwardY == 0 && h.OutwardX != 0)
            {
                var past = h.OutwardX > 0 ? x >= h.TriggerX + 0.05f : x < h.TriggerX;
                if (past && MathF.Abs(y - h.TriggerY) <= 1.25f)
                {
                    handoff = h;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// True when the player is approaching a corridor tip closely enough to ghost-stream
    /// the destination mouth (Option 3 seam strip). Prefer the nearest tip within
    /// <see cref="SeamProximityTiles"/>.
    /// </summary>
    public static bool TryFindNearbySeamHandoff(string? zoneId, float x, float y, out CorridorHandoff handoff)
    {
        handoff = null!;
        if (string.IsNullOrWhiteSpace(zoneId))
        {
            return false;
        }

        CorridorHandoff? best = null;
        var bestDistSq = SeamProximityTiles * SeamProximityTiles;
        foreach (var h in Handoffs)
        {
            if (!string.Equals(h.FromZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Stay near the corridor axis so village/plaza traffic never pulls seam bytes.
            float lateral;
            float along;
            if (h.OutwardX == 0)
            {
                lateral = MathF.Abs(x - h.TriggerX);
                along = (y - h.TriggerY) * h.OutwardY;
            }
            else
            {
                lateral = MathF.Abs(y - h.TriggerY);
                along = (x - h.TriggerX) * h.OutwardX;
            }

            if (lateral > 2.5f)
            {
                continue;
            }

            // Approach from inland (along ≤ 0) or just past the tip (small positive).
            if (along > 2f || along < -SeamProximityTiles)
            {
                continue;
            }

            var dx = x - h.TriggerX;
            var dy = y - h.TriggerY;
            var distSq = dx * dx + dy * dy;
            if (distSq > bestDistSq)
            {
                continue;
            }

            bestDistSq = distSq;
            best = h;
        }

        if (best is null)
        {
            return false;
        }

        handoff = best;
        return true;
    }

    /// <summary>
    /// Axis scales that map destination "into zone" onto the from-zone outward axis
    /// so ghost strips and soft handoff rebases stay continuous along flipped tips (e.g. Li↔Floor south).
    /// </summary>
    public static bool TryGetSeamRemapScales(CorridorHandoff handoff, out int scaleX, out int scaleY)
    {
        scaleX = 1;
        scaleY = 1;
        if (!TryFindReverseHandoff(handoff, out var reverse))
        {
            return false;
        }

        var intoX = -reverse.OutwardX;
        var intoY = -reverse.OutwardY;
        if (handoff.OutwardX != 0)
        {
            scaleX = intoX == handoff.OutwardX ? 1 : -1;
            scaleY = 1;
        }
        else
        {
            scaleY = intoY == handoff.OutwardY ? 1 : -1;
            scaleX = 1;
        }

        return true;
    }

    /// <summary>Maps a destination-zone point into from-zone coords (Arrive → Trigger).</summary>
    public static void RemapDestToFrom(
        CorridorHandoff handoff,
        float destX,
        float destY,
        out float fromX,
        out float fromY)
    {
        if (!TryGetSeamRemapScales(handoff, out var sx, out var sy))
        {
            sx = 1;
            sy = 1;
        }

        fromX = handoff.TriggerX + sx * (destX - handoff.ArriveX);
        fromY = handoff.TriggerY + sy * (destY - handoff.ArriveY);
    }

    /// <summary>Maps a from-zone point into destination coords (Trigger → Arrive). Inverse of <see cref="RemapDestToFrom"/>.</summary>
    public static void RemapFromToDest(
        CorridorHandoff handoff,
        float fromX,
        float fromY,
        out float destX,
        out float destY)
    {
        if (!TryGetSeamRemapScales(handoff, out var sx, out var sy))
        {
            sx = 1;
            sy = 1;
        }

        destX = handoff.ArriveX + sx * (fromX - handoff.TriggerX);
        destY = handoff.ArriveY + sy * (fromY - handoff.TriggerY);
    }

    /// <summary>Reverse tip for the same corridor pair (used for into-dest direction).</summary>
    public static bool TryFindReverseHandoff(CorridorHandoff forward, out CorridorHandoff reverse)
    {
        reverse = null!;
        foreach (var h in Handoffs)
        {
            if (!string.Equals(h.FromZoneId, forward.ToZoneId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(h.ToZoneId, forward.FromZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (MathF.Abs(h.TriggerX - forward.ArriveX) <= 3f &&
                MathF.Abs(h.TriggerY - forward.ArriveY) <= 3f)
            {
                reverse = h;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolves the handoff used for a soft client rebase after an authoritative zone flip
    /// (player was near the from tip; now lives at the destination mouth).
    /// </summary>
    public static bool TryFindHandoffForSoftTransfer(
        string? fromZoneId,
        string? toZoneId,
        float fromX,
        float fromY,
        out CorridorHandoff handoff)
    {
        handoff = null!;
        if (string.IsNullOrWhiteSpace(fromZoneId) || string.IsNullOrWhiteSpace(toZoneId))
        {
            return false;
        }

        CorridorHandoff? best = null;
        var bestDistSq = 64f * 64f;
        foreach (var h in Handoffs)
        {
            if (!string.Equals(h.FromZoneId, fromZoneId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(h.ToZoneId, toZoneId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dx = fromX - h.TriggerX;
            var dy = fromY - h.TriggerY;
            var distSq = dx * dx + dy * dy;
            if (distSq > bestDistSq)
            {
                continue;
            }

            bestDistSq = distSq;
            best = h;
        }

        if (best is null)
        {
            return false;
        }

        handoff = best;
        return true;
    }

    /// <summary>All path/road/sign/flora tiles keyed for seeding (additive per zone).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<WorldTile>> BuildAllTilesByZone()
    {
        var map = new Dictionary<string, List<WorldTile>>(StringComparer.OrdinalIgnoreCase);
        void Add(string zoneId, IEnumerable<WorldTile> tiles)
        {
            if (!map.TryGetValue(zoneId, out var list))
            {
                list = [];
                map[zoneId] = list;
            }

            list.AddRange(tiles);
        }

        Add(SacredValleyZoneCatalog.Ids.Wei, BuildWeiRoads());
        Add(SacredValleyZoneCatalog.Ids.Li, BuildLiRoads());
        Add(SacredValleyZoneCatalog.Ids.Kazan, BuildKazanRoads());
        Add(SacredValleyZoneCatalog.Ids.Floor, BuildFloorCrossroads());
        Add(SacredValleyZoneCatalog.Ids.Floor, BuildFloorComplexLobeTrails());
        Add(SacredValleyZoneCatalog.Ids.SevenYearFestival, BuildFestivalRoads());
        Add(SacredValleyZoneCatalog.Ids.BorderYoma, BuildBorderApproaches(SacredValleyZoneCatalog.Ids.BorderYoma));
        Add(SacredValleyZoneCatalog.Ids.BorderSamara, BuildBorderApproaches(SacredValleyZoneCatalog.Ids.BorderSamara));
        Add(SacredValleyZoneCatalog.Ids.BorderSamara, BuildSamaraComplexTrails());
        Add(SacredValleyZoneCatalog.Ids.BorderYoma, BuildYomaComplexTrails());
        Add(SacredValleyZoneCatalog.Ids.BorderGreatfather, BuildBorderApproaches(SacredValleyZoneCatalog.Ids.BorderGreatfather));
        Add(SacredValleyZoneCatalog.Ids.BorderVenture, BuildBorderApproaches(SacredValleyZoneCatalog.Ids.BorderVenture));
        Add(SacredValleyZoneCatalog.Ids.BorderVenture, BuildVentureComplexTrails());
        Add(SacredValleyZoneCatalog.Ids.FallenLeaf, BuildSchoolApproach(SacredValleyZoneCatalog.Ids.FallenLeaf));
        Add(SacredValleyZoneCatalog.Ids.HeavensGlory, BuildSchoolApproach(SacredValleyZoneCatalog.Ids.HeavensGlory));
        Add(SacredValleyZoneCatalog.Ids.HolyWind, BuildSchoolApproach(SacredValleyZoneCatalog.Ids.HolyWind));
        Add(SacredValleyZoneCatalog.Ids.GoldenSword, BuildSchoolApproach(SacredValleyZoneCatalog.Ids.GoldenSword));
        Add(SacredValleyZoneCatalog.Ids.Wei, BuildWeiComplexShoulderTrails());
        Add(SacredValleyZoneCatalog.Ids.Li, BuildLiComplexWestTrail());
        Add(SacredValleyZoneCatalog.Ids.Kazan, BuildKazanComplexNorthTrail());

        // Signs + sparse roadside interest last (skip occupied XY).
        foreach (var sign in Signs)
        {
            Add(sign.ZoneId, [MakeProp(sign.ZoneId, sign.TileX, sign.TileY, WorldTileTypes.Signpost)]);
        }

        Add(SacredValleyZoneCatalog.Ids.Floor, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.Floor, density: 0.55f));
        Add(SacredValleyZoneCatalog.Ids.BorderYoma, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.BorderYoma, density: 0.7f));
        Add(SacredValleyZoneCatalog.Ids.BorderSamara, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.BorderSamara, density: 0.7f));
        Add(SacredValleyZoneCatalog.Ids.BorderGreatfather, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.BorderGreatfather, density: 0.75f));
        Add(SacredValleyZoneCatalog.Ids.BorderVenture, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.BorderVenture, density: 0.65f));
        // Clan hearts: very sparse (net care near Wei — no extra forest ring).
        Add(SacredValleyZoneCatalog.Ids.Wei, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.Wei, density: 0.2f, outerOnly: true));
        Add(SacredValleyZoneCatalog.Ids.Li, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.Li, density: 0.35f, outerOnly: true));
        Add(SacredValleyZoneCatalog.Ids.Kazan, BuildRoadsideFlora(SacredValleyZoneCatalog.Ids.Kazan, density: 0.3f, outerOnly: true));

        return map.ToDictionary(
            kv => kv.Key,
            kv => (IReadOnlyList<WorldTile>)DedupCells(kv.Value),
            StringComparer.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<WorldTile> BuildAllTiles() =>
        BuildAllTilesByZone().SelectMany(kv => kv.Value).ToArray();

    /// <summary>XY cells that should clear natural props before road floors land (Wei corridors).</summary>
    public static IReadOnlyList<(string ZoneId, int X, int Y)> CorridorClearCells()
    {
        var cells = new HashSet<(string, int, int)>();
        foreach (var (zoneId, tiles) in BuildAllTilesByZone())
        {
            foreach (var t in tiles)
            {
                if (WorldTileTypes.IsFloor(t.TileType) || t.TileType == WorldTileTypes.Signpost)
                {
                    cells.Add((zoneId, t.TileX, t.TileY));
                }
            }
        }

        return cells.ToArray();
    }

    // --- Clan roads ---

    private static IReadOnlyList<WorldTile> BuildWeiRoads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Wei;
        // Thin 1-wide cardinal spokes to corridor tips (net-conscious — no forest densify).
        // North → Festival; south → Floor; east → Samara; west → Yoma.
        Line(list, zone, 0, 15, 0, CorridorReach);
        Line(list, zone, 0, -8, 0, -CorridorReach);
        Line(list, zone, 8, 0, CorridorReach, 0);
        Line(list, zone, -8, 0, -CorridorReach, 0);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildLiRoads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Li;
        // South gate approach past y=-14 → Floor (keep 3-wide near gate, 1-wide beyond).
        Line(list, zone, 0, -15, 0, -CorridorReach);
        Line(list, zone, -1, -15, -1, -22);
        Line(list, zone, 1, -15, 1, -22);
        // North → Greatfather / Holy Wind; west → Venture / Kazan link.
        Line(list, zone, 0, 11, 0, CorridorReach);
        Line(list, zone, -11, 0, -CorridorReach, 0);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildKazanRoads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Kazan;
        // North Venture road past adit gate → BorderVenture; east → Floor.
        Line(list, zone, 0, 10, 0, CorridorReach);
        Line(list, zone, 4, 0, CorridorReach, 0);
        // Short south spur from plaza (no handoff — local only).
        Line(list, zone, 0, -4, 0, -10);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildFloorCrossroads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Floor;
        // Cardinal triangle hub: Wei N, Li S, Kazan W, borders/Festival E + NE spur.
        Line(list, zone, 0, 1, 0, CorridorReach);
        Line(list, zone, 0, -1, 0, -CorridorReach);
        Line(list, zone, -1, 0, -CorridorReach, 0);
        Line(list, zone, 1, 0, CorridorReach, 0);
        // Soft triangle diagonals (visual links; short).
        Diag(list, zone, 2, 2, 8, 8);
        Diag(list, zone, -2, 2, -8, 8);
        Diag(list, zone, -2, -2, -8, -8);
        Diag(list, zone, 2, -2, 8, -8);
        // NE spur toward Festival (does not steal the east arm tip).
        Diag(list, zone, 10, 10, StubReach, StubReach);
        return list;
    }

    /// <summary>Curved trails through Floor NE/NW lobes that fill former AABB voids toward borders.</summary>
    private static IReadOnlyList<WorldTile> BuildFloorComplexLobeTrails()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Floor;
        // NE lobe: hub → Samara south face (gx≈95, gy≈120).
        Curve(list, zone, 20, 20, 70, 55, 95, 118);
        Polyline(list, zone, (95, 118), (100, 120), (105, 118));
        // NW lobe → Yoma.
        Curve(list, zone, -20, 20, -70, 55, -95, 118);
        Polyline(list, zone, (-95, 118), (-100, 120), (-105, 118));
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildSamaraComplexTrails()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.BorderSamara;
        // Local: meet Floor at south-west, curve up to school road.
        Curve(list, zone, -45, -55, -20, -20, 0, -8);
        Curve(list, zone, 0, 8, 8, 25, 0, StubReach);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildYomaComplexTrails()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.BorderYoma;
        Curve(list, zone, 45, -55, 20, -20, 0, -8);
        Curve(list, zone, 0, 8, -8, 25, 0, StubReach);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildVentureComplexTrails()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.BorderVenture;
        // South toward Kazan tip + east hint toward Li graph link (still membership via Kazan).
        Curve(list, zone, 40, -50, 20, -20, 0, -8);
        Curve(list, zone, 48, 0, 30, 10, 8, 8);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildWeiComplexShoulderTrails()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Wei;
        // Soft S-curves along existing cardinal spokes (still 1-wide — net care); tips stay at ±80.
        Curve(list, zone, 20, 4, 48, 10, CorridorReach, 0);
        Curve(list, zone, -20, 4, -48, 10, -CorridorReach, 0);
        // North shoulders toward Festival widened entrance.
        Curve(list, zone, 6, 40, 18, 70, 12, CorridorReach);
        Curve(list, zone, -6, 40, -18, 70, -12, CorridorReach);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildLiComplexWestTrail()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Li;
        Curve(list, zone, -20, 4, -55, 15, -95, 0);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildKazanComplexNorthTrail()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.Kazan;
        Curve(list, zone, 4, 30, 15, 70, 0, CorridorReach);
        Curve(list, zone, -10, 40, -25, 75, -20, 100);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildFestivalRoads()
    {
        var list = new List<WorldTile>();
        const string zone = SacredValleyZoneCatalog.Ids.SevenYearFestival;
        // East → Wei; south → Floor.
        Line(list, zone, 10, 0, StubReach, 0);
        Line(list, zone, 0, -13, 0, -StubReach);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildBorderApproaches(string zoneId)
    {
        var list = new List<WorldTile>();
        // Cardinal approaches out to stub tips (clan/school handoffs).
        Line(list, zoneId, 0, 1, 0, StubReach);
        Line(list, zoneId, 0, -1, 0, -StubReach);
        Line(list, zoneId, 1, 0, StubReach, 0);
        Line(list, zoneId, -1, 0, -StubReach, 0);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildSchoolApproach(string zoneId)
    {
        var list = new List<WorldTile>();
        // Courtyard → south exit toward connected border.
        Line(list, zoneId, 0, 1, 0, 4);
        Line(list, zoneId, 0, -1, 0, -StubReach);
        return list;
    }

    private static IReadOnlyList<WorldTile> BuildRoadsideFlora(string zoneId, float density, bool outerOnly = false)
    {
        var list = new List<WorldTile>();
        var rng = new Random(HashCode.Combine(zoneId, 0x51A7));
        // Hand-picked roadside spots — sparse, never a second Wei forest ring.
        (int X, int Y, string Type)[] spots =
        [
            (3, 6, WorldTileTypes.Herb), (5, 4, WorldTileTypes.Flower), (-4, 7, WorldTileTypes.Bush),
            (6, -3, WorldTileTypes.Sapling), (-6, -5, WorldTileTypes.Herb), (4, -7, WorldTileTypes.Flower),
            (-5, 3, WorldTileTypes.Vine), (7, 1, WorldTileTypes.Bush), (-7, -2, WorldTileTypes.Herb),
            (2, 11, WorldTileTypes.Flower), (-3, 12, WorldTileTypes.Bush), (3, -12, WorldTileTypes.Herb),
            (-2, -13, WorldTileTypes.Flower), (11, 2, WorldTileTypes.Sapling), (-11, -1, WorldTileTypes.Bush),
            (9, 5, WorldTileTypes.Herb), (-9, 6, WorldTileTypes.Flower), (8, -6, WorldTileTypes.Vine),
            (-8, -8, WorldTileTypes.Herb), (12, -4, WorldTileTypes.Bush)
        ];

        foreach (var (x, y, type) in spots)
        {
            if (outerOnly && Math.Max(Math.Abs(x), Math.Abs(y)) < 10)
            {
                continue;
            }

            if (rng.NextDouble() > density)
            {
                continue;
            }

            list.Add(MakeProp(zoneId, x, y, type));
        }

        // Harder borders get occasional thornvine / sword bramble farther out.
        if (zoneId.Contains("Border", StringComparison.OrdinalIgnoreCase) && density >= 0.65f)
        {
            list.Add(MakeProp(zoneId, 5, 6, WorldTileTypes.Thornvine));
            list.Add(MakeProp(zoneId, -6, -7, WorldTileTypes.SwordBramble));
        }

        return list;
    }

    // --- Travelers & wildlife ---

    public static readonly Guid FloorCourierId = Guid.Parse("a4000001-0000-4000-8000-000000000001");
    public static readonly Guid WeiRoadPeddlerId = Guid.Parse("a4000001-0000-4000-8000-000000000002");
    public static readonly Guid LiRiverRunnerId = Guid.Parse("a4000001-0000-4000-8000-000000000003");
    public static readonly Guid KazanOreHaulerId = Guid.Parse("a4000001-0000-4000-8000-000000000004");
    public static readonly Guid VentureWayfarerId = Guid.Parse("a4000001-0000-4000-8000-000000000005");
    public static readonly Guid FestivalHeraldId = Guid.Parse("a4000001-0000-4000-8000-000000000006");

    public const string FloorCourierTemplate = "path-courier-floor";
    public const string WeiRoadPeddlerTemplate = "path-peddler-wei";
    public const string LiRiverRunnerTemplate = "path-runner-li";
    public const string KazanOreHaulerTemplate = "path-hauler-kazan";
    public const string VentureWayfarerTemplate = "path-wayfarer-venture";
    public const string FestivalHeraldTemplate = "path-herald-festival";

    /// <summary>
    /// Traveling NPCs that walk road waypoints within a zone (no cross-zone teleport).
    /// Some offer deliver quests between towns.
    /// </summary>
    public static IReadOnlyList<NpcDefinition> BuildTravelers()
    {
        var floor = SacredValleyZoneCatalog.Ids.Floor;
        var wei = SacredValleyZoneCatalog.Ids.Wei;
        var li = SacredValleyZoneCatalog.Ids.Li;
        var kazan = SacredValleyZoneCatalog.Ids.Kazan;
        var venture = SacredValleyZoneCatalog.Ids.BorderVenture;
        var festival = SacredValleyZoneCatalog.Ids.SevenYearFestival;

        return
        [
            Traveler(
                FloorCourierId, FloorCourierTemplate, "Courier Hesh",
                floor, homeX: 0f, homeY: 0f,
                dayX: 0f, dayY: 10f, duskX: 0f, duskY: -10f,
                "#fcd34d", "📨",
                "Roads meet here — Wei north, Li south, Kazan west. I run parcels; fetch trail bread if you want work.",
                quests: [QuestCatalog.PathTrailBreadId]),
            Traveler(
                WeiRoadPeddlerId, WeiRoadPeddlerTemplate, "Peddler Nira",
                wei, homeX: 0f, homeY: 16f,
                dayX: 0f, dayY: 12f, duskX: 10f, duskY: 0f,
                "#e9d5ff", "🎒",
                "Between Wei and the Floor — fox-tail ribbons cheap, news cheaper. Need Orus fruit for the Festival stalls?",
                quests: [QuestCatalog.PathFestivalFruitId]),
            Traveler(
                LiRiverRunnerId, LiRiverRunnerTemplate, "Runner Solla",
                li, homeX: 0f, homeY: -16f,
                dayX: 0f, dayY: -12f, duskX: -10f, duskY: 0f,
                "#86efac", "🏃",
                "South gate to the Floor — venom roads run wet. Bring Plant Fiber and I'll tip you toward Holy Wind.",
                quests: [QuestCatalog.PathRiverFiberId]),
            Traveler(
                KazanOreHaulerId, KazanOreHaulerTemplate, "Hauler Gorr",
                kazan, homeX: 0f, homeY: 14f,
                dayX: 0f, dayY: 11f, duskX: 8f, duskY: 0f,
                "#a8a29e", "🪨",
                "Venture road out of the adit. Rough Stone for the Floor smithies — pay in scales.",
                quests: [QuestCatalog.PathOreParcelId]),
            Traveler(
                VentureWayfarerId, VentureWayfarerTemplate, "Wayfarer Kett",
                venture, homeX: 0f, homeY: 0f,
                dayX: 0f, dayY: 6f, duskX: 6f, duskY: 0f,
                "#fca5a5", "🗺",
                "Venture Border — Kazan, Golden Sword, and a Li spur. Beasts get meaner off the clan roads.",
                quests: [QuestCatalog.PathBorderSalveId]),
            Traveler(
                FestivalHeraldId, FestivalHeraldTemplate, "Herald Venn",
                festival, homeX: 10f, homeY: 0f,
                dayX: 12f, dayY: 0f, duskX: 0f, duskY: -14f,
                "#fde68a", "📯",
                "Festival gates open year-round. Walk the Wei road east, Floor road south — compete when the drums call.",
                quests: [])
        ];
    }

    public static IReadOnlyList<NpcDefinition> BuildPathWildlife() =>
        SacredBeastCatalog.BuildPathNetworkWildlife();

    // --- tile helpers ---

    private static void Line(List<WorldTile> list, string zoneId, int x0, int y0, int x1, int y1)
    {
        var dx = Math.Sign(x1 - x0);
        var dy = Math.Sign(y1 - y0);
        var x = x0;
        var y = y0;
        // Allow full CorridorReach spokes (~80) plus margin; old guard 64 truncated tips.
        var maxSteps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)) + 2;
        var guard = 0;
        while (true)
        {
            list.Add(MakeFloor(zoneId, x, y));
            if (x == x1 && y == y1)
            {
                break;
            }

            if (dx != 0)
            {
                x += dx;
            }

            if (dy != 0)
            {
                y += dy;
            }

            if (++guard > maxSteps)
            {
                break;
            }
        }
    }

    private static void Diag(List<WorldTile> list, string zoneId, int x0, int y0, int x1, int y1)
    {
        var steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        for (var i = 0; i <= steps; i++)
        {
            var x = x0 + (int)MathF.Round((x1 - x0) * (i / (float)steps));
            var y = y0 + (int)MathF.Round((y1 - y0) * (i / (float)steps));
            list.Add(MakeFloor(zoneId, x, y));
        }
    }

    /// <summary>Quadratic Bezier trail (curved reconnects through complex zone lobes).</summary>
    private static void Curve(
        List<WorldTile> list,
        string zoneId,
        int x0,
        int y0,
        int cx,
        int cy,
        int x1,
        int y1)
    {
        var steps = Math.Max(
            Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)),
            Math.Max(Math.Abs(cx - x0), Math.Abs(cy - y0))) + 4;
        steps = Math.Clamp(steps, 8, 160);
        var prevX = x0;
        var prevY = y0;
        list.Add(MakeFloor(zoneId, x0, y0));
        for (var i = 1; i <= steps; i++)
        {
            var t = i / (float)steps;
            var u = 1f - t;
            var x = (int)MathF.Round(u * u * x0 + 2f * u * t * cx + t * t * x1);
            var y = (int)MathF.Round(u * u * y0 + 2f * u * t * cy + t * t * y1);
            if (x == prevX && y == prevY)
            {
                continue;
            }

            // Fill gaps so the curve stays contiguous for walking.
            Diag(list, zoneId, prevX, prevY, x, y);
            prevX = x;
            prevY = y;
        }
    }

    private static void Polyline(List<WorldTile> list, string zoneId, params (int X, int Y)[] points)
    {
        if (points.Length == 0)
        {
            return;
        }

        for (var i = 1; i < points.Length; i++)
        {
            Diag(list, zoneId, points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y);
        }
    }

    private static WorldTile MakeFloor(string zoneId, int x, int y)
    {
        var ground = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
        // Prefer flat Z0 pads where villages sculpted them; else ground to heightfield.
        var z = WorldTileTypes.SnapZ(MathF.Abs(ground) < 0.35f ? 0f : ground);
        var maxHp = WorldTileTypes.GetDefaultMaxHealth(WorldTileTypes.StoneFloor);
        return new WorldTile
        {
            Id = Guid.NewGuid(),
            ZoneId = zoneId,
            TileX = x,
            TileY = y,
            Z = z,
            TileType = WorldTileTypes.StoneFloor,
            Health = maxHp,
            MaxHealth = maxHp,
            UpdatedAt = DateTime.UtcNow
        };
    }

    private static WorldTile MakeProp(string zoneId, int x, int y, string type)
    {
        var ground = TerrainHeightmap.EvaluateBaseZ(zoneId, x + 0.5f, y + 0.5f);
        var z = WorldTileTypes.SnapZ(WorldTileTypes.ResolveGroundedPropZ(type, 0f, ground));
        var maxHp = WorldTileTypes.GetDefaultMaxHealth(type);
        return new WorldTile
        {
            Id = Guid.NewGuid(),
            ZoneId = zoneId,
            TileX = x,
            TileY = y,
            Z = z,
            TileType = type,
            Health = maxHp,
            MaxHealth = maxHp,
            UpdatedAt = DateTime.UtcNow
        };
    }

    private static List<WorldTile> DedupCells(List<WorldTile> tiles)
    {
        var seen = new HashSet<(int X, int Y, int Z)>();
        var result = new List<WorldTile>(tiles.Count);
        // Prefer floors over props when both claim a cell at same Z.
        foreach (var t in tiles.OrderBy(t => WorldTileTypes.IsFloor(t.TileType) ? 0 : 1))
        {
            var key = (t.TileX, t.TileY, WorldTileTypes.ToZKey(t.Z));
            if (!seen.Add(key))
            {
                continue;
            }

            result.Add(t);
        }

        return result;
    }

    private static float GroundZ(string zoneId, float x, float y) =>
        MathF.Round(TerrainHeightmap.EvaluateBaseZ(zoneId, x, y), 3);

    private static NpcDefinition Traveler(
        Guid id,
        string templateId,
        string name,
        string zoneId,
        float homeX,
        float homeY,
        float dayX,
        float dayY,
        float duskX,
        float duskY,
        string color,
        string glyph,
        string greeting,
        IReadOnlyList<string>? quests = null)
    {
        var homeZ = GroundZ(zoneId, homeX, homeY);
        var dayZ = GroundZ(zoneId, dayX, dayY);
        var duskZ = GroundZ(zoneId, duskX, duskY);
        return new(
            Id: id,
            TemplateId: templateId,
            Name: name,
            Role: NpcRoles.Villager,
            ZoneId: zoneId,
            HomeX: homeX,
            HomeY: homeY,
            HomeZ: homeZ,
            MaxHealth: 70f,
            IsHostile: false,
            CanTalk: true,
            OffersShop: false,
            ShopId: null,
            OfferedQuestIds: quests ?? [],
            Schedule:
            [
                new NpcScheduleEntry(6f, 14f, NpcDutyKinds.Patrol, dayX, dayY, dayZ),
                new NpcScheduleEntry(14f, 22f, NpcDutyKinds.Patrol, duskX, duskY, duskZ),
                new NpcScheduleEntry(22f, 6f, NpcDutyKinds.Sleep, homeX, homeY, homeZ)
            ],
            Greeting: greeting,
            IconGlyph: glyph,
            ColorHex: color);
    }
}
