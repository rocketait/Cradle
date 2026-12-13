using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Mutable, data-driven NPC template + shop overlays for admin tooling.
/// Seeded from starter catalogs; live edits apply immediately in TickEngine.
/// </summary>
public sealed class NpcAdminCatalog
{
    private readonly Dictionary<string, NpcTemplateTuning> _templates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ShopTuning> _shops = new(StringComparer.OrdinalIgnoreCase);
    private float _guardAggroThreshold = GuardRules.AggroThreshold;

    public float GuardAggroThreshold
    {
        get => _guardAggroThreshold;
        set => _guardAggroThreshold = Math.Clamp(value, 1f, 500f);
    }

    public static NpcAdminCatalog CreateDefault()
    {
        var catalog = new NpcAdminCatalog();
        catalog.ResetToDefaults();
        return catalog;
    }

    public void ResetToDefaults()
    {
        _templates.Clear();
        _shops.Clear();
        _guardAggroThreshold = GuardRules.AggroThreshold;

        SeedTemplate(NpcCatalog.ElderMiraTemplate, "Elder Mira", NpcRoles.Villager, 80f, 0f,
            NpcAiBehaviors.Flee, aggro: 2.5f, fleeRatio: 0.55f,
            eatStart: 12f, eatEnd: 13f, eatX: 7.5f, eatY: -3.5f,
            sleepStart: 21f, sleepEnd: 5f, sleepX: 5.5f, sleepY: -3.5f);

        SeedTemplate(NpcCatalog.FarmerHaoTemplate, "Farmer Hao", NpcRoles.Farmer, 70f, 0f,
            NpcAiBehaviors.Flee, aggro: 2.5f, fleeRatio: 0.5f,
            eatStart: 11.5f, eatEnd: 12.5f, eatX: 7f, eatY: -1.5f,
            sleepStart: 20f, sleepEnd: 5f, sleepX: 1.5f, sleepY: 2.5f);

        SeedTemplate(NpcCatalog.CrafterLinTemplate, "Crafter Lin", NpcRoles.Crafter, 75f, 0f,
            NpcAiBehaviors.Retaliate, aggro: 2.8f, fleeRatio: 0.4f,
            eatStart: 12.5f, eatEnd: 13.5f, eatX: 8f, eatY: -3f,
            sleepStart: 21f, sleepEnd: 6f, sleepX: 10.5f, sleepY: -3.5f);

        SeedTemplate(NpcCatalog.GuardShenTemplate, "Guard Shen", NpcRoles.Guard, 120f, 0f,
            NpcAiBehaviors.Retaliate, aggro: 5f, fleeRatio: 0.15f,
            guardRadius: 10f, patrolRadius: 8f,
            eatStart: 13f, eatEnd: 13.75f, eatX: 7.5f, eatY: -2f,
            sleepStart: null, sleepEnd: null, sleepX: null, sleepY: null);

        SeedTemplate(NpcCatalog.MerchantWeiTemplate, "Merchant Wei", NpcRoles.Merchant, 65f, 0f,
            NpcAiBehaviors.Flee, aggro: 2.2f, fleeRatio: 0.6f,
            eatStart: 12f, eatEnd: 12.75f, eatX: 11f, eatY: -2f,
            sleepStart: 21.5f, sleepEnd: 6.5f, sleepX: 9.5f, sleepY: -3.5f);

        SeedTemplate(NpcCatalog.ValleyRatTemplate, "Valley Rat", NpcRoles.Vermin, 28f, 8f,
            NpcAiBehaviors.Aggressive, aggro: 3.5f, fleeRatio: 0.25f,
            loot:
            [
                // Climb-first vermin scraps — meat is reliable; fiber/scale are chance rolls.
                new NpcLootEntry(ResourceDropRules.RawMeatId, 1, 1, 1f),
                new NpcLootEntry(ResourceDropRules.PlantFiberId, 1, 2, 0.55f),
                new NpcLootEntry("lowgrade-scale", 1, 1, 0.25f)
            ]);

        foreach (var shop in ShopCatalog.BuildDefaultShops())
        {
            _shops[shop.Id] = shop;
        }
    }

    public IReadOnlyList<NpcTemplateTuning> GetTemplates() =>
        _templates.Values.OrderBy(t => t.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(t => t.Clone())
            .ToArray();

    public NpcTemplateTuning? GetTemplate(string templateId) =>
        _templates.TryGetValue(templateId, out var t) ? t.Clone() : null;

    public bool TryGetTemplateLive(string templateId, out NpcTemplateTuning tuning) =>
        _templates.TryGetValue(templateId, out tuning!);

    public IReadOnlyList<ShopTuning> GetShops() =>
        _shops.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(s => s.Clone())
            .ToArray();

    public ShopTuning? GetShop(string shopId) =>
        _shops.TryGetValue(shopId, out var s) ? s.Clone() : null;

    public bool TryUpdateTemplate(string templateId, NpcTemplateTuningUpdateRequest req, out NpcTemplateTuning? updated)
    {
        updated = null;
        if (!_templates.TryGetValue(templateId, out var live))
        {
            return false;
        }

        if (req.MaxHealth is float hp)
        {
            live.MaxHealth = Math.Clamp(hp, 1f, 5000f);
        }

        if (req.KillXp is float xp)
        {
            live.KillXp = Math.Clamp(xp, 0f, 100000f);
        }

        if (!string.IsNullOrWhiteSpace(req.AiBehavior))
        {
            live.AiBehavior = NpcAiBehaviors.Normalize(req.AiBehavior);
        }

        if (req.AggroRadius is float ar)
        {
            live.AggroRadius = Math.Clamp(ar, 0.5f, 40f);
        }

        if (req.FleeHealthRatio is float fr)
        {
            live.FleeHealthRatio = Math.Clamp(fr, 0.05f, 0.95f);
        }

        if (req.GuardRadius is float gr)
        {
            live.GuardRadius = Math.Clamp(gr, 1f, 40f);
        }

        if (req.PatrolRadius is float pr)
        {
            live.PatrolRadius = Math.Clamp(pr, 1f, 40f);
        }

        if (req.Loot is not null)
        {
            live.Loot = req.Loot
                .Where(l => !string.IsNullOrWhiteSpace(l.ItemDefinitionId))
                .Select(l => new NpcLootEntry(
                    l.ItemDefinitionId.Trim(),
                    Math.Clamp(l.MinQuantity, 0, 99),
                    Math.Clamp(Math.Max(l.MinQuantity, l.MaxQuantity), 0, 99),
                    Math.Clamp(l.DropChance, 0f, 1f)))
                .ToList();
        }

        if (req.ClearEat)
        {
            live.EatStartHour = live.EatEndHour = null;
            live.EatWaypointX = live.EatWaypointY = live.EatWaypointZ = null;
        }
        else
        {
            if (req.EatStartHour is float es)
            {
                live.EatStartHour = NormalizeHour(es);
            }

            if (req.EatEndHour is float ee)
            {
                live.EatEndHour = NormalizeHour(ee);
            }

            if (req.EatWaypointX is float ex)
            {
                live.EatWaypointX = ex;
            }

            if (req.EatWaypointY is float ey)
            {
                live.EatWaypointY = ey;
            }

            if (req.EatWaypointZ is float ez)
            {
                live.EatWaypointZ = ez;
            }
        }

        if (req.ClearSleep)
        {
            live.SleepStartHour = live.SleepEndHour = null;
            live.SleepWaypointX = live.SleepWaypointY = live.SleepWaypointZ = null;
        }
        else
        {
            if (req.SleepStartHour is float ss)
            {
                live.SleepStartHour = NormalizeHour(ss);
            }

            if (req.SleepEndHour is float se)
            {
                live.SleepEndHour = NormalizeHour(se);
            }

            if (req.SleepWaypointX is float sx)
            {
                live.SleepWaypointX = sx;
            }

            if (req.SleepWaypointY is float sy)
            {
                live.SleepWaypointY = sy;
            }

            if (req.SleepWaypointZ is float sz)
            {
                live.SleepWaypointZ = sz;
            }
        }

        updated = live.Clone();
        return true;
    }

    public bool TryUpdateShopStock(string shopId, ShopStockUpdateRequest req, out ShopTuning? updated)
    {
        updated = null;
        if (!_shops.TryGetValue(shopId, out var shop) ||
            string.IsNullOrWhiteSpace(req.ItemDefinitionId))
        {
            return false;
        }

        var itemId = req.ItemDefinitionId.Trim();
        var idx = shop.Stock.FindIndex(s =>
            string.Equals(s.ItemDefinitionId, itemId, StringComparison.OrdinalIgnoreCase));

        if (req.Remove)
        {
            if (idx < 0)
            {
                return false;
            }

            shop.Stock.RemoveAt(idx);
            updated = shop.Clone();
            return true;
        }

        if (idx < 0)
        {
            shop.Stock.Add(new ShopStockTuning
            {
                ItemDefinitionId = itemId,
                BuyPriceScales = Math.Max(0, req.BuyPriceScales ?? 1),
                SellPriceScales = Math.Max(0, req.SellPriceScales ?? 0),
                StockQuantity = Math.Max(0, req.StockQuantity ?? 10)
            });
        }
        else
        {
            var line = shop.Stock[idx];
            if (req.BuyPriceScales is int buy)
            {
                line.BuyPriceScales = Math.Max(0, buy);
            }

            if (req.SellPriceScales is int sell)
            {
                line.SellPriceScales = Math.Max(0, sell);
            }

            if (req.StockQuantity is int qty)
            {
                line.StockQuantity = Math.Max(0, qty);
            }
        }

        updated = shop.Clone();
        return true;
    }

    public ShopDefinition? ResolveShopDefinition(string shopId) =>
        _shops.TryGetValue(shopId, out var shop) ? shop.ToDefinition() : ShopCatalog.Get(shopId);

    public void ApplyToActor(NpcActor npc)
    {
        if (!_templates.TryGetValue(npc.TemplateId, out var t))
        {
            return;
        }

        var ratio = npc.MaxHealth > 0.01f ? Math.Clamp(npc.Health / npc.MaxHealth, 0f, 1f) : 1f;
        npc.MaxHealth = t.MaxHealth;
        npc.Health = MathF.Max(1f, MathF.Round(t.MaxHealth * ratio, 1));
        npc.AiBehavior = NpcAiBehaviors.Normalize(t.AiBehavior);
        npc.AggroRadius = t.AggroRadius;
        npc.FleeHealthRatio = t.FleeHealthRatio;
        npc.GuardRadius = t.GuardRadius;
        npc.PatrolRadius = t.PatrolRadius;
        npc.KillXp = t.KillXp;
        npc.Loot = t.Loot.ToArray();
        npc.Schedule = MergeLifestyleSchedule(npc.Schedule, t);
    }

    public static IReadOnlyList<NpcScheduleEntry> MergeLifestyleSchedule(
        IReadOnlyList<NpcScheduleEntry> baseSchedule,
        NpcTemplateTuning tuning)
    {
        var list = baseSchedule.ToList();

        // Strip previous eat/sleep overlays so re-apply is idempotent.
        list.RemoveAll(e =>
            string.Equals(e.DutyKind, NpcDutyKinds.Eat, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(e.DutyKind, NpcDutyKinds.Sleep, StringComparison.OrdinalIgnoreCase));

        if (tuning.EatStartHour is float eatStart &&
            tuning.EatEndHour is float eatEnd &&
            tuning.EatWaypointX is float eatX &&
            tuning.EatWaypointY is float eatY)
        {
            list.Insert(0, new NpcScheduleEntry(
                eatStart,
                eatEnd,
                NpcDutyKinds.Eat,
                eatX,
                eatY,
                tuning.EatWaypointZ ?? 0f));
        }

        if (tuning.SleepStartHour is float sleepStart &&
            tuning.SleepEndHour is float sleepEnd &&
            tuning.SleepWaypointX is float sleepX &&
            tuning.SleepWaypointY is float sleepY)
        {
            list.Insert(0, new NpcScheduleEntry(
                sleepStart,
                sleepEnd,
                NpcDutyKinds.Sleep,
                sleepX,
                sleepY,
                tuning.SleepWaypointZ ?? 0f));
        }

        return list;
    }

    private void SeedTemplate(
        string templateId,
        string name,
        string role,
        float maxHealth,
        float killXp,
        string ai,
        float aggro,
        float fleeRatio,
        float guardRadius = 8f,
        float patrolRadius = 6f,
        float? eatStart = null,
        float? eatEnd = null,
        float? eatX = null,
        float? eatY = null,
        float? sleepStart = null,
        float? sleepEnd = null,
        float? sleepX = null,
        float? sleepY = null,
        IReadOnlyList<NpcLootEntry>? loot = null)
    {
        _templates[templateId] = new NpcTemplateTuning
        {
            TemplateId = templateId,
            DisplayName = name,
            Role = role,
            MaxHealth = maxHealth,
            KillXp = killXp,
            AiBehavior = ai,
            AggroRadius = aggro,
            FleeHealthRatio = fleeRatio,
            GuardRadius = guardRadius,
            PatrolRadius = patrolRadius,
            Loot = loot?.ToList() ?? new List<NpcLootEntry>(),
            EatStartHour = eatStart,
            EatEndHour = eatEnd,
            EatWaypointX = eatX,
            EatWaypointY = eatY,
            EatWaypointZ = 0f,
            SleepStartHour = sleepStart,
            SleepEndHour = sleepEnd,
            SleepWaypointX = sleepX,
            SleepWaypointY = sleepY,
            SleepWaypointZ = 0f
        };
    }

    private static float NormalizeHour(float hour)
    {
        var h = hour % 24f;
        return h < 0f ? h + 24f : h;
    }
}
