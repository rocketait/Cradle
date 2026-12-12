using Game.Core.Models;

namespace Game.Core.Simulation;

/// <summary>
/// Deterministic salvage from broken structures and natural props, and which materials mend them.
/// </summary>
public static class ResourceDropRules
{
    public const string CutWoodId = "cut-wood";
    public const string RoughStoneId = "rough-stone";
    /// <summary>Forged Earth Madra stone — looks like quarry stone but excluded from default build/repair spends and mundane craft inputs.</summary>
    public const string CondensedStoneId = "condensed-stone";
    public const string PlantFiberId = "plant-fiber";
    public const string DirtId = "dirt";
    public const string CharcoalId = "charcoal";
    /// <summary>Empty wooden bucket (mundane craft output; water-fill uses <see cref="WoodenBucketWaterId"/>).</summary>
    public const string WoodenBucketId = "wooden-bucket";
    public const string WoodenBucketWaterId = "wooden-bucket-water";

    // --- Farm / hunt tools & materials ---
    public const string IronAxeId = "iron-axe";
    public const string ButcheringKnifeId = "butchering-knife";
    public const string IronSickleId = "iron-sickle";
    public const string IronScytheId = "iron-scythe";
    public const string IronHoeId = "iron-hoe";
    public const string CompostId = "compost";
    public const string RichCompostId = "rich-compost";
    public const string GrainSheafId = "grain-sheaf";
    public const string RawMeatId = "raw-meat";
    public const string AnimalHideId = "animal-hide";
    public const string AnimalCarcassId = "animal-carcass";
    public const string SimpleStewId = "simple-stew";
    public const string HerbTonicId = "herb-tonic";
    public const string TrailBreadId = "trail-bread";
    public const string RoastedMeatId = "roasted-meat";
    public const string HerbalTeaId = "herbal-tea";
    public const string TrailRationsId = "trail-rations";

    /// <summary>Reach when scooping from puddles or Water landmark aura sources.</summary>
    public const float BucketWaterReach = 2.2f;

    /// <summary>Extra units when destroying a node with a preferred harvest aspect (Sword/Force vs trees, Earth/Force vs stone).</summary>
    public const int PreferredHarvestBonus = 2;

    /// <summary>Extra units when the equipped tool matches the gather job (axe→trees, sickle→grain, etc.).</summary>
    public const int PreferredToolBonus = 2;

    /// <summary>Health restored to a damaged structure by one matching material.</summary>
    public const float RepairHealthPerItem = 90f;

    /// <summary>Default wind-up when repairing (overridden by the equipped hammer's CastSeconds).</summary>
    public const float DefaultRepairCastSeconds = 2.2f;

    public const string IronHammerId = "iron-hammer";

    /// <summary>One shovel Dig/Raise step moves terrain by 0.25 Z and transfers this many Dirt.</summary>
    public const int DirtPerSculptStep = 1;

    public readonly record struct ResourceDrop(string ItemId, int Quantity);

    public readonly record struct BuildCost(string ItemId, int Quantity);

    public static bool IsRepairMaterial(string? itemId) =>
        string.Equals(itemId, CutWoodId, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(itemId, RoughStoneId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Material that mends this structure, or null for natural props and anything that is not built.
    /// </summary>
    public static string? MaterialForStructure(string? tileType)
    {
        var type = WorldTileTypes.Normalize(tileType);
        return type switch
        {
            WorldTileTypes.StoneWall or WorldTileTypes.StoneFloor => RoughStoneId,
            WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or WorldTileTypes.Railing or
            WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest or
            WorldTileTypes.HitchPost => CutWoodId,
            _ => null
        };
    }

    public static bool CanRepair(string? tileType, string? itemId) =>
        MaterialForStructure(tileType) is string needed &&
        string.Equals(needed, itemId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Materials a player must spend (from bags, carts, or nearby ground piles) to place a structure with a hammer.
    /// </summary>
    public static BuildCost? BuildCostFor(string? tileType)
    {
        var type = WorldTileTypes.Normalize(tileType);
        return type switch
        {
            WorldTileTypes.StoneWall => new BuildCost(RoughStoneId, 2),
            WorldTileTypes.StoneFloor => new BuildCost(RoughStoneId, 1),
            WorldTileTypes.WoodWall => new BuildCost(CutWoodId, 2),
            WorldTileTypes.WoodFloor or WorldTileTypes.Railing => new BuildCost(CutWoodId, 1),
            WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest => new BuildCost(CutWoodId, 1),
            WorldTileTypes.HitchPost => new BuildCost(CutWoodId, 2),
            _ => null
        };
    }

    public static bool IsPlayerBuildable(string? tileType) => BuildCostFor(tileType) is not null;

    /// <summary>
    /// Skill-action tag for repairing with this material (stone vs wood lines).
    /// </summary>
    public static string RepairSkillActionForMaterial(string? materialId) =>
        string.Equals(materialId, RoughStoneId, StringComparison.OrdinalIgnoreCase)
            ? SkillActionKinds.RepairStone
            : SkillActionKinds.RepairWood;

    /// <summary>
    /// Skill-action tag for building that spends this material (Masonry vs Carpentry).
    /// </summary>
    public static string BuildSkillActionForMaterial(string? materialId) =>
        string.Equals(materialId, RoughStoneId, StringComparison.OrdinalIgnoreCase)
            ? SkillActionKinds.BuildStone
            : SkillActionKinds.BuildWood;

    /// <summary>
    /// XP tag when a tile is destroyed (woodcutting / mining / brush). Keep in sync with <see cref="GetDrops"/>.
    /// </summary>
    public static string? DestructionSkillActionForTile(string? tileType)
    {
        var type = WorldTileTypes.Normalize(tileType);
        return type switch
        {
            WorldTileTypes.Tree or WorldTileTypes.Sapling or
            WorldTileTypes.AuraTree or WorldTileTypes.SacredAuraTree => SkillActionKinds.FellTree,
            WorldTileTypes.GrainCrop => SkillActionKinds.HarvestCrop,
            WorldTileTypes.Bush or WorldTileTypes.Herb or WorldTileTypes.Flower or
            WorldTileTypes.Vine or WorldTileTypes.Thornvine or
            WorldTileTypes.FireBloom or WorldTileTypes.WaterLotus or WorldTileTypes.WindReed or
            WorldTileTypes.EarthMoss or WorldTileTypes.SwordBramble => SkillActionKinds.BreakBush,
            WorldTileTypes.Rock or WorldTileTypes.Boulder => SkillActionKinds.BreakRock,
            WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or WorldTileTypes.Railing or
            WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest or
            WorldTileTypes.HitchPost => SkillActionKinds.FellTree,
            WorldTileTypes.StoneWall or WorldTileTypes.StoneFloor => SkillActionKinds.BreakRock,
            _ => null
        };
    }

    /// <summary>
    /// Converts a planned Flatten of a 3×3 vertex pad into dirt granted (lowered volume) and dirt required (raised volume).
    /// Each 0.25 Z of change counts as one Dirt.
    /// </summary>
    public static (int DirtGained, int DirtNeeded) FlattenDirtExchange(
        IReadOnlyList<(float CurrentZ, float TargetZ)> vertices)
    {
        var gained = 0;
        var needed = 0;
        foreach (var (currentZ, targetZ) in vertices)
        {
            var delta = targetZ - currentZ;
            if (delta > 0.04f)
            {
                needed += Math.Max(1, (int)MathF.Round(delta / 0.25f));
            }
            else if (delta < -0.04f)
            {
                gained += Math.Max(1, (int)MathF.Round(-delta / 0.25f));
            }
        }

        return (gained, needed);
    }

    /// <summary>
    /// Salvage when a tile is destroyed. Any method yields base materials; preferred aspects add a bonus;
    /// Fire converts woody plant/structure salvage into <see cref="CharcoalId"/> instead of Cut Wood / Plant Fiber.
    /// </summary>
    public static IReadOnlyList<ResourceDrop> GetDrops(
        string? tileType,
        int tileX,
        int tileY,
        string? attackAspect = null,
        string? toolItemId = null)
    {
        var type = WorldTileTypes.Normalize(tileType);
        var aspect = string.IsNullOrWhiteSpace(attackAspect)
            ? null
            : AuraAspects.Normalize(attackAspect);
        var roll = Math.Abs(unchecked(tileX * 17 + tileY * 31)) % 3;

        if (IsFireAspect(aspect) && YieldsCharcoalWhenBurned(type))
        {
            return type switch
            {
                WorldTileTypes.Tree or WorldTileTypes.Sapling or
                WorldTileTypes.AuraTree or WorldTileTypes.SacredAuraTree =>
                    [new ResourceDrop(CharcoalId, 2 + roll)],
                WorldTileTypes.GrainCrop => [new ResourceDrop(CharcoalId, 1)],
                WorldTileTypes.Bush or WorldTileTypes.Vine or WorldTileTypes.Thornvine =>
                    [new ResourceDrop(CharcoalId, 1 + (roll % 2))],
                WorldTileTypes.Herb or WorldTileTypes.Flower => [new ResourceDrop(CharcoalId, 1)],
                WorldTileTypes.WoodWall => [new ResourceDrop(CharcoalId, 2)],
                WorldTileTypes.WoodFloor or WorldTileTypes.Railing or WorldTileTypes.HitchPost =>
                    [new ResourceDrop(CharcoalId, 1)],
                WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
                WorldTileTypes.StairsEast or WorldTileTypes.StairsWest => [new ResourceDrop(CharcoalId, 1)],
                _ => []
            };
        }

        var bonus = (IsPreferredHarvestAspect(type, aspect) ? PreferredHarvestBonus : 0) +
                    PreferredToolBonusAmount(type, toolItemId);
        var drops = type switch
        {
            WorldTileTypes.Tree => WithOptionalSeed(
                [new ResourceDrop(CutWoodId, 2 + roll + bonus)],
                FloraCatalog.TreeSeedId,
                tileX,
                tileY,
                chanceMod: 3),
            WorldTileTypes.Sapling => WithOptionalSeed(
                [new ResourceDrop(CutWoodId, 1 + (roll % 2) + Math.Min(1, bonus))],
                FloraCatalog.TreeSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.AuraTree => WithOptionalSeed(
                [new ResourceDrop(CutWoodId, 2 + roll + bonus)],
                FloraCatalog.AuraTreeSeedId,
                tileX,
                tileY,
                chanceMod: 4),
            WorldTileTypes.SacredAuraTree => WithOptionalSeed(
                [
                    new ResourceDrop(CutWoodId, 3 + roll + bonus),
                    new ResourceDrop(FloraCatalog.HerbLeafId, 1)
                ],
                FloraCatalog.SacredAuraTreeSeedId,
                tileX,
                tileY,
                chanceMod: 5),
            WorldTileTypes.GrainCrop => WithOptionalSeed(
                [new ResourceDrop(GrainSheafId, 1 + (roll % 2) + bonus)],
                FloraCatalog.GrainSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.Rock => [new ResourceDrop(RoughStoneId, 2 + (roll % 2) + bonus)],
            WorldTileTypes.Boulder => [new ResourceDrop(RoughStoneId, 4 + roll + bonus)],
            WorldTileTypes.Bush => WithOptionalSeed(
                [new ResourceDrop(PlantFiberId, 1 + roll + bonus)],
                FloraCatalog.BushSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.Herb => WithOptionalSeed(
                [
                    new ResourceDrop(FloraCatalog.HerbLeafId, 1 + (roll % 2) + bonus),
                    new ResourceDrop(PlantFiberId, 1)
                ],
                FloraCatalog.HerbSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.Flower => WithOptionalSeed(
                [new ResourceDrop(PlantFiberId, 1 + (roll % 2) + Math.Min(1, bonus))],
                FloraCatalog.FlowerSeedId,
                tileX,
                tileY,
                chanceMod: 1),
            WorldTileTypes.Vine => WithOptionalSeed(
                [new ResourceDrop(PlantFiberId, 2 + roll + bonus)],
                FloraCatalog.VineSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.Thornvine => WithOptionalSeed(
                [
                    new ResourceDrop(PlantFiberId, 1 + roll + bonus),
                    new ResourceDrop(FloraCatalog.ThornvineSeedId, 1)
                ],
                null,
                tileX,
                tileY,
                chanceMod: 1),
            WorldTileTypes.FireBloom => WithOptionalSeed(
                [new ResourceDrop(FloraCatalog.HerbLeafId, 1 + (roll % 2) + Math.Min(1, bonus))],
                ValleyCraftExpansionCatalog.FireBloomSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.WaterLotus => WithOptionalSeed(
                [new ResourceDrop(FloraCatalog.HerbLeafId, 1 + (roll % 2) + Math.Min(1, bonus))],
                ValleyCraftExpansionCatalog.WaterLotusSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.WindReed => WithOptionalSeed(
                [new ResourceDrop(PlantFiberId, 1 + roll + Math.Min(1, bonus))],
                ValleyCraftExpansionCatalog.WindReedSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.EarthMoss => WithOptionalSeed(
                [new ResourceDrop(DirtId, 1 + (roll % 2) + Math.Min(1, bonus))],
                ValleyCraftExpansionCatalog.EarthMossSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.SwordBramble => WithOptionalSeed(
                [new ResourceDrop(PlantFiberId, 2 + roll + Math.Min(1, bonus))],
                ValleyCraftExpansionCatalog.SwordBrambleSeedId,
                tileX,
                tileY,
                chanceMod: 2),
            WorldTileTypes.StoneWall => [new ResourceDrop(RoughStoneId, 2 + bonus)],
            WorldTileTypes.StoneFloor => [new ResourceDrop(RoughStoneId, 1 + bonus)],
            WorldTileTypes.WoodWall => [new ResourceDrop(CutWoodId, 2 + bonus)],
            WorldTileTypes.WoodFloor or WorldTileTypes.Railing => [new ResourceDrop(CutWoodId, 1 + bonus)],
            WorldTileTypes.HitchPost => [new ResourceDrop(CutWoodId, 1 + Math.Min(1, bonus))],
            WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest => [new ResourceDrop(CutWoodId, 1 + bonus)],
            _ => Array.Empty<ResourceDrop>()
        };
        return drops;
    }

    /// <summary>
    /// Axe for timber / aura trees; sickle or scythe for grain and soft brush; hoe is till-only (no destroy bonus).
    /// </summary>
    public static bool IsPreferredHarvestTool(string? tileType, string? toolItemId)
    {
        if (string.IsNullOrWhiteSpace(toolItemId))
        {
            return false;
        }

        var type = WorldTileTypes.Normalize(tileType);
        var tool = toolItemId.Trim();
        return type switch
        {
            WorldTileTypes.Tree or WorldTileTypes.Sapling or WorldTileTypes.AuraTree or
            WorldTileTypes.SacredAuraTree or WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or
            WorldTileTypes.Railing or WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest =>
                IsTool(tool, IronAxeId) || IsTool(tool, "iron-hatchet"),
            WorldTileTypes.GrainCrop =>
                IsTool(tool, IronSickleId) || IsTool(tool, IronScytheId),
            WorldTileTypes.Bush or WorldTileTypes.Herb or WorldTileTypes.Flower or
            WorldTileTypes.Vine or WorldTileTypes.Thornvine =>
                IsTool(tool, IronSickleId) || IsTool(tool, IronScytheId),
            _ => false
        };
    }

    public static int PreferredToolBonusAmount(string? tileType, string? toolItemId)
    {
        if (!IsPreferredHarvestTool(tileType, toolItemId))
        {
            return 0;
        }

        var type = WorldTileTypes.Normalize(tileType);
        var tool = toolItemId!.Trim();

        // Full axe / scythe bonus; hatchet and sickle are a step down on their jobs.
        if (type is WorldTileTypes.Tree or WorldTileTypes.Sapling or WorldTileTypes.AuraTree or
            WorldTileTypes.SacredAuraTree or WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or
            WorldTileTypes.Railing or WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest)
        {
            return IsTool(tool, IronAxeId) ? PreferredToolBonus : 1;
        }

        if (type is WorldTileTypes.GrainCrop)
        {
            return IsTool(tool, IronScytheId) ? PreferredToolBonus : 1;
        }

        return IsTool(tool, IronScytheId) ? PreferredToolBonus : 1;
    }

    private static bool IsTool(string tool, string expected) =>
        string.Equals(tool, expected, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<ResourceDrop> WithOptionalSeed(
        IReadOnlyList<ResourceDrop> baseDrops,
        string? seedId,
        int tileX,
        int tileY,
        int chanceMod)
    {
        if (string.IsNullOrWhiteSpace(seedId))
        {
            return baseDrops;
        }

        // Deterministic light chance so harvests occasionally yield plantable seeds.
        var roll = Math.Abs(unchecked(tileX * 13 + tileY * 29)) % Math.Max(1, chanceMod);
        if (roll != 0)
        {
            return baseDrops;
        }

        var list = new List<ResourceDrop>(baseDrops.Count + 1);
        list.AddRange(baseDrops);
        list.Add(new ResourceDrop(seedId, 1));
        return list;
    }

    /// <summary>
    /// Sword/Force fell timber cleanly; Earth/Force crack stone; Life/Sword strip living brush.
    /// </summary>
    public static bool IsPreferredHarvestAspect(string? tileType, string? attackAspect)
    {
        if (string.IsNullOrWhiteSpace(attackAspect))
        {
            return false;
        }

        var type = WorldTileTypes.Normalize(tileType);
        var aspect = AuraAspects.Normalize(attackAspect);
        return type switch
        {
            WorldTileTypes.Tree or WorldTileTypes.Sapling or WorldTileTypes.AuraTree or
            WorldTileTypes.SacredAuraTree or WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or
            WorldTileTypes.Railing or WorldTileTypes.HitchPost or WorldTileTypes.StairsNorth or
            WorldTileTypes.StairsSouth or WorldTileTypes.StairsEast or WorldTileTypes.StairsWest =>
                IsAspect(aspect, AuraAspects.Sword) || IsAspect(aspect, AuraAspects.Force),
            WorldTileTypes.Rock or WorldTileTypes.Boulder or
            WorldTileTypes.StoneWall or WorldTileTypes.StoneFloor =>
                IsAspect(aspect, AuraAspects.Earth) || IsAspect(aspect, AuraAspects.Force),
            WorldTileTypes.Bush or WorldTileTypes.Herb or WorldTileTypes.Flower or
            WorldTileTypes.Vine or WorldTileTypes.Thornvine or WorldTileTypes.GrainCrop =>
                IsAspect(aspect, AuraAspects.Life) || IsAspect(aspect, AuraAspects.Sword),
            _ => false
        };
    }

    private static bool YieldsCharcoalWhenBurned(string type) =>
        type is WorldTileTypes.Tree or WorldTileTypes.Sapling or WorldTileTypes.AuraTree or
            WorldTileTypes.SacredAuraTree or WorldTileTypes.GrainCrop or WorldTileTypes.Bush or
            WorldTileTypes.Herb or WorldTileTypes.Flower or WorldTileTypes.Vine or WorldTileTypes.Thornvine or
            WorldTileTypes.WoodWall or WorldTileTypes.WoodFloor or WorldTileTypes.Railing or
            WorldTileTypes.HitchPost or
            WorldTileTypes.StairsNorth or WorldTileTypes.StairsSouth or
            WorldTileTypes.StairsEast or WorldTileTypes.StairsWest;

    private static bool IsFireAspect(string? aspect) =>
        IsAspect(aspect, AuraAspects.Fire);

    private static bool IsAspect(string? aspect, string expected) =>
        !string.IsNullOrWhiteSpace(aspect) &&
        string.Equals(aspect, expected, StringComparison.OrdinalIgnoreCase);
}
