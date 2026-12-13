using Game.Core.Exceptions;
using Game.Core.Models;
using Game.Core.Simulation;
using Game.Persistence;
using Game.Persistence.Repositories;
using Game.Persistence.WriteBehind;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Game.Tests;

public sealed class PersistenceTests
{
    [Fact]
    public async Task CreateAccount_And_CreateCharacter_PersistImmediately()
    {
        var factory = new InMemoryGameDbContextFactory();
        var buffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var accountRepo = new AccountRepository(factory, buffer);
        var playerRepo = new PlayerRepository(factory, buffer);

        var account = await accountRepo.CreateAccountAsync("SacredArtist");
        var character = await playerRepo.CreateCharacterAsync(
            account.Id,
            "Yerin",
            clanId: AffiliationCatalog.Ids.Wei);

        // Verify immediate visibility in a fresh DbContext without flushing the write-behind queue.
        await using var verifyDb = await factory.CreateDbContextAsync();
        var storedAccount = await verifyDb.Accounts.FindAsync(account.Id);
        var storedCharacter = await verifyDb.Characters.FindAsync(character.Id);

        Assert.NotNull(storedAccount);
        Assert.Equal("SacredArtist", storedAccount!.DisplayName);
        Assert.Equal("Foundation", storedAccount.HighestStageReached);

        Assert.NotNull(storedCharacter);
        Assert.Equal("Yerin", storedCharacter!.Name);
        Assert.Equal("Foundation", storedCharacter.Stage);
        Assert.Equal(AffiliationCatalog.Ids.Wei, storedCharacter.ClanId);
        Assert.Equal(SacredValleyZoneCatalog.Ids.Wei, storedCharacter.ZoneId);
        Assert.Equal(1, storedCharacter.Version);
    }

    [Fact]
    public async Task MarkStateUpdated_And_FlushAllAsync_PersistsDirtyUpdatesAndIncrementsVersion()
    {
        var factory = new InMemoryGameDbContextFactory();
        var buffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var accountRepo = new AccountRepository(factory, buffer);
        var playerRepo = new PlayerRepository(factory, buffer);

        var account = await accountRepo.CreateAccountAsync("CacheTester");
        var character = await playerRepo.CreateCharacterAsync(account.Id, "Eithan");

        var updatedTimestamp = DateTime.UtcNow.AddMinutes(5);
        character.LastSeenAt = updatedTimestamp;
        character.X = 12.5f;
        character.Y = -4.25f;

        playerRepo.MarkStateUpdated(character);

        Assert.Equal(1, buffer.PendingDirtyCount);
        Assert.Equal(2, character.Version);

        await playerRepo.FlushAllAsync();

        Assert.Equal(0, buffer.PendingDirtyCount);

        await using var verifyDb = await factory.CreateDbContextAsync();
        var stored = await verifyDb.Characters.FindAsync(character.Id);

        Assert.NotNull(stored);
        Assert.Equal(2, stored!.Version);
        Assert.Equal(12.5f, stored.X);
        Assert.Equal(-4.25f, stored.Y);
        Assert.Equal(updatedTimestamp, stored.LastSeenAt);
    }

    [Fact]
    public async Task DeleteCharacter_And_DeleteAccount_RemoveRowsAndEvictWriteBehindCache()
    {
        var factory = new InMemoryGameDbContextFactory();
        var buffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var accountRepo = new AccountRepository(factory, buffer);
        var playerRepo = new PlayerRepository(factory, buffer);

        var account = await accountRepo.CreateAccountAsync("DeleteTarget");
        var first = await playerRepo.CreateCharacterAsync(account.Id, "Mercy");
        var second = await playerRepo.CreateCharacterAsync(account.Id, "Ziel");

        // Mark both dirty in the write-behind buffer before deleting.
        first.LastSeenAt = DateTime.UtcNow.AddMinutes(1);
        second.LastSeenAt = DateTime.UtcNow.AddMinutes(1);
        playerRepo.MarkStateUpdated(first);
        playerRepo.MarkStateUpdated(second);
        Assert.Equal(2, buffer.PendingDirtyCount);

        // Delete a single character first.
        Assert.True(await playerRepo.DeleteCharacterAsync(first.Id));
        Assert.False(await playerRepo.DeleteCharacterAsync(first.Id));
        Assert.Equal(1, buffer.PendingDirtyCount);
        Assert.Null(await playerRepo.GetByIdAsync(first.Id));

        // Delete the parent account and verify remaining child character & dirty cache entry are evicted.
        Assert.True(await accountRepo.DeleteAccountAsync(account.Id));
        Assert.False(await accountRepo.DeleteAccountAsync(account.Id));
        Assert.Equal(0, buffer.PendingDirtyCount);

        await using var verifyDb = await factory.CreateDbContextAsync();
        Assert.Null(await verifyDb.Accounts.FindAsync(account.Id));
        Assert.Null(await verifyDb.Characters.FindAsync(second.Id));
    }

    [Fact]
    public async Task EnsureSeedAdmin_And_SetAdminStatus_PersistPermissions()
    {
        var factory = new InMemoryGameDbContextFactory();
        var buffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var accountRepo = new AccountRepository(factory, buffer);

        var seeded = await accountRepo.EnsureSeedAdminAsync("TestAdmin");
        Assert.NotNull(seeded);
        Assert.True(seeded!.IsAdmin);

        // Calling again when an admin already exists is a no-op.
        Assert.Null(await accountRepo.EnsureSeedAdminAsync("TestAdmin"));

        var player = await accountRepo.CreateAccountAsync("RegularPlayer");
        Assert.False(player.IsAdmin);

        var promoted = await accountRepo.SetAdminStatusAsync(player.Id, isAdmin: true);
        Assert.NotNull(promoted);
        Assert.True(promoted!.IsAdmin);

        var loaded = await accountRepo.GetByDisplayNameAsync("regularplayer");
        Assert.NotNull(loaded);
        Assert.True(loaded!.IsAdmin);
    }

    [Fact]
    public async Task CreateAccount_And_CreateCharacter_RejectCaseInsensitiveDuplicates()
    {
        var factory = new InMemoryGameDbContextFactory();
        var buffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var accountRepo = new AccountRepository(factory, buffer);
        var playerRepo = new PlayerRepository(factory, buffer);

        var firstAccount = await accountRepo.CreateAccountAsync("UniqueOwner");
        var secondAccount = await accountRepo.CreateAccountAsync("SecondOwner");

        await Assert.ThrowsAsync<DuplicateNameException>(() =>
            accountRepo.CreateAccountAsync("  uniqueowner  "));

        await playerRepo.CreateCharacterAsync(firstAccount.Id, "Orthos");

        // Reject duplicate character name on the same account and across a different account.
        await Assert.ThrowsAsync<DuplicateNameException>(() =>
            playerRepo.CreateCharacterAsync(firstAccount.Id, "orthos"));
        await Assert.ThrowsAsync<DuplicateNameException>(() =>
            playerRepo.CreateCharacterAsync(secondAccount.Id, "  ORTHOS "));
    }

    [Fact]
    public async Task WriteBehindBuffer_PersistsClanSchoolReputationAndTeachUnlocks()
    {
        var factory = new InMemoryGameDbContextFactory();
        var buffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var accountRepo = new AccountRepository(factory, buffer);
        var playerRepo = new PlayerRepository(factory, buffer);

        var account = await accountRepo.CreateAccountAsync("PathJoiner");
        var created = await playerRepo.CreateCharacterAsync(account.Id, "PathJoinerChar", clanId: AffiliationCatalog.Ids.Wei);
        Assert.Equal(AffiliationCatalog.Ids.Wei, created.ClanId);

        created.ClanId = AffiliationCatalog.Ids.Clanless;
        created.SchoolId = AffiliationCatalog.Ids.HeavensGlory;
        created.FactionReputationJson = """{"wei":12,"heavens-glory":30}""";
        created.UnlockedTeachIdsJson = """["wei-foxfire-flash"]""";
        created.EnsureActiveCore().TargetAspectRatioJson =
            AffiliationCatalog.BuildPathGoalJson(created.ClanId, created.SchoolId);

        playerRepo.MarkStateUpdated(created);
        await playerRepo.FlushCharacterAsync(created.Id);

        var freshBuffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var freshRepo = new PlayerRepository(factory, freshBuffer);
        var reloaded = await freshRepo.GetByIdAsync(created.Id);

        Assert.NotNull(reloaded);
        Assert.Equal(AffiliationCatalog.Ids.Clanless, reloaded!.ClanId);
        Assert.Equal(AffiliationCatalog.Ids.HeavensGlory, reloaded.SchoolId);
        Assert.Contains("heavens-glory", reloaded.FactionReputationJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("wei-foxfire-flash", reloaded.UnlockedTeachIdsJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WriteBehindBuffer_PersistsSplitPlayerCoresAndMixedAffinities()
    {
        var factory = new InMemoryGameDbContextFactory();
        var buffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var accountRepo = new AccountRepository(factory, buffer);
        var playerRepo = new PlayerRepository(factory, buffer);

        var account = await accountRepo.CreateAccountAsync("TwinStarOwner");
        var created = await playerRepo.CreateCharacterAsync(account.Id, "WeiShiLindon");
        Assert.Single(created.Cores);
        Assert.Equal(created.Cores[0].Id, created.ActiveCoreId);

        // Add a second split core with mixed affinity and Wellspring technique, flush, then reload from a fresh buffer.
        var twinCore = new PlayerCore
        {
            Id = Guid.NewGuid(),
            CharacterId = created.Id,
            CoreIndex = 1,
            Name = "Twin Core",
            AspectCompositionJson = """{"Fire":0.65,"Sword":0.35}""",
            TargetAspectRatioJson = """{"Fire":0.6,"Sword":0.4}""",
            ActiveCyclingTechnique = CyclingTechniques.Wellspring,
            MadraCurrent = 40f,
            MadraMax = 40f,
            CoreDensity = 120f,
            MadraRegenRate = 2.1f
        };
        created.Cores[0].MadraMax = 40f;
        created.Cores.Add(twinCore);
        created.ActiveCoreId = twinCore.Id;

        playerRepo.MarkStateUpdated(created);
        await playerRepo.FlushCharacterAsync(created.Id);

        var freshBuffer = new CharacterWriteBehindBuffer(factory, NullLogger<CharacterWriteBehindBuffer>.Instance);
        var freshRepo = new PlayerRepository(factory, freshBuffer);
        var reloaded = await freshRepo.GetByIdAsync(created.Id);

        Assert.NotNull(reloaded);
        Assert.Equal(2, reloaded!.Cores.Count);
        Assert.Equal(twinCore.Id, reloaded.ActiveCoreId);
        Assert.Equal(CyclingTechniques.Wellspring, reloaded.Cores[1].ActiveCyclingTechnique);
        Assert.Equal(2.1f, reloaded.Cores[1].MadraRegenRate, 2);
        Assert.Equal("65% Fire / 35% Sword", reloaded.Cores[1].GetAspectSummary());
        Assert.Equal("60% Fire / 40% Sword", reloaded.Cores[1].GetTargetRatioSummary());
    }

    [Fact]
    public async Task InventoryRepository_Persists_AndDeletes_GroundItemContainer()
    {
        var factory = new InMemoryGameDbContextFactory();
        var repo = new InventoryRepository(factory);
        await repo.SeedItemDefinitionsIfEmptyAsync(Game.Core.Simulation.InventoryRules.BuildStarterItemDefinitions());

        var groundId = Guid.NewGuid();
        var ground = new InventoryContainer
        {
            Id = groundId,
            OwnerCharacterId = null,
            ContainerType = ContainerTypes.GroundItem,
            Name = "Ancient Sword Rack",
            MaxSlots = 1,
            MaxWeight = 50f,
            MaxItemBulk = 30,
            IsStealable = true,
            IsPrivate = false,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = 4.2f,
            Z = 0f,
            Items =
            [
                new InventoryItem
                {
                    Id = Guid.NewGuid(),
                    ContainerId = groundId,
                    ItemDefinitionId = "ancient-sword-rack",
                    Quantity = 1,
                    SlotIndex = 0
                }
            ]
        };

        await repo.SaveContainersAsync([ground]);
        var loaded = await repo.GetWorldContainersAsync("StartingValley_Center");
        var savedGround = Assert.Single(loaded, c => c.Id == groundId);
        Assert.Equal(ContainerTypes.GroundItem, savedGround.ContainerType);
        Assert.Single(savedGround.Items);

        Assert.True(await repo.DeleteContainerAsync(groundId));
        var afterDelete = await repo.GetWorldContainersAsync("StartingValley_Center");
        Assert.DoesNotContain(afterDelete, c => c.Id == groundId);
    }

    private sealed class InMemoryGameDbContextFactory : IDbContextFactory<GameDbContext>
    {
        private readonly DbContextOptions<GameDbContext> _options = new DbContextOptionsBuilder<GameDbContext>()
            .UseInMemoryDatabase($"CradleRpgTest_{Guid.NewGuid():N}")
            .Options;

        public GameDbContext CreateDbContext() => new(_options);

        public Task<GameDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }
}
