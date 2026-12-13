using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Pure, deterministic inventory rules engine: evaluates container availability (stage gates,
/// Channel Burn lockout, equipped state, 3D proximity), enforces item bulk/weight/slot constraints,
/// computes Hands carry encumbrance, and guarantees Soulspace privacy.
/// </summary>
public static class InventoryRules
{
    public const float WorldContainerReachDistance = 3.5f;
    public const float WorldContainerMaxVerticalDelta = 1.25f;

    /// <summary>
    /// Starter SQL item definitions seeded once on a brand-new database (<c>dbo.ItemDefinitions</c>).
    /// Covers Tiny/Small (Pockets), Medium (Backpack/Soulspace), and Large/Huge (Hands/Cart/Chest) items,
    /// plus rune / soulsmith MVP catalogs.
    /// </summary>
    public static IReadOnlyList<ItemDefinition> BuildStarterItemDefinitions()
    {
        var items = new List<ItemDefinition>(BuildCoreStarterItemDefinitions());
        items.AddRange(RuneCatalog.BuildItemDefinitions());
        items.AddRange(SoulsmithCatalog.BuildItemDefinitions());
        return items;
    }

    private static IReadOnlyList<ItemDefinition> BuildCoreStarterItemDefinitions() =>
    [
        // --- Tiny & Small (ideal for Pockets!) ---
        new ItemDefinition
        {
            Id = "lowgrade-scale",
            Name = "Lowgrade Scale",
            Description = "Forged coin of condensed Madra traded across the Sacred Valley.",
            Category = "Treasure",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.05f,
            MaxStack = 50,
            IconGlyph = "◈",
            ColorHex = "#38bdf8"
        },
        new ItemDefinition
        {
            Id = "orus-fruit",
            Name = "Orus Fruit",
            Description = "Sweet spiritual fruit that restores Health (+25) and Madra (+20).",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.30f,
            MaxStack = 10,
            HealHealth = 25f,
            RestoreMadra = 20f,
            EmittedAuraAspect = AuraAspects.Life,
            EmittedAuraStrength = 0.25f,
            IconGlyph = "●",
            ColorHex = "#4ade80"
        },
        new ItemDefinition
        {
            Id = "healing-salve",
            Name = "Spirit Healing Salve",
            Description = "Herbal balm infused with Life Madra; mends wounds (+45 Health).",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.20f,
            MaxStack = 10,
            HealHealth = 45f,
            IconGlyph = "✚",
            ColorHex = "#34d399"
        },
        new ItemDefinition
        {
            Id = "spirit-water-flask",
            Name = "Spirit Water Flask",
            Description = "Cool spring water steeped in pure essence; restores +35 Madra.",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.75f,
            MaxStack = 5,
            RestoreMadra = 35f,
            EmittedAuraAspect = AuraAspects.Water,
            EmittedAuraStrength = 0.2f,
            IconGlyph = "💧",
            ColorHex = "#60a5fa"
        },
        new ItemDefinition
        {
            Id = "white-fox-primer",
            Name = "White Fox Primer",
            Description = "Margin notes on Foxfire Flash. Deliver to a Wei teacher for the lesson — not a complete weave.",
            Category = "Book",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.35f,
            MaxStack = 5,
            IconGlyph = "📖",
            ColorHex = "#c4b5fd"
        },
        new ItemDefinition
        {
            Id = "mountain-heart-primer",
            Name = "Mountain's Heart Primer",
            Description = "Margin notes on Mountain's Hammer. Deliver to Heartstone Elder Brann for the lesson — not a complete weave.",
            Category = "Book",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.40f,
            MaxStack = 5,
            IconGlyph = "📕",
            ColorHex = "#b45309"
        },
        new ItemDefinition
        {
            Id = "serpent-tree-primer",
            Name = "Serpent Tree Primer",
            Description = "Margin notes on Serpent's Fang. Deliver to Cousin Markuth-Line for the lesson — not a complete weave.",
            Category = "Book",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.38f,
            MaxStack = 5,
            IconGlyph = "📗",
            ColorHex = "#16a34a"
        },
        new ItemDefinition
        {
            Id = "still-water-margin",
            Name = "Still Water Margin Notes",
            Description = "Found cycling notes. Festival Veilwright Sera unlocks Still Water when you return them.",
            Category = "Book",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.30f,
            MaxStack = 5,
            IconGlyph = "📘",
            ColorHex = "#93c5fd"
        },
        new ItemDefinition
        {
            Id = "flint-tinder",
            Name = "Flint & Tinder",
            Description = "Compact fire-starting kit that fits easily in any pocket.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.15f,
            MaxStack = 5,
            IconGlyph = "✦",
            ColorHex = "#fb923c"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.CutWoodId,
            Name = "Cut Wood",
            Description = "Split timber from trees and broken wooden walls. Equip an Iron Hammer and spend this beside a damaged wood wall, floor, railing, or stair to repair it.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 1.2f,
            MaxStack = 20,
            IconGlyph = "▬",
            ColorHex = "#d97706"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.RoughStoneId,
            Name = "Rough Stone",
            Description = "Quarry chunks from rocks and shattered stonework. Equip an Iron Hammer and spend this beside a damaged stone wall or floor to repair it.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 2.4f,
            MaxStack = 20,
            IconGlyph = "◆",
            ColorHex = "#a8a29e"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.CondensedStoneId,
            Name = "Condensed Stone",
            Description = "Earth Madra packed into stone-like mass. Looks like Rough Stone, but crafting/build recipes can exclude it until refined.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 2.5f,
            MaxStack = 20,
            EmittedAuraAspect = AuraAspects.Earth,
            EmittedAuraStrength = 0.08f,
            IconGlyph = "◆",
            ColorHex = "#78716c"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.WoodenBucketId,
            Name = "Wooden Bucket",
            Description = "Empty wooden bucket. Equip and Gather Water from a Water puddle or the Azure Spirit Spring (Water landmark). Inventory Use still works from bags.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 4,
            Weight = 1.6f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Water,
            EmittedAuraStrength = 0.05f,
            IconGlyph = "⊔",
            ColorHex = "#b45309",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "gather-water",
                    "Gather Water",
                    ItemActionKinds.GatherWater,
                    Power: 1f,
                    Range: ResourceDropRules.BucketWaterReach,
                    Aspect: AuraAspects.Water,
                    CooldownSeconds: 0.85f)
            ])
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.WoodenBucketWaterId,
            Name = "Wooden Bucket (Water)",
            Description = "Bucket of water. Equip and Douse burning ground (returns an empty bucket). Inventory Use still works from bags.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 5,
            Weight = 4.2f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Water,
            EmittedAuraStrength = 0.25f,
            IconGlyph = "⊔",
            ColorHex = "#0284c7",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "douse",
                    "Douse",
                    ItemActionKinds.Douse,
                    Power: 1f,
                    Range: WorldFieldEffectCatalog.BucketExtinguishRadius,
                    Aspect: AuraAspects.Water,
                    CooldownSeconds: 0.7f)
            ])
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.PlantFiberId,
            Name = "Plant Fiber",
            Description = "Tough vines and bark strips pulled from valley bushes.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.1f,
            MaxStack = 30,
            IconGlyph = "♣",
            ColorHex = "#65a30d"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.DirtId,
            Name = "Dirt",
            Description = "Loose soil scooped with a shovel. Digging and Flattening down yield Dirt; Raising or Flattening up spends Dirt from your bags, hitching Cart/Pack Mule, or nearby ground piles.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 1.5f,
            MaxStack = 30,
            EmittedAuraAspect = AuraAspects.Earth,
            EmittedAuraStrength = 0.05f,
            IconGlyph = "▪",
            ColorHex = "#92400e"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.CharcoalId,
            Name = "Charcoal",
            Description = "Blackened fuel left when Fire Madra or flame consumes trees, brush, and wooden structures instead of yielding Cut Wood.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.8f,
            MaxStack = 25,
            EmittedAuraAspect = AuraAspects.Fire,
            EmittedAuraStrength = 0.15f,
            IconGlyph = "◆",
            ColorHex = "#292524"
        },
        new ItemDefinition
        {
            Id = CraftRecipeCatalog.WoodPlankId,
            Name = "Wood Plank",
            Description = "Sawed boards from Cut Wood. Used for buckets, hafts, and early carpentry combines.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.9f,
            MaxStack = 25,
            IconGlyph = "=",
            ColorHex = "#c2410c"
        },
        new ItemDefinition
        {
            Id = CraftRecipeCatalog.ScrapMetalId,
            Name = "Scrap Metal",
            Description = "Bent iron fragments. Placeholder feedstock for mundane Blacksmithing until ore smelting lands.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 1.8f,
            MaxStack = 20,
            IconGlyph = "≡",
            ColorHex = "#64748b"
        },
        new ItemDefinition
        {
            Id = "cordage",
            Name = "Cordage",
            Description = "Twisted plant-fiber rope for binding planks and tool hafts.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.15f,
            MaxStack = 30,
            IconGlyph = "~",
            ColorHex = "#a3e635"
        },
        new ItemDefinition
        {
            Id = "weapon-haft",
            Name = "Weapon Haft",
            Description = "Seasoned haft blank for later tool and weapon assembly.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 4,
            Weight = 1.1f,
            MaxStack = 5,
            IconGlyph = "/",
            ColorHex = "#92400e"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.WoodenPegsId,
            Name = "Wooden Pegs",
            Description = "Hand-whittled pegs for fastening frames and station kits.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.08f,
            MaxStack = 40,
            IconGlyph = "┊",
            ColorHex = "#a16207"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.HerbLeafId,
            Name = "Herb Leaf",
            Description = "Fragrant leaves pulled from valley herbs. Mix into a poultice or keep for later alchemy.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.05f,
            MaxStack = 30,
            IconGlyph = "☘",
            ColorHex = "#4d7c0f"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.TreeSeedId,
            Name = "Tree Seed",
            Description = "Plant ahead of you to grow a sapling. Life Madra and time mature it into a tree.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.04f,
            MaxStack = 20,
            IconGlyph = "◉",
            ColorHex = "#365314"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.BushSeedId,
            Name = "Bush Seed",
            Description = "Plant ahead of you to raise a fiber bush.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.03f,
            MaxStack = 20,
            IconGlyph = "◎",
            ColorHex = "#3f6212"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.HerbSeedId,
            Name = "Herb Seed",
            Description = "Plant ahead of you to raise medicinal herbs.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.02f,
            MaxStack = 25,
            IconGlyph = "✿",
            ColorHex = "#65a30d"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.FlowerSeedId,
            Name = "Flower Seed",
            Description = "Plant ahead of you to raise valley wildflowers.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.02f,
            MaxStack = 25,
            IconGlyph = "❀",
            ColorHex = "#e879f9"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.VineSeedId,
            Name = "Vine Seed",
            Description = "Plant ahead of you to raise clinging vines (good fiber).",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.03f,
            MaxStack = 20,
            IconGlyph = "⌘",
            ColorHex = "#15803d"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.ThornvineSeedId,
            Name = "Thornvine Seed",
            Description = "Plant a hostile thornvine — a living weapon that lashes nearby Sacred Artists. Handle carefully.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.05f,
            MaxStack = 10,
            EmittedAuraAspect = AuraAspects.Life,
            EmittedAuraStrength = 0.12f,
            IconGlyph = "✸",
            ColorHex = "#b91c1c"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.GrainSeedId,
            Name = "Grain Seed",
            Description = "Plant ahead of you to raise a grain stand. Reap with a sickle or scythe when mature.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.02f,
            MaxStack = 30,
            IconGlyph = "⁕",
            ColorHex = "#ca8a04"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.AuraTreeSeedId,
            Name = "Aura Tree Seed",
            Description = "Plant a Vital Aura tree — living flora that radiates Life Madra, unlike mundane timber.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.06f,
            MaxStack = 8,
            EmittedAuraAspect = AuraAspects.Life,
            EmittedAuraStrength = 0.2f,
            IconGlyph = "❂",
            ColorHex = "#22c55e"
        },
        new ItemDefinition
        {
            Id = FloraCatalog.SacredAuraTreeSeedId,
            Name = "Sacred Aura Tree Seed",
            Description = "Rare seed of a sacred aura tree. Dense Life presence once grown — discovery and patience matter.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.08f,
            MaxStack = 4,
            EmittedAuraAspect = AuraAspects.Life,
            EmittedAuraStrength = 0.35f,
            IconGlyph = "۞",
            ColorHex = "#a3e635"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.FireBloomSeedId,
            Name = "Fire Bloom Seed",
            Description = "Plant a Fire-aspected bloom that radiates Fire Vital Aura.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.04f,
            MaxStack = 12,
            EmittedAuraAspect = AuraAspects.Fire,
            EmittedAuraStrength = 0.16f,
            IconGlyph = "❀",
            ColorHex = "#f97316"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.WaterLotusSeedId,
            Name = "Water Lotus Seed",
            Description = "Plant a Water lotus that radiates Water Vital Aura.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.04f,
            MaxStack = 12,
            EmittedAuraAspect = AuraAspects.Water,
            EmittedAuraStrength = 0.16f,
            IconGlyph = "✿",
            ColorHex = "#38bdf8"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.WindReedSeedId,
            Name = "Wind Reed Seed",
            Description = "Plant Wind reeds that radiate Wind Vital Aura.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.03f,
            MaxStack = 16,
            EmittedAuraAspect = AuraAspects.Wind,
            EmittedAuraStrength = 0.14f,
            IconGlyph = "〰",
            ColorHex = "#94a3b8"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.EarthMossSeedId,
            Name = "Earth Moss Seed",
            Description = "Plant Earth moss that radiates Earth Vital Aura.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.03f,
            MaxStack = 16,
            EmittedAuraAspect = AuraAspects.Earth,
            EmittedAuraStrength = 0.15f,
            IconGlyph = "⁘",
            ColorHex = "#a16207"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.SwordBrambleSeedId,
            Name = "Sword Bramble Seed",
            Description = "Plant Sword bramble that radiates Sword Vital Aura.",
            Category = "Seed",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.05f,
            MaxStack = 10,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 0.18f,
            IconGlyph = "❇",
            ColorHex = "#e2e8f0"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.CompostId,
            Name = "Compost",
            Description = "Rotted plant matter for cooking and simple alchemy. Feeds stews and herb tonics.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.8f,
            MaxStack = 20,
            EmittedAuraAspect = AuraAspects.Earth,
            EmittedAuraStrength = 0.08f,
            IconGlyph = "▤",
            ColorHex = "#78716c"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.RichCompostId,
            Name = "Rich Compost",
            Description = "Well-aged compost with a Life tinge. Preferred for better kitchen and tonic work.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.9f,
            MaxStack = 15,
            EmittedAuraAspect = AuraAspects.Life,
            EmittedAuraStrength = 0.15f,
            IconGlyph = "▦",
            ColorHex = "#57534e"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.GrainSheafId,
            Name = "Grain Sheaf",
            Description = "Bundled valley grain. Cook into stews or keep for seed.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.35f,
            MaxStack = 25,
            IconGlyph = "🌾",
            ColorHex = "#eab308"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.RawMeatId,
            Name = "Raw Meat",
            Description = "Butchering yield. Animals are coming — cook soon or compost later.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.55f,
            MaxStack = 15,
            IconGlyph = "◇",
            ColorHex = "#f87171"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.AnimalHideId,
            Name = "Animal Hide",
            Description = "Skinned hide from field dressing. Future leatherwork / packs.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.7f,
            MaxStack = 10,
            IconGlyph = "▭",
            ColorHex = "#a16207"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.AnimalCarcassId,
            Name = "Animal Carcass",
            Description = "Whole carcass ready for a butchering knife. Stub for wildlife loot — dress it for meat and hide.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 8,
            Weight = 12f,
            MaxStack = 3,
            IconGlyph = "▣",
            ColorHex = "#9a3412"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.SimpleStewId,
            Name = "Simple Stew",
            Description = "Hearty grain-and-meat stew. Restores Health (+35), Madra, and Hunger/Thirst.",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.6f,
            MaxStack = 8,
            HealHealth = 35f,
            RestoreMadra = 8f,
            IconGlyph = "♨",
            ColorHex = "#ea580c"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.HerbTonicId,
            Name = "Herb Tonic",
            Description = "Compost-steeped herb tonic. Restores Madra (+40) with a light Life tinge. Sips of thirst too.",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.25f,
            MaxStack = 10,
            RestoreMadra = 40f,
            EmittedAuraAspect = AuraAspects.Life,
            EmittedAuraStrength = 0.1f,
            IconGlyph = "✧",
            ColorHex = "#86efac"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.TrailBreadId,
            Name = "Trail Bread",
            Description = "Dense grain loaf. Fills hunger on the road (+28 Hunger).",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.45f,
            MaxStack = 12,
            HealHealth = 8f,
            IconGlyph = "▤",
            ColorHex = "#d97706"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.RoastedMeatId,
            Name = "Roasted Meat",
            Description = "Camp-roasted cut. Hearty hunger restore (+34 Hunger).",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.55f,
            MaxStack = 10,
            HealHealth = 18f,
            IconGlyph = "▣",
            ColorHex = "#b91c1c"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.HerbalTeaId,
            Name = "Herbal Tea",
            Description = "Steeped herbs. Quenches thirst (+38 Thirst) with a light Madra lift.",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.2f,
            MaxStack = 12,
            RestoreMadra = 12f,
            IconGlyph = "♨",
            ColorHex = "#84cc16"
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.TrailRationsId,
            Name = "Trail Rations",
            Description = "Balanced pack food — hunger and thirst for the long walk.",
            Category = "Consumable",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.5f,
            MaxStack = 10,
            HealHealth = 12f,
            IconGlyph = "▦",
            ColorHex = "#ca8a04"
        },
        new ItemDefinition
        {
            Id = CraftStationKitCatalog.WorkbenchKitId,
            Name = "Workbench Kit",
            Description = "Collapsed carpenter's bench. Place it in the world to deploy a Workbench craft station.",
            Category = "Station",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 8,
            Weight = 12f,
            MaxStack = 1,
            IconGlyph = "▣",
            ColorHex = "#b45309"
        },
        new ItemDefinition
        {
            Id = CraftStationKitCatalog.SawmillKitId,
            Name = "Sawmill Kit",
            Description = "Portable saw frame. Place it in the world to deploy a Sawmill craft station.",
            Category = "Station",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 9,
            Weight = 16f,
            MaxStack = 1,
            IconGlyph = "▤",
            ColorHex = "#92400e"
        },
        new ItemDefinition
        {
            Id = CraftStationKitCatalog.ForgeKitId,
            Name = "Forge Kit",
            Description = "Packed field forge stones and fittings. Place it in the world to deploy a Forge craft station.",
            Category = "Station",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 10,
            Weight = 22f,
            MaxStack = 1,
            IconGlyph = "▥",
            ColorHex = "#7c2d12"
        },

        // --- Medium (ideal for Backpack & Soulspace!) ---
        new ItemDefinition
        {
            Id = "forged-iron-sword",
            Name = "Forged Iron Sword",
            Description = "Balanced jian blade carrying a keen edge of Sword aura. Slash foes, walls, or terrain ahead of you.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 6,
            Weight = 3.0f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 0.8f,
            IconGlyph = "⚔",
            ColorHex = "#cbd5e1",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("slash", "Slash", ItemActionKinds.Attack, Power: 32f, Range: 1.7f, Aspect: AuraAspects.Sword, CooldownSeconds: 0.55f)
            ])
        },
        new ItemDefinition
        {
            Id = "iron-spear",
            Name = "Ironwood Spear",
            Description = "Long spear for thrusting through distance. Keep foes farther from your core.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 7,
            Weight = 3.4f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Force,
            EmittedAuraStrength = 0.35f,
            IconGlyph = "↑",
            ColorHex = "#94a3b8",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("thrust", "Thrust", ItemActionKinds.Attack, Power: 26f, Range: 2.4f, Aspect: AuraAspects.Force, CooldownSeconds: 0.65f)
            ])
        },
        new ItemDefinition
        {
            Id = "iron-greatsword",
            Name = "Iron Greatsword",
            Description = "Heavy two-handed blade. Slow wind-up, crushing single strikes — burst damage, long recovery.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 9,
            Weight = 5.2f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 0.55f,
            IconGlyph = "✝",
            ColorHex = "#e2e8f0",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("smash", "Smash", ItemActionKinds.Attack, Power: 55f, Range: 1.9f, Aspect: AuraAspects.Sword, CooldownSeconds: 1.15f)
            ])
        },
        new ItemDefinition
        {
            Id = "twin-iron-daggers",
            Name = "Twin Iron Daggers",
            Description = "Paired short blades. Fast Stab for pressure; Backstab rewards being behind your foe.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 4,
            Weight = 1.8f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 0.35f,
            IconGlyph = "🗡",
            ColorHex = "#94a3b8",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("stab", "Stab", ItemActionKinds.Attack, Power: 18f, Range: 1.3f, Aspect: AuraAspects.Sword, CooldownSeconds: 0.32f),
                new ItemActionSpec(
                    "backstab",
                    "Backstab",
                    ItemActionKinds.Backstab,
                    Power: 22f,
                    Range: 1.35f,
                    Aspect: AuraAspects.Sword,
                    CooldownSeconds: 0.45f,
                    BackstabMultiplier: 1.75f)
            ])
        },
        new ItemDefinition
        {
            Id = "iron-cleaver",
            Name = "Iron Cleaver",
            Description = "Wide chopping blade. Cleaves a short arc — weaker per target, hits everyone in the swing.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 7,
            Weight = 3.8f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 0.4f,
            IconGlyph = "🪓",
            ColorHex = "#cbd5e1",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "cleave",
                    "Cleave",
                    ItemActionKinds.Cleave,
                    Power: 24f,
                    Range: 1.8f,
                    Aspect: AuraAspects.Sword,
                    CooldownSeconds: 0.85f,
                    AreaRadius: 1.55f)
            ])
        },
        new ItemDefinition
        {
            Id = "iron-mace",
            Name = "Iron Mace",
            Description = "Blunt Force hammer. Short reach, solid single hits — especially mean to stone and structures.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 6,
            Weight = 4.0f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Force,
            EmittedAuraStrength = 0.5f,
            IconGlyph = "◉",
            ColorHex = "#a8a29e",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("crush", "Crush", ItemActionKinds.Attack, Power: 38f, Range: 1.5f, Aspect: AuraAspects.Force, CooldownSeconds: 0.75f)
            ])
        },
        new ItemDefinition
        {
            Id = "iron-hatchet",
            Name = "Iron Hatchet",
            Description = "Light chopping axe. Slightly quicker than a sword with a touch less bite — good early sidearm.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 5,
            Weight = 2.4f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 0.25f,
            IconGlyph = "⚒",
            ColorHex = "#b45309",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("chop", "Chop", ItemActionKinds.Attack, Power: 28f, Range: 1.55f, Aspect: AuraAspects.Sword, CooldownSeconds: 0.48f)
            ])
        },
        new ItemDefinition
        {
            Id = "iron-shovel",
            Name = "Iron Shovel",
            Description = "Dig and Flatten down to scoop Dirt (fills hitching carts/pack first). Raise or Flatten up spends Dirt from bags, carts, or piles in reach.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 6,
            Weight = 2.8f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Earth,
            EmittedAuraStrength = 0.2f,
            IconGlyph = "⛏",
            ColorHex = "#a8a29e",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("dig", "Dig", ItemActionKinds.Dig, Power: 1f, Range: 1.5f, Aspect: AuraAspects.Earth, CooldownSeconds: 0.75f),
                new ItemActionSpec("raise", "Raise", ItemActionKinds.Raise, Power: 1f, Range: 1.5f, Aspect: AuraAspects.Earth, CooldownSeconds: 0.75f),
                new ItemActionSpec("flatten", "Flatten", ItemActionKinds.Flatten, Power: 1f, Range: 1.5f, Aspect: AuraAspects.Earth, CooldownSeconds: 0.9f)
            ])
        },
        new ItemDefinition
        {
            Id = "quarry-pickaxe",
            Name = "Quarry Pickaxe",
            Description = "Heavy pick for Mining stone/terrain and Digging footholds. Favors Earth aspect damage.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 7,
            Weight = 4.2f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Earth,
            EmittedAuraStrength = 0.45f,
            IconGlyph = "⚒",
            ColorHex = "#78716c",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("mine", "Mine", ItemActionKinds.Mine, Power: 40f, Range: 1.6f, Aspect: AuraAspects.Earth, CooldownSeconds: 0.8f),
                new ItemActionSpec("dig", "Dig", ItemActionKinds.Dig, Power: 1f, Range: 1.5f, Aspect: AuraAspects.Earth, CooldownSeconds: 0.75f)
            ])
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.IronHammerId,
            Name = "Iron Hammer",
            Description = "Repair damaged structures or Build new stone/wood walls and floors. Build spends Rough Stone or Cut Wood from bags, carts, or piles in reach.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 5,
            Weight = 2.2f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Force,
            EmittedAuraStrength = 0.15f,
            IconGlyph = "🔨",
            ColorHex = "#c4b5a0",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "repair",
                    "Repair",
                    ItemActionKinds.Repair,
                    Power: 1f,
                    Range: 2.0f,
                    Aspect: AuraAspects.Force,
                    CooldownSeconds: 0.4f,
                    CastSeconds: ResourceDropRules.DefaultRepairCastSeconds),
                new ItemActionSpec(
                    "build",
                    "Build",
                    ItemActionKinds.Build,
                    Power: 1f,
                    Range: 3.5f,
                    Aspect: AuraAspects.Force,
                    CooldownSeconds: 0.25f)
            ])
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.IronAxeId,
            Name = "Iron Axe",
            Description = "Proper felling axe — best for chopping trees and aura trees. Prefer over a hatchet when timber is the goal.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 7,
            Weight = 3.6f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 0.3f,
            IconGlyph = "🪓",
            ColorHex = "#9a3412",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec("chop", "Chop", ItemActionKinds.Chop, Power: 48f, Range: 1.65f, Aspect: AuraAspects.Sword, CooldownSeconds: 0.7f)
            ])
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.ButcheringKnifeId,
            Name = "Butchering Knife",
            Description = "Field dressing knife. Dress an Animal Carcass in reach for meat and hide (wildlife coming soon).",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 4,
            Weight = 1.1f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 0.12f,
            IconGlyph = "🗡",
            ColorHex = "#b91c1c",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "butcher",
                    "Butcher",
                    ItemActionKinds.Butcher,
                    Power: 1f,
                    Range: 1.8f,
                    Aspect: AuraAspects.Sword,
                    CooldownSeconds: 0.5f,
                    CastSeconds: 2.2f)
            ])
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.IronSickleId,
            Name = "Iron Sickle",
            Description = "Curved reaping blade for grain stands and soft brush. Prefer when harvesting crops.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 4,
            Weight = 1.4f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Life,
            EmittedAuraStrength = 0.1f,
            IconGlyph = "☽",
            ColorHex = "#65a30d",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "harvest",
                    "Harvest",
                    ItemActionKinds.Harvest,
                    Power: 1f,
                    Range: 1.7f,
                    Aspect: AuraAspects.Life,
                    CooldownSeconds: 0.55f,
                    CastSeconds: 1.8f)
            ])
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.IronScytheId,
            Name = "Iron Scythe",
            Description = "Long-handled reaper — better grain yield than a sickle. Soft Farming gate at the forge.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 7,
            Weight = 3.2f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Life,
            EmittedAuraStrength = 0.18f,
            IconGlyph = "☾",
            ColorHex = "#4d7c0f",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "harvest",
                    "Harvest",
                    ItemActionKinds.Harvest,
                    Power: 1f,
                    Range: 2.1f,
                    Aspect: AuraAspects.Life,
                    CooldownSeconds: 0.65f,
                    CastSeconds: 1.6f)
            ])
        },
        new ItemDefinition
        {
            Id = ResourceDropRules.IronHoeId,
            Name = "Iron Hoe",
            Description = "Till and trim soft ground. Farming labor — scoops a little Dirt while preparing soil.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 6,
            Weight = 2.6f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Earth,
            EmittedAuraStrength = 0.18f,
            IconGlyph = "⊥",
            ColorHex = "#a8a29e",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "till",
                    "Till",
                    ItemActionKinds.Till,
                    Power: 1f,
                    Range: 1.5f,
                    Aspect: AuraAspects.Earth,
                    CooldownSeconds: 0.7f,
                    CastSeconds: 1.5f)
            ])
        },
        new ItemDefinition
        {
            Id = DomesticAnimalCatalog.LeadRopeId,
            Name = "Lead Rope",
            Description = "Lead livestock on the shared follow path, or Hitch them to a Hitch Post. Carts and pack mules still hitch without a rope.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.8f,
            MaxStack = 1,
            IconGlyph = "➰",
            ColorHex = "#a16207",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "lead",
                    "Lead",
                    ItemActionKinds.Lead,
                    Power: 1f,
                    Range: 3.2f,
                    Aspect: AuraAspects.Earth,
                    CooldownSeconds: 0.45f),
                new ItemActionSpec(
                    "hitch",
                    "Hitch",
                    ItemActionKinds.Hitch,
                    Power: 1f,
                    Range: 3.2f,
                    Aspect: AuraAspects.Earth,
                    CooldownSeconds: 0.55f)
            ])
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.HuntingBowId,
            Name = "Hunting Bow",
            Description = "Simple laminated bow. Long-range Pierce — trains the Bows skill.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 5,
            Weight = 1.4f,
            MaxStack = 1,
            IconGlyph = "🏹",
            ColorHex = "#92400e",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "shoot",
                    "Shoot",
                    ItemActionKinds.Attack,
                    Power: 24f,
                    Range: 7.2f,
                    Aspect: AuraAspects.Sword,
                    CooldownSeconds: 0.85f)
            ])
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.LightCrossbowId,
            Name = "Light Crossbow",
            Description = "Stocked crossbow. Stronger Pierce bolts with a longer wind-up.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 6,
            Weight = 2.8f,
            MaxStack = 1,
            IconGlyph = "⌖",
            ColorHex = "#57534e",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "bolt",
                    "Loose Bolt",
                    ItemActionKinds.Attack,
                    Power: 36f,
                    Range: 7.8f,
                    Aspect: AuraAspects.Force,
                    CooldownSeconds: 1.35f)
            ])
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.ThrowingKnifeId,
            Name = "Throwing Knife",
            Description = "Balanced blade for short-range Pierce throws.",
            Category = "Weapon",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.45f,
            MaxStack = 1,
            IconGlyph = "🗡",
            ColorHex = "#94a3b8",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "throw",
                    "Throw",
                    ItemActionKinds.Attack,
                    Power: 18f,
                    Range: 4.5f,
                    Aspect: AuraAspects.Sword,
                    CooldownSeconds: 0.45f)
            ])
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.WoodenArrowBundleId,
            Name = "Wooden Arrow Bundle",
            Description = "Spare shafts for the hunting bow. Soft ammo stock — not consumed yet.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.6f,
            MaxStack = 20,
            IconGlyph = "⫽",
            ColorHex = "#a16207"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.SnareKitId,
            Name = "Snare Kit",
            Description = "Cord and pegs to arm a ground snare. Trapping practice — catch loop expands later.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 3,
            Weight = 0.9f,
            MaxStack = 1,
            IconGlyph = "⚬",
            ColorHex = "#78716c",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "set-snare",
                    "Set Snare",
                    ItemActionKinds.Trap,
                    Power: 1f,
                    Range: 2.0f,
                    Aspect: AuraAspects.Earth,
                    CooldownSeconds: 0.8f,
                    CastSeconds: 2.2f)
            ])
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.ArmedSnareId,
            Name = "Armed Snare",
            Description = "A set snare on the ground. Wildlife catch loop is a future tick — still useful for Trapping XP.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.7f,
            MaxStack = 5,
            IconGlyph = "◎",
            ColorHex = "#57534e"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.TrapCageId,
            Name = "Trap Cage",
            Description = "Woven cage for small game. Place with a snare kit nearby for better Trapping soft gates later.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 6,
            Weight = 3.2f,
            MaxStack = 2,
            IconGlyph = "▣",
            ColorHex = "#a8a29e"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.SimpleBridleId,
            Name = "Simple Bridle",
            Description = "Bit and reins for livestock Riding practice. Uses the shared follow path.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 3,
            Weight = 1.1f,
            MaxStack = 1,
            IconGlyph = "⌁",
            ColorHex = "#92400e",
            EquipSlot = EquipSlots.Weapon,
            ActionsJson = ItemActionCatalog.Serialize(
            [
                new ItemActionSpec(
                    "bridle",
                    "Bridle",
                    ItemActionKinds.Ride,
                    Power: 1f,
                    Range: 3.2f,
                    Aspect: AuraAspects.Earth,
                    CooldownSeconds: 0.6f,
                    CastSeconds: 1.6f)
            ])
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.RidingSaddleId,
            Name = "Riding Saddle",
            Description = "Padded saddle for livestock. Riding skill soft-gates deeper mount work later.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 7,
            Weight = 4.5f,
            MaxStack = 1,
            IconGlyph = "⌂",
            ColorHex = "#78350f"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.CookingPotId,
            Name = "Cooking Pot",
            Description = "Iron pot for kitchen work. Recipes return the pot — cook stews, bread, and tea.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 6,
            Weight = 3.8f,
            MaxStack = 1,
            IconGlyph = "⊚",
            ColorHex = "#57534e"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.WoodenLadleId,
            Name = "Wooden Ladle",
            Description = "Kitchen ladle. Soft Cooking quality aid in recipes that list it.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.35f,
            MaxStack = 1,
            IconGlyph = "匙",
            ColorHex = "#b45309"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.CuttingBoardId,
            Name = "Cutting Board",
            Description = "Hardwood board for prep. Used in trail ration recipes.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 4,
            Weight = 1.2f,
            MaxStack = 1,
            IconGlyph = "▭",
            ColorHex = "#a16207"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.BoneNeedleId,
            Name = "Bone Needle",
            Description = "Fine bone needle for Tailoring cloaks and soft armor.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.05f,
            MaxStack = 5,
            IconGlyph = "┊",
            ColorHex = "#e7e5e4"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.TailorShearsId,
            Name = "Tailor Shears",
            Description = "Sharp shears for cloth and hide work.",
            Category = "Tool",
            SizeCategory = ItemSizeCategories.Small,
            Bulk = 2,
            Weight = 0.55f,
            MaxStack = 1,
            IconGlyph = "✂",
            ColorHex = "#94a3b8"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.SpoolOfThreadId,
            Name = "Spool of Thread",
            Description = "Twisted plant-fiber thread for stitching.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.08f,
            MaxStack = 40,
            IconGlyph = "◍",
            ColorHex = "#fef3c7"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.ClothScrapId,
            Name = "Cloth Scrap",
            Description = "Rough cloth from fiber. Tailoring feedstock.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Tiny,
            Bulk = 1,
            Weight = 0.12f,
            MaxStack = 40,
            IconGlyph = "▦",
            ColorHex = "#d6d3d1"
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.LinenCloakId,
            Name = "Linen Cloak",
            Description = "Light travel cloak. Soft armor slot for Tailoring graduates.",
            Category = "Armor",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 4,
            Weight = 1.2f,
            MaxStack = 1,
            IconGlyph = "◈",
            ColorHex = "#cbd5e1",
            EquipSlot = EquipSlots.Robe
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.HideVestId,
            Name = "Hide Vest",
            Description = "Stitched animal hide vest. Mundane protection — not soulforged.",
            Category = "Armor",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 5,
            Weight = 2.4f,
            MaxStack = 1,
            IconGlyph = "▣",
            ColorHex = "#9a3412",
            EquipSlot = EquipSlots.Robe
        },
        new ItemDefinition
        {
            Id = ValleyCraftExpansionCatalog.PaddedJacketId,
            Name = "Padded Jacket",
            Description = "Cloth-and-hide padded jacket. Tailoring soft gate at the workbench.",
            Category = "Armor",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 6,
            Weight = 2.8f,
            MaxStack = 1,
            IconGlyph = "▦",
            ColorHex = "#78716c",
            EquipSlot = EquipSlots.Robe
        },
        new ItemDefinition
        {
            Id = "sacred-artist-robes",
            Name = "Sacred Artist Robes",
            Description = "Woven sect robes reinforced to endure stray Madra sparks.",
            Category = "Armor",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 5,
            Weight = 1.8f,
            MaxStack = 1,
            IconGlyph = "❖",
            ColorHex = "#a78bfa",
            EquipSlot = EquipSlots.Robe
        },
        new ItemDefinition
        {
            Id = "ember-hearthstone",
            Name = "Ember Hearthstone",
            Description = "Dense volcanic stone glowing with lingering Fire Vital Aura.",
            Category = "Relic",
            SizeCategory = ItemSizeCategories.Medium,
            Bulk = 5,
            Weight = 4.5f,
            MaxStack = 3,
            EmittedAuraAspect = AuraAspects.Fire,
            EmittedAuraStrength = 1.1f,
            IconGlyph = "🔥",
            ColorHex = "#f97316"
        },

        // --- Large & Huge (require Hands/Carrying, Cart, Pack Animal, or Chest!) ---
        new ItemDefinition
        {
            Id = "hewn-quarry-stone",
            Name = "Hewn Quarry Stone",
            Description = "Heavy dressed limestone block too bulky for a backpack. Carry in Hands or haul in a Cart.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Large,
            Bulk = 18,
            Weight = 28.0f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Earth,
            EmittedAuraStrength = 0.7f,
            IconGlyph = "■",
            ColorHex = "#d6b88d"
        },
        new ItemDefinition
        {
            Id = "timber-beam",
            Name = "Ironwood Timber Beam",
            Description = "Long seasoned beam for building halls and bridges. Requires Hands, Pack Mule, Cart, or Chest.",
            Category = "Material",
            SizeCategory = ItemSizeCategories.Large,
            Bulk = 16,
            Weight = 20.0f,
            MaxStack = 1,
            IconGlyph = "▬",
            ColorHex = "#b45309"
        },
        new ItemDefinition
        {
            Id = "ancient-sword-rack",
            Name = "Ancient Sword Rack",
            Description = "Heavy rack bristling with sharp practice blades; radiates intense Sword aura.",
            Category = "Relic",
            SizeCategory = ItemSizeCategories.Large,
            Bulk = 20,
            Weight = 32.0f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Sword,
            EmittedAuraStrength = 1.6f,
            IconGlyph = "╬",
            ColorHex = "#e2e8f0"
        },
        new ItemDefinition
        {
            Id = "blackflame-brazier",
            Name = "Blackflame Brazier",
            Description = "Massive iron fire-bowl forged to burn sacred coals. Only fits in Hands, Cart, or Chest.",
            Category = "Relic",
            SizeCategory = ItemSizeCategories.Huge,
            Bulk = 25,
            Weight = 45.0f,
            MaxStack = 1,
            EmittedAuraAspect = AuraAspects.Fire,
            EmittedAuraStrength = 2.0f,
            IconGlyph = "⬡",
            ColorHex = "#ef4444"
        }
    ];

    /// <summary>
    /// Creates the default personal containers for a character (Hands, Pockets, Backpack, Soulspace, Equipment)
    /// along with starter supplies so new characters can immediately use Pockets &amp; Backpack.
    /// </summary>
    public static IReadOnlyList<InventoryContainer> BuildDefaultPersonalContainers(Guid characterId, bool includeStarterItems = true)
    {
        var now = DateTime.UtcNow;
        var containers = new List<InventoryContainer>(ContainerTypes.PersonalTypes.Count);

        foreach (var type in ContainerTypes.PersonalTypes)
        {
            var (name, maxSlots, maxWeight, maxBulk, stealable, isPrivate) = ContainerTypes.GetDefaults(type);
            var container = new InventoryContainer
            {
                Id = Guid.NewGuid(),
                OwnerCharacterId = characterId,
                ContainerType = type,
                Name = name,
                MaxSlots = maxSlots,
                MaxWeight = maxWeight,
                MaxItemBulk = maxBulk,
                IsStealable = stealable,
                IsPrivate = isPrivate,
                IsEquipped = true,
                IsFollowing = false,
                UpdatedAt = now
            };

            if (includeStarterItems && type == ContainerTypes.Pockets)
            {
                container.Items.Add(new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = container.Id,
                    ItemDefinitionId = "lowgrade-scale",
                    Quantity = 12,
                    SlotIndex = 0,
                    UpdatedAt = now
                });
                container.Items.Add(new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = container.Id,
                    ItemDefinitionId = "orus-fruit",
                    Quantity = 2,
                    SlotIndex = 1,
                    UpdatedAt = now
                });
                container.Items.Add(new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = container.Id,
                    ItemDefinitionId = "healing-salve",
                    Quantity = 2,
                    SlotIndex = 2,
                    UpdatedAt = now
                });
            }
            else if (includeStarterItems && type == ContainerTypes.Backpack)
            {
                container.Items.Add(new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = container.Id,
                    ItemDefinitionId = "forged-iron-sword",
                    Quantity = 1,
                    SlotIndex = 0,
                    UpdatedAt = now
                });
                container.Items.Add(new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = container.Id,
                    ItemDefinitionId = "iron-shovel",
                    Quantity = 1,
                    SlotIndex = 1,
                    UpdatedAt = now
                });
                container.Items.Add(new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = container.Id,
                    ItemDefinitionId = ResourceDropRules.IronHammerId,
                    Quantity = 1,
                    SlotIndex = 2,
                    UpdatedAt = now
                });
                container.Items.Add(new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = container.Id,
                    ItemDefinitionId = "spirit-water-flask",
                    Quantity = 2,
                    SlotIndex = 3,
                    UpdatedAt = now
                });
                container.Items.Add(new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = container.Id,
                    ItemDefinitionId = "ember-hearthstone",
                    Quantity = 1,
                    SlotIndex = 4,
                    UpdatedAt = now
                });
            }

            containers.Add(container);
        }

        return containers;
    }

    /// <summary>
    /// Creates starter world containers (Nearby Chest, Hand Cart, Pack Mule) seeded ONCE into SQL
    /// for the starting valley so players can test heavy hauling, proximity storage, and following.
    /// </summary>
    public static IReadOnlyList<InventoryContainer> BuildStarterWorldContainers(string zoneId = "StartingValley_Center")
    {
        var now = DateTime.UtcNow;

        var chestDef = ContainerTypes.GetDefaults(ContainerTypes.WorldChest);
        var chest = new InventoryContainer
        {
            Id = Guid.NewGuid(),
            OwnerCharacterId = null,
            ContainerType = ContainerTypes.WorldChest,
            Name = "Valley Supply Chest",
            MaxSlots = chestDef.MaxSlots,
            MaxWeight = chestDef.MaxWeight,
            MaxItemBulk = chestDef.MaxItemBulk,
            IsStealable = true,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = false,
            ZoneId = zoneId,
            X = 2.5f,
            Y = 2.5f,
            Z = 0f,
            UpdatedAt = now
        };
        chest.Items.AddRange(
        [
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "hewn-quarry-stone", Quantity = 1, SlotIndex = 0, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "timber-beam", Quantity = 1, SlotIndex = 1, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "blackflame-brazier", Quantity = 1, SlotIndex = 2, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "ancient-sword-rack", Quantity = 1, SlotIndex = 3, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "lowgrade-scale", Quantity = 25, SlotIndex = 4, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "orus-fruit", Quantity = 4, SlotIndex = 5, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "white-fox-primer", Quantity = 1, SlotIndex = 27, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "still-water-margin", Quantity = 1, SlotIndex = 28, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "mountain-heart-primer", Quantity = 1, SlotIndex = 29, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "serpent-tree-primer", Quantity = 1, SlotIndex = 30, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "iron-spear", Quantity = 1, SlotIndex = 6, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "quarry-pickaxe", Quantity = 1, SlotIndex = 7, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.IronHammerId, Quantity = 1, SlotIndex = 8, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.WoodenBucketId, Quantity = 1, SlotIndex = 9, UpdatedAt = now },
            // Mundane craft playtest feedstock (sawmill / workbench / forge recipes).
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.CutWoodId, Quantity = 12, SlotIndex = 10, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.PlantFiberId, Quantity = 10, SlotIndex = 11, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = CraftRecipeCatalog.ScrapMetalId, Quantity = 6, SlotIndex = 12, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = CraftRecipeCatalog.WoodPlankId, Quantity = 4, SlotIndex = 13, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "iron-hatchet", Quantity = 1, SlotIndex = 14, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = "twin-iron-daggers", Quantity = 1, SlotIndex = 15, UpdatedAt = now },
            // Farm / hunt playtest: tools + one carcass stub + compost feedstock.
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.IronAxeId, Quantity = 1, SlotIndex = 16, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.IronHoeId, Quantity = 1, SlotIndex = 17, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.IronSickleId, Quantity = 1, SlotIndex = 18, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.ButcheringKnifeId, Quantity = 1, SlotIndex = 19, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.AnimalCarcassId, Quantity = 1, SlotIndex = 20, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = FloraCatalog.GrainSeedId, Quantity = 4, SlotIndex = 21, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = DomesticAnimalCatalog.LeadRopeId, Quantity = 1, SlotIndex = 22, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ValleyCraftExpansionCatalog.HuntingBowId, Quantity = 1, SlotIndex = 23, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ValleyCraftExpansionCatalog.SnareKitId, Quantity = 1, SlotIndex = 24, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ValleyCraftExpansionCatalog.SimpleBridleId, Quantity = 1, SlotIndex = 25, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ValleyCraftExpansionCatalog.CookingPotId, Quantity = 1, SlotIndex = 26, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ValleyCraftExpansionCatalog.BoneNeedleId, Quantity = 2, SlotIndex = 27, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ValleyCraftExpansionCatalog.FireBloomSeedId, Quantity = 2, SlotIndex = 28, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = chest.Id, ItemDefinitionId = ResourceDropRules.TrailBreadId, Quantity = 2, SlotIndex = 29, UpdatedAt = now }
        ]);

        var cartDef = ContainerTypes.GetDefaults(ContainerTypes.Cart);
        var cart = new InventoryContainer
        {
            Id = Guid.NewGuid(),
            OwnerCharacterId = null,
            ContainerType = ContainerTypes.Cart,
            Name = "Merchant Hand Cart",
            MaxSlots = cartDef.MaxSlots,
            MaxWeight = cartDef.MaxWeight,
            MaxItemBulk = cartDef.MaxItemBulk,
            IsStealable = true,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = false,
            ZoneId = zoneId,
            X = -3.5f,
            Y = 2.0f,
            Z = 0f,
            UpdatedAt = now
        };
        cart.Items.AddRange(
        [
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = cart.Id, ItemDefinitionId = "timber-beam", Quantity = 2, SlotIndex = 0, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = cart.Id, ItemDefinitionId = "hewn-quarry-stone", Quantity = 1, SlotIndex = 1, UpdatedAt = now }
        ]);

        var muleDef = ContainerTypes.GetDefaults(ContainerTypes.PackAnimal);
        var mule = new InventoryContainer
        {
            Id = Guid.NewGuid(),
            OwnerCharacterId = null,
            ContainerType = ContainerTypes.PackAnimal,
            Name = "Valley Pack Mule",
            MaxSlots = muleDef.MaxSlots,
            MaxWeight = muleDef.MaxWeight,
            MaxItemBulk = muleDef.MaxItemBulk,
            IsStealable = true,
            IsPrivate = false,
            IsEquipped = false,
            IsFollowing = false,
            ZoneId = zoneId,
            X = -2.0f,
            Y = -3.0f,
            Z = 0f,
            UpdatedAt = now
        };
        mule.Items.AddRange(
        [
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = mule.Id, ItemDefinitionId = "spirit-water-flask", Quantity = 3, SlotIndex = 0, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = mule.Id, ItemDefinitionId = "healing-salve", Quantity = 3, SlotIndex = 1, UpdatedAt = now },
            new InventoryItem { Id = Guid.NewGuid(), ContainerId = mule.Id, ItemDefinitionId = "sacred-artist-robes", Quantity = 1, SlotIndex = 2, UpdatedAt = now }
        ]);

        return [chest, cart, mule];
    }

    /// <summary>
    /// Starter craft stations for the valley (Workbench, Sawmill, Forge). Seeded once via
    /// <c>StarterCraftStationsSeeded</c> — separate from chest/cart seed so existing DBs still get them.
    /// </summary>
    public static IReadOnlyList<InventoryContainer> BuildStarterCraftStations(string zoneId = "StartingValley_Center")
    {
        var now = DateTime.UtcNow;

        InventoryContainer Station(string type, string name, float x, float y)
        {
            var def = ContainerTypes.GetDefaults(type);
            return new InventoryContainer
            {
                Id = Guid.NewGuid(),
                OwnerCharacterId = null,
                ContainerType = type,
                Name = name,
                MaxSlots = def.MaxSlots,
                MaxWeight = def.MaxWeight,
                MaxItemBulk = def.MaxItemBulk,
                IsStealable = def.IsStealable,
                IsPrivate = def.IsPrivate,
                IsEquipped = false,
                IsFollowing = false,
                ZoneId = zoneId,
                X = x,
                Y = y,
                Z = 0f,
                UpdatedAt = now
            };
        }

        return
        [
            Station(ContainerTypes.Workbench, "Carpenter's Workbench", 4.5f, 1.5f),
            Station(ContainerTypes.Sawmill, "Valley Sawmill", 5.5f, -1.0f),
            Station(ContainerTypes.Forge, "Valley Forge", 1.0f, 5.0f)
        ];
    }

    /// <summary>
    /// Evaluates whether <paramref name="container"/> can be used right now by <paramref name="character"/>.
    /// Explains clearly when a container is temporarily unavailable (KO, Foundation Soulspace lock,
    /// Channel Burn sealing Soulspace, unequipped Backpack, or out-of-range Chest/Cart/Pack Animal).
    /// </summary>
    public static (bool IsAvailable, string? Reason, float? Distance) EvaluateAvailability(
        InventoryContainer container,
        PlayerCharacter character,
        bool isBurned,
        bool isKnockedOut)
    {
        if (isKnockedOut)
        {
            return (false, "Unavailable while knocked out", null);
        }

        if (string.Equals(container.ContainerType, ContainerTypes.Soulspace, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(character.Stage, "Foundation", StringComparison.OrdinalIgnoreCase))
            {
                return (false, "Locked until Copper stage", null);
            }

            if (isBurned)
            {
                return (false, "Sealed during Channel Burn", null);
            }

            return (true, null, null);
        }

        if (string.Equals(container.ContainerType, ContainerTypes.Backpack, StringComparison.OrdinalIgnoreCase))
        {
            if (!container.IsEquipped)
            {
                return (false, "Backpack is set down (equip to access)", null);
            }

            return (true, null, null);
        }

        if (ContainerTypes.IsWorldContainer(container.ContainerType))
        {
            if (!string.Equals(container.ZoneId, character.ZoneId, StringComparison.OrdinalIgnoreCase))
            {
                return (false, "In another zone", null);
            }

            var dx = container.X - character.X;
            var dy = container.Y - character.Y;
            var dist = MathF.Sqrt(dx * dx + dy * dy);
            var dz = MathF.Abs(container.Z - character.Z);

            if (dz > WorldContainerMaxVerticalDelta)
            {
                return (false, $"Different elevation (ΔZ {dz:F1})", MathF.Round(dist, 1));
            }

            if (dist > WorldContainerReachDistance)
            {
                return (false, $"Out of reach ({dist:F1}m > {WorldContainerReachDistance:F1}m)", MathF.Round(dist, 1));
            }

            return (true, null, MathF.Round(dist, 1));
        }

        return (true, null, null);
    }

    public static float ComputeTotalWeight(
        InventoryContainer container,
        IReadOnlyDictionary<string, ItemDefinition> catalog)
    {
        float total = 0f;
        foreach (var item in container.Items)
        {
            if (catalog.TryGetValue(item.ItemDefinitionId, out var def))
            {
                total += def.Weight * Math.Max(1, item.Quantity);
            }
        }
        return MathF.Round(total, 2);
    }

    /// <summary>
    /// Validates whether <paramref name="quantity"/> of <paramref name="itemDef"/> can be placed into
    /// <paramref name="destination"/>, enforcing bulk size limits, weight limits, and slot counts.
    /// </summary>
    public static (bool CanPlace, string? ErrorMessage) ValidateCanPlaceItem(
        InventoryContainer destination,
        ItemDefinition itemDef,
        int quantity,
        IReadOnlyDictionary<string, ItemDefinition> catalog)
    {
        if (quantity <= 0)
        {
            return (false, "Quantity must be at least 1.");
        }

        if (itemDef.Bulk > destination.MaxItemBulk)
        {
            var suggestion = itemDef.Bulk > 20
                ? "Hands (Carrying), Cart, or Chest"
                : itemDef.Bulk > 10
                    ? "Hands (Carrying), Pack Animal, Cart, or Chest"
                    : "Backpack, Soulspace, or Hands";
            return (false, $"{itemDef.Name} ({itemDef.SizeCategory}, Bulk {itemDef.Bulk}) is too large for {destination.Name} (max bulk {destination.MaxItemBulk}) — use {suggestion}.");
        }

        var currentWeight = ComputeTotalWeight(destination, catalog);
        var addedWeight = itemDef.Weight * quantity;
        if (currentWeight + addedWeight > destination.MaxWeight + 0.01f)
        {
            return (false, $"{destination.Name} is too heavy ({currentWeight:F1}/{destination.MaxWeight:F0} kg; needs +{addedWeight:F1} kg).");
        }

        // Check how many new slots are needed after topping up existing stacks of the same item.
        var remaining = quantity;
        var maxStack = Math.Max(1, itemDef.MaxStack);
        if (maxStack > 1)
        {
            foreach (var existing in destination.Items)
            {
                if (string.Equals(existing.ItemDefinitionId, itemDef.Id, StringComparison.OrdinalIgnoreCase) &&
                    existing.Quantity < maxStack)
                {
                    var space = maxStack - existing.Quantity;
                    var take = Math.Min(space, remaining);
                    remaining -= take;
                    if (remaining <= 0)
                    {
                        break;
                    }
                }
            }
        }

        var newSlotsNeeded = remaining > 0 ? (int)Math.Ceiling(remaining / (double)maxStack) : 0;
        var freeSlots = Math.Max(0, destination.MaxSlots - destination.Items.Count);
        if (newSlotsNeeded > freeSlots)
        {
            return (false, $"{destination.Name} has no free slots ({destination.Items.Count}/{destination.MaxSlots}).");
        }

        return (true, null);
    }

    /// <summary>
    /// Carrying heavy items in Hands gradually slows movement above 25 kg (down to 0.65x at 85 kg),
    /// rewarding Carts, Pack Animals, and Chests for hauling massive loads.
    /// </summary>
    public static float ComputeHandsEncumbranceMultiplier(float handsWeight)
    {
        if (handsWeight <= 25f)
        {
            return 1.0f;
        }

        var excessRatio = Math.Clamp((handsWeight - 25f) / 60f, 0f, 1f);
        return MathF.Round(1.0f - excessRatio * 0.35f, 3);
    }

    /// <summary>
    /// Privacy guard: checks whether <paramref name="viewerCharacterId"/> is permitted to see
    /// <paramref name="container"/>. Private containers (Soulspace) can NEVER be viewed or stolen by anyone else.
    /// </summary>
    public static bool CanViewerInspectContainer(InventoryContainer container, Guid viewerCharacterId)
    {
        if (container.IsPrivate)
        {
            return container.OwnerCharacterId.HasValue && container.OwnerCharacterId.Value == viewerCharacterId;
        }

        return true;
    }
}
