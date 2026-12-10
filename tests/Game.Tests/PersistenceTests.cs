using Game.Core.Exceptions;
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
        var character = await playerRepo.CreateCharacterAsync(account.Id, "Yerin");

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
        Assert.Equal("StartingValley_Center", storedCharacter.ZoneId);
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
