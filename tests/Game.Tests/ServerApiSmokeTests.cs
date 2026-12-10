using System.Net;
using System.Net.Http.Json;
using Game.Core.Models;
using Game.Persistence;
using Game.Server.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Game.Tests;

public sealed class ServerApiSmokeTests : IClassFixture<ServerApiSmokeTests.GameServerFactory>
{
    private readonly HttpClient _client;

    public ServerApiSmokeTests(GameServerFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task CreateAccount_And_CreateCharacter_EndpointsReturnOkAndPersist()
    {
        // 1. Create an account via POST /api/accounts
        var createAccountResponse = await _client.PostAsJsonAsync(
            "/api/accounts",
            new CreateAccountRequest("WeiShi"));

        Assert.Equal(HttpStatusCode.OK, createAccountResponse.StatusCode);

        var account = await createAccountResponse.Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(account);
        Assert.NotEqual(Guid.Empty, account!.Id);
        Assert.Equal("WeiShi", account.DisplayName);
        Assert.Equal("Foundation", account.HighestStageReached);

        // 2. Verify GET /api/accounts returns the new account
        var accounts = await _client.GetFromJsonAsync<List<Account>>("/api/accounts");
        Assert.NotNull(accounts);
        Assert.Contains(accounts!, a => a.Id == account.Id && a.DisplayName == "WeiShi");

        // 3. Create a character via POST /api/characters
        var createCharacterResponse = await _client.PostAsJsonAsync(
            "/api/characters",
            new CreateCharacterRequest(account.Id, "Lindon"));

        Assert.Equal(HttpStatusCode.OK, createCharacterResponse.StatusCode);

        var character = await createCharacterResponse.Content.ReadFromJsonAsync<PlayerCharacter>();
        Assert.NotNull(character);
        Assert.Equal(account.Id, character!.AccountId);
        Assert.Equal("Lindon", character.Name);
        Assert.Equal("Foundation", character.Stage);
        Assert.Equal("StartingValley_Center", character.ZoneId);
        Assert.Equal(1, character.Version);

        // 4. Verify GET /api/accounts/{accountId}/characters returns the new character
        var characters = await _client.GetFromJsonAsync<List<PlayerCharacter>>(
            $"/api/accounts/{account.Id}/characters");

        Assert.NotNull(characters);
        Assert.Contains(characters!, c => c.Id == character.Id && c.Name == "Lindon");
    }

    [Fact]
    public async Task DeleteCharacter_And_DeleteAccount_EndpointsReturnNoContentAndRemoveRows()
    {
        var account = await (await _client.PostAsJsonAsync(
            "/api/accounts",
            new CreateAccountRequest("TempAccount"))).Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(account);

        var char1 = await (await _client.PostAsJsonAsync(
            "/api/characters",
            new CreateCharacterRequest(account!.Id, "TempChar1"))).Content.ReadFromJsonAsync<PlayerCharacter>();
        var char2 = await (await _client.PostAsJsonAsync(
            "/api/characters",
            new CreateCharacterRequest(account.Id, "TempChar2"))).Content.ReadFromJsonAsync<PlayerCharacter>();
        Assert.NotNull(char1);
        Assert.NotNull(char2);

        // Delete one character and verify it disappears.
        var deleteCharResponse = await _client.DeleteAsync($"/api/characters/{char1!.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteCharResponse.StatusCode);

        var remaining = await _client.GetFromJsonAsync<List<PlayerCharacter>>(
            $"/api/accounts/{account.Id}/characters");
        Assert.NotNull(remaining);
        Assert.DoesNotContain(remaining!, c => c.Id == char1.Id);
        Assert.Contains(remaining!, c => c.Id == char2!.Id);

        // Delete the account and verify 404 on subsequent character lookup.
        var deleteAccountResponse = await _client.DeleteAsync($"/api/accounts/{account.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteAccountResponse.StatusCode);

        var missingResponse = await _client.GetAsync($"/api/accounts/{account.Id}/characters");
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    /// <summary>
    /// Boots <see cref="Program"/> in memory and swaps LocalDB for an isolated EF Core In-Memory database
    /// so API smoke tests execute cleanly in under two seconds.
    /// </summary>
    public sealed class GameServerFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"CradleRpgApiTest_{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                // Remove SQL Server GameDbContext registrations (including EF Core 9/10 internal options configs).
                var toRemove = services
                    .Where(d =>
                        d.ServiceType == typeof(DbContextOptions<GameDbContext>) ||
                        d.ServiceType == typeof(IDbContextFactory<GameDbContext>) ||
                        d.ServiceType == typeof(GameDbContext) ||
                        (d.ServiceType.IsGenericType &&
                         d.ServiceType.GenericTypeArguments.Contains(typeof(GameDbContext))))
                    .ToList();

                foreach (var descriptor in toRemove)
                {
                    services.Remove(descriptor);
                }

                services.AddDbContextFactory<GameDbContext>(options =>
                    options.UseInMemoryDatabase(_databaseName));
            });
        }
    }
}
