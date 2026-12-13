using Game.Core.Models;
using Game.Core.Simulation;
using Xunit;

namespace Game.Tests;

public sealed class StarterFoodMadraBowlQuestsTests
{
    [Fact]
    public void HospitalityChests_StillSeedInAllStarterClanTowns()
    {
        var chests = SacredValleyNpcCatalog.BuildHospitalityChests();
        Assert.Equal(3, chests.Count);
        Assert.Contains(chests, c =>
            c.Id == SacredValleyNpcCatalog.WeiHospitalityChestId &&
            c.ZoneId == SacredValleyZoneCatalog.Ids.Wei &&
            c.Items.Any(i => i.ItemDefinitionId == ResourceDropRules.TrailBreadId) &&
            c.Items.Any(i => i.ItemDefinitionId == "spirit-water-flask"));
        Assert.Contains(chests, c => c.Id == SacredValleyNpcCatalog.LiHospitalityChestId);
        Assert.Contains(chests, c => c.Id == SacredValleyNpcCatalog.KazanHospitalityChestId);
    }

    [Fact]
    public void FamilyVillagers_OfferMadraBowlAndTypeLines_InWeiLiKazan()
    {
        var npcs = SacredValleyNpcCatalog.BuildAll();
        foreach (var (template, bowl) in new[]
                 {
                     ("wei-villager-kelsa", QuestCatalog.WeiMadraBowlId),
                     ("li-villager-saet", QuestCatalog.LiMadraBowlId),
                     ("kazan-villager-mira", QuestCatalog.KazanMadraBowlId)
                 })
        {
            var npc = Assert.Single(npcs, n => n.TemplateId == template);
            Assert.Contains(bowl, npc.OfferedQuestIds);
            Assert.Contains(QuestCatalog.PathStrikerId, npc.OfferedQuestIds);
            Assert.Contains(QuestCatalog.PathUnsouledId, npc.OfferedQuestIds);
            Assert.DoesNotContain(npc.OfferedQuestIds, id => id.Contains("boil", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void MadraBowlReveal_IsDeterministicFromResonanceSeed_AndIncludesUnsouled()
    {
        var a = MadraBowlReveal.RevealFromSeed(42);
        var b = MadraBowlReveal.RevealFromSeed(42);
        Assert.Equal(a, b);
        Assert.Contains(a, MadraBowlReveal.All);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var seed = 1; seed <= 500; seed++)
        {
            seen.Add(MadraBowlReveal.RevealFromSeed(seed));
        }

        Assert.Contains(TechniqueTypes.Striker, seen);
        Assert.Contains(TechniqueTypes.Enforcer, seen);
        Assert.Contains(TechniqueTypes.Forger, seen);
        Assert.Contains(TechniqueTypes.Ruler, seen);
        Assert.Contains(MadraBowlReveal.Unsouled, seen);
    }

    [Fact]
    public void TypeLines_GateOnBowlAndMatchingReveal()
    {
        // Pick a seed that reveals Striker.
        var strikerSeed = FindSeed(TechniqueTypes.Striker);
        var character = CreateClanCharacter("StrikerKid", AffiliationCatalog.Ids.Wei, strikerSeed);

        Assert.True(QuestCatalog.IsEligibleToOffer(character, QuestCatalog.Get(QuestCatalog.WeiMadraBowlId)!));
        Assert.False(QuestCatalog.IsEligibleToOffer(character, QuestCatalog.Get(QuestCatalog.PathStrikerId)!));
        Assert.False(QuestCatalog.IsEligibleToOffer(character, QuestCatalog.Get("wei-join-fox-favor")!));

        CompleteQuest(character, QuestCatalog.WeiMadraBowlId);
        Assert.True(QuestCatalog.IsEligibleToOffer(character, QuestCatalog.Get(QuestCatalog.PathStrikerId)!));
        Assert.False(QuestCatalog.IsEligibleToOffer(character, QuestCatalog.Get(QuestCatalog.PathEnforcerId)!));
        Assert.False(QuestCatalog.IsEligibleToOffer(character, QuestCatalog.Get(QuestCatalog.PathUnsouledId)!));

        CompleteQuest(character, QuestCatalog.PathStrikerId);
        Assert.True(QuestCatalog.IsEligibleToOffer(character, QuestCatalog.Get("wei-join-fox-favor")!));
    }

    [Fact]
    public void RevealQuest_CompletesWithTypedMessage_AndUnlocksStarterTechnique()
    {
        var seed = FindSeed(TechniqueTypes.Forger);
        var character = CreateClanCharacter("ForgerKid", AffiliationCatalog.Ids.Li, seed);
        Assert.True(QuestRules.TryAccept(character, QuestCatalog.LiMadraBowlId, out _, out _));

        Assert.True(QuestRules.TryCompleteRevealQuest(
            character,
            QuestCatalog.Get(QuestCatalog.LiMadraBowlId)!,
            "Saet Li",
            (_, _) => true,
            _ => true,
            out var message,
            out var revealed));

        Assert.Equal(TechniqueTypes.Forger, revealed);
        Assert.Contains("Forger", message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(QuestStatuses.Completed, QuestCatalog.EnsureRow(character, QuestCatalog.LiMadraBowlId).Status);
        Assert.True(DiscoveryArts.HasTechnique(character, "pure-hollow-aegis"));
        Assert.True(DiscoveryArts.HasCycling(character, CyclingTechniques.RavenousDraw));
    }

    [Fact]
    public void TickEngine_KelsaOffersBowl_AndJoinHiddenUntilTypeLine()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.LoadNpcs(SacredValleyNpcCatalog.BuildAll());
        engine.SetWorldTimeOfDayHours(10f);

        var character = CreateClanCharacter("Starter", AffiliationCatalog.Ids.Wei, FindSeed(TechniqueTypes.Striker));
        character.ZoneId = SacredValleyZoneCatalog.Ids.Wei;
        engine.EnterWorld("conn-bowl", character);

        var kelsa = engine.GetNpcSnapshots().First(n => n.TemplateId == "wei-villager-kelsa");
        engine.LeaveWorld("conn-bowl", out _, out var left);
        left!.X = kelsa.X;
        left.Y = kelsa.Y;
        left.Z = kelsa.Z;
        engine.EnterWorld("conn-bowl", left);

        var talk = engine.TalkToNpc("conn-bowl", kelsa.NpcId);
        Assert.True(talk.Success, talk.Message);
        Assert.Contains(talk.AvailableQuests ?? [], q => q.QuestId == QuestCatalog.WeiMadraBowlId);
        Assert.DoesNotContain(talk.AvailableQuests ?? [], q => q.QuestId == QuestCatalog.PathStrikerId);

        var accept = engine.AcceptNpcQuest("conn-bowl", kelsa.NpcId, QuestCatalog.WeiMadraBowlId);
        Assert.True(accept.Success, accept.Message);
        var turnIn = engine.TurnInNpcQuest("conn-bowl", kelsa.NpcId, QuestCatalog.WeiMadraBowlId);
        Assert.True(turnIn.Success, turnIn.Message);
        Assert.Contains("Striker", turnIn.Message, StringComparison.OrdinalIgnoreCase);

        var talkAfter = engine.TalkToNpc("conn-bowl", kelsa.NpcId);
        Assert.Contains(talkAfter.AvailableQuests ?? [], q => q.QuestId == QuestCatalog.PathStrikerId);

        var whisper = engine.GetNpcSnapshots().First(n =>
            n.TemplateId == "wei-teacher-whisper" &&
            n.ZoneId == SacredValleyZoneCatalog.Ids.Wei);
        engine.LeaveWorld("conn-bowl", out _, out var nearTeacher);
        nearTeacher!.X = whisper.X;
        nearTeacher.Y = whisper.Y;
        nearTeacher.Z = whisper.Z;
        engine.EnterWorld("conn-bowl", nearTeacher);

        var teacherTalk = engine.TalkToNpc("conn-bowl", whisper.NpcId);
        Assert.DoesNotContain(teacherTalk.AvailableQuests ?? [], q => q.QuestId == "wei-join-fox-favor");
    }

    [Fact]
    public void LiAndKazan_JoinQuestsRequireAnyTypeLine()
    {
        var li = CreateClanCharacter("LiKid", AffiliationCatalog.Ids.Li, FindSeed(MadraBowlReveal.Unsouled));
        Assert.False(QuestCatalog.IsEligibleToOffer(li, QuestCatalog.Get("li-join-serpent-gift")!));
        CompleteQuest(li, QuestCatalog.LiMadraBowlId);
        Assert.True(QuestCatalog.IsEligibleToOffer(li, QuestCatalog.Get(QuestCatalog.PathUnsouledId)!));
        CompleteQuest(li, QuestCatalog.PathUnsouledId);
        Assert.True(QuestCatalog.IsEligibleToOffer(li, QuestCatalog.Get("li-join-serpent-gift")!));
        Assert.False(QuestCatalog.IsEligibleToOffer(li, QuestCatalog.Get("li-lesson-serpents-fang")!));
        CompleteQuest(li, "li-join-serpent-gift");
        Assert.True(QuestCatalog.IsEligibleToOffer(li, QuestCatalog.Get("li-lesson-serpents-fang")!));

        var kazan = CreateClanCharacter("OreKid", AffiliationCatalog.Ids.Kazan, FindSeed(TechniqueTypes.Ruler));
        CompleteQuest(kazan, QuestCatalog.KazanMadraBowlId);
        CompleteQuest(kazan, QuestCatalog.PathRulerId);
        Assert.True(QuestCatalog.IsEligibleToOffer(kazan, QuestCatalog.Get("kazan-join-ore-tithe")!));
        Assert.False(QuestCatalog.IsEligibleToOffer(kazan, QuestCatalog.Get("kazan-lesson-stone-hammer")!));
        CompleteQuest(kazan, "kazan-join-ore-tithe");
        Assert.True(QuestCatalog.IsEligibleToOffer(kazan, QuestCatalog.Get("kazan-lesson-stone-hammer")!));
    }

    [Fact]
    public void Kazan_HasPrimerStashAndSortQuest()
    {
        var stash = Assert.Single(SacredValleyNpcCatalog.BuildKazanPrimerStash());
        Assert.Equal(SacredValleyNpcCatalog.KazanPrimerChestId, stash.Id);
        Assert.Contains(stash.Items, i => i.ItemDefinitionId == "mountain-heart-primer");
        Assert.Contains(InventoryRules.BuildStarterItemDefinitions(), d => d.Id == "mountain-heart-primer");

        var tam = Assert.Single(
            SacredValleyNpcCatalog.BuildAll(),
            n => n.TemplateId == "kazan-villager-tam");
        Assert.Contains("kazan-sort-ore", tam.OfferedQuestIds);
        Assert.NotNull(QuestCatalog.Get("kazan-sort-ore"));
    }

    [Fact]
    public void Li_HasPrimerStashAndGatherQuest()
    {
        var stash = Assert.Single(SacredValleyNpcCatalog.BuildLiPrimerStash());
        Assert.Equal(SacredValleyNpcCatalog.LiPrimerChestId, stash.Id);
        Assert.Contains(stash.Items, i => i.ItemDefinitionId == "serpent-tree-primer");
        Assert.Contains(InventoryRules.BuildStarterItemDefinitions(), d => d.Id == "serpent-tree-primer");

        var rens = Assert.Single(
            SacredValleyNpcCatalog.BuildAll(),
            n => n.TemplateId == "li-villager-rens");
        Assert.Contains("li-gather-fiber", rens.OfferedQuestIds);
        Assert.NotNull(QuestCatalog.Get("li-gather-fiber"));
    }

    private static int FindSeed(string pathType)
    {
        for (var seed = 1; seed < 10_000; seed++)
        {
            if (string.Equals(MadraBowlReveal.RevealFromSeed(seed), pathType, StringComparison.OrdinalIgnoreCase))
            {
                return seed;
            }
        }

        throw new InvalidOperationException($"No ResonanceSeed found for {pathType}");
    }

    private static PlayerCharacter CreateClanCharacter(string name, string clanId, int resonanceSeed)
    {
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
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
            ResonanceSeed = resonanceSeed,
            QuestProgressJson = "[]"
        };
        var core = character.EnsureActiveCore();
        core.AspectCompositionJson = CoreAspectMix.Serialize(new Dictionary<string, float>
        {
            [AuraAspects.Pure] = 1f
        });
        core.TargetAspectRatioJson = AffiliationCatalog.BuildPathGoalJson(clanId, null);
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
