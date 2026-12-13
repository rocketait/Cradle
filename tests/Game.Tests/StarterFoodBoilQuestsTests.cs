using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class StarterFoodBoilQuestsTests
{
    [Fact]
    public void HospitalityChests_SeedInAllStarterClanTowns()
    {
        var chests = SacredValleyNpcCatalog.BuildHospitalityChests();
        Assert.Equal(3, chests.Count);
        Assert.Contains(chests, c =>
            c.Id == SacredValleyNpcCatalog.WeiHospitalityChestId &&
            c.ZoneId == SacredValleyZoneCatalog.Ids.Wei &&
            c.Items.Any(i => i.ItemDefinitionId == ResourceDropRules.TrailBreadId) &&
            c.Items.Any(i => i.ItemDefinitionId == "spirit-water-flask"));
        Assert.Contains(chests, c =>
            c.Id == SacredValleyNpcCatalog.LiHospitalityChestId &&
            c.ZoneId == SacredValleyZoneCatalog.Ids.Li);
        Assert.Contains(chests, c =>
            c.Id == SacredValleyNpcCatalog.KazanHospitalityChestId &&
            c.ZoneId == SacredValleyZoneCatalog.Ids.Kazan);

        // Hospitality only — no craft-station kits in family chests.
        Assert.All(chests, c =>
            Assert.DoesNotContain(c.Items, i =>
                i.ItemDefinitionId is "workbench-kit" or "sawmill-kit" or "forge-kit" or
                ValleyCraftExpansionCatalog.CookingPotId));
    }

    [Fact]
    public void FamilyVillagers_OfferBoilAndPathQuests_InWeiLiKazan()
    {
        var npcs = SacredValleyNpcCatalog.BuildAll();
        var kelsa = Assert.Single(npcs, n => n.TemplateId == "wei-villager-kelsa");
        Assert.Contains(QuestCatalog.WeiFirstBoilId, kelsa.OfferedQuestIds);
        Assert.Contains(QuestCatalog.WeiPathLightId, kelsa.OfferedQuestIds);
        Assert.Contains(QuestCatalog.WeiPathDreamsId, kelsa.OfferedQuestIds);

        var saet = Assert.Single(npcs, n => n.TemplateId == "li-villager-saet");
        Assert.Contains(QuestCatalog.LiFirstBoilId, saet.OfferedQuestIds);
        Assert.Contains(QuestCatalog.LiPathVenomId, saet.OfferedQuestIds);

        var mira = Assert.Single(npcs, n => n.TemplateId == "kazan-villager-mira");
        Assert.Contains(QuestCatalog.KazanFirstBoilId, mira.OfferedQuestIds);
        Assert.Contains(QuestCatalog.KazanPathEarthId, mira.OfferedQuestIds);
    }

    [Fact]
    public void PathQuests_GateOnBoil_AndAspectLines_WhilePureSeesBothWeiBranches()
    {
        var pure = CreateClanCharacter("PureWei", AffiliationCatalog.Ids.Wei);
        Assert.True(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get(QuestCatalog.WeiFirstBoilId)!));
        Assert.False(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get(QuestCatalog.WeiPathLightId)!));
        Assert.False(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get(QuestCatalog.WeiPathDreamsId)!));
        Assert.False(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get("wei-join-fox-favor")!));

        CompleteQuest(pure, QuestCatalog.WeiFirstBoilId);
        Assert.True(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get(QuestCatalog.WeiPathLightId)!));
        Assert.True(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get(QuestCatalog.WeiPathDreamsId)!));

        // Aspect picks a line: Light core hides Dreams branch.
        var lightCore = pure.EnsureActiveCore();
        lightCore.AspectCompositionJson = CoreAspectMix.Serialize(new Dictionary<string, float>
        {
            [AuraAspects.Light] = 0.7f,
            [AuraAspects.Pure] = 0.3f
        });
        Assert.True(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get(QuestCatalog.WeiPathLightId)!));
        Assert.False(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get(QuestCatalog.WeiPathDreamsId)!));

        CompleteQuest(pure, QuestCatalog.WeiPathLightId);
        Assert.True(QuestCatalog.IsEligibleToOffer(pure, QuestCatalog.Get("wei-join-fox-favor")!));
    }

    [Fact]
    public void FocusBoilQuest_TracksDensityAndCompletes()
    {
        var character = CreateClanCharacter("Boiler", AffiliationCatalog.Ids.Wei);
        Assert.True(QuestRules.TryAccept(character, QuestCatalog.WeiFirstBoilId, out _, out var row));
        Assert.NotNull(row);
        Assert.Equal(QuestStatuses.Active, row!.Status);

        character.EnsureActiveCore().CoreDensity = 4f;
        Assert.True(QuestRules.TryRegisterFocusDensity(character, 4f, out _));
        row = QuestCatalog.EnsureRow(character, QuestCatalog.WeiFirstBoilId);
        Assert.Equal(4, row.Progress);

        Assert.False(QuestRules.TryCompleteFocusQuest(
            character,
            QuestCatalog.Get(QuestCatalog.WeiFirstBoilId)!,
            (_, _) => true,
            _ => true,
            out _));

        character.EnsureActiveCore().CoreDensity = QuestCatalog.FirstBoilDensityTarget;
        Assert.True(QuestRules.TryRegisterFocusDensity(
            character,
            QuestCatalog.FirstBoilDensityTarget,
            out var celeb));
        Assert.Contains("boiled", celeb, StringComparison.OrdinalIgnoreCase);

        Assert.True(QuestRules.TryCompleteFocusQuest(
            character,
            QuestCatalog.Get(QuestCatalog.WeiFirstBoilId)!,
            (_, _) => true,
            _ => true,
            out var msg));
        Assert.Contains("boiled", msg, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(QuestStatuses.Completed, QuestCatalog.EnsureRow(character, QuestCatalog.WeiFirstBoilId).Status);
        Assert.True(DiscoveryArts.HasCycling(character, CyclingTechniques.StillWater));
    }

    [Fact]
    public void TickEngine_KelsaOffersFirstBoil_AndFoxFavorHiddenUntilPath()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadNpcs(SacredValleyNpcCatalog.BuildAll());
        engine.SetWorldTimeOfDayHours(10f);

        var character = CreateClanCharacter("Starter", AffiliationCatalog.Ids.Wei);
        character.ZoneId = SacredValleyZoneCatalog.Ids.Wei;
        character.X = 2f;
        character.Y = 3f;
        character.Z = 0f;
        engine.EnterWorld("conn-boil", character);

        var kelsa = engine.GetNpcSnapshots().First(n => n.TemplateId == "wei-villager-kelsa");
        // Place player on Kelsa for talk.
        engine.LeaveWorld("conn-boil", out _, out var left);
        left!.X = kelsa.X;
        left.Y = kelsa.Y;
        left.Z = kelsa.Z;
        engine.EnterWorld("conn-boil", left);

        var talk = engine.TalkToNpc("conn-boil", kelsa.NpcId);
        Assert.True(talk.Success, talk.Message);
        Assert.Contains(talk.AvailableQuests ?? [], q => q.QuestId == QuestCatalog.WeiFirstBoilId);
        Assert.DoesNotContain(talk.AvailableQuests ?? [], q => q.QuestId == QuestCatalog.WeiPathLightId);

        var whisper = engine.GetNpcSnapshots().First(n =>
            n.TemplateId == "wei-teacher-whisper" &&
            n.ZoneId == SacredValleyZoneCatalog.Ids.Wei);
        engine.LeaveWorld("conn-boil", out _, out var nearTeacher);
        nearTeacher!.X = whisper.X;
        nearTeacher.Y = whisper.Y;
        nearTeacher.Z = whisper.Z;
        engine.EnterWorld("conn-boil", nearTeacher);

        var teacherTalk = engine.TalkToNpc("conn-boil", whisper.NpcId);
        Assert.True(teacherTalk.Success, teacherTalk.Message);
        Assert.DoesNotContain(teacherTalk.AvailableQuests ?? [], q => q.QuestId == "wei-join-fox-favor");
    }

    [Fact]
    public void LiAndKazan_JoinQuestsRequirePathLines()
    {
        var li = CreateClanCharacter("LiKid", AffiliationCatalog.Ids.Li);
        Assert.False(QuestCatalog.IsEligibleToOffer(li, QuestCatalog.Get("li-join-serpent-gift")!));
        CompleteQuest(li, QuestCatalog.LiFirstBoilId);
        Assert.True(QuestCatalog.IsEligibleToOffer(li, QuestCatalog.Get(QuestCatalog.LiPathVenomId)!));
        CompleteQuest(li, QuestCatalog.LiPathVenomId);
        Assert.True(QuestCatalog.IsEligibleToOffer(li, QuestCatalog.Get("li-join-serpent-gift")!));

        var kazan = CreateClanCharacter("OreKid", AffiliationCatalog.Ids.Kazan);
        Assert.False(QuestCatalog.IsEligibleToOffer(kazan, QuestCatalog.Get("kazan-join-ore-tithe")!));
        CompleteQuest(kazan, QuestCatalog.KazanFirstBoilId);
        CompleteQuest(kazan, QuestCatalog.KazanPathEarthId);
        Assert.True(QuestCatalog.IsEligibleToOffer(kazan, QuestCatalog.Get("kazan-join-ore-tithe")!));
    }

    private static PlayerCharacter CreateClanCharacter(string name, string clanId)
    {
        var id = Guid.NewGuid();
        var character = new PlayerCharacter
        {
            Id = id,
            AccountId = Guid.NewGuid(),
            Name = name,
            Stage = "Foundation",
            ZoneId = SacredValleyZoneCatalog.ResolveHomeZoneId(clanId, null),
            ClanId = clanId,
            SchoolId = null,
            X = 0f,
            Y = 0f,
            Z = 0f,
            Health = 100f,
            MaxHealth = 100f,
            MadraCurrent = 40f,
            MadraMax = 40f,
            CoreAspect = AuraAspects.Pure,
            QuestProgressJson = "[]"
        };
        var core = character.EnsureActiveCore();
        core.AspectCompositionJson = CoreAspectMix.Serialize(new Dictionary<string, float>
        {
            [AuraAspects.Pure] = 1f
        });
        core.TargetAspectRatioJson = AffiliationCatalog.BuildPathGoalJson(clanId, null);
        core.CoreDensity = 0f;
        return character;
    }

    private static void CompleteQuest(PlayerCharacter character, string questId)
    {
        var row = QuestCatalog.EnsureRow(character, questId);
        row.Status = QuestStatuses.Completed;
        row.Discovered = true;
        row.Progress = QuestCatalog.Get(questId)?.RequiredCount ?? 1;
        QuestCatalog.SaveRow(character, row);
    }
}
