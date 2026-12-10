using System.Net;
using System.Net.Http.Json;
using Game.Core.Models;
using Game.Core.Spatial;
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
    public async Task PlayerAuth_And_Characters_Flow_WorksWithoutAdmin()
    {
        // 1. Register a regular player account via POST /api/auth/register
        var registerResponse = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new CreateAccountRequest("WeiShi"));

        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);

        var account = await registerResponse.Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(account);
        Assert.NotEqual(Guid.Empty, account!.Id);
        Assert.Equal("WeiShi", account.DisplayName);
        Assert.Equal("Foundation", account.HighestStageReached);
        Assert.False(account.IsAdmin);

        // 2. Sign in via POST /api/auth/login (case-insensitive)
        var loginResponse = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("weishi"));
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var loggedIn = await loginResponse.Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(loggedIn);
        Assert.Equal(account.Id, loggedIn!.Id);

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

        // 5. Delete the character via DELETE /api/characters/{characterId}
        var deleteCharResponse = await _client.DeleteAsync($"/api/characters/{character.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteCharResponse.StatusCode);

        var afterDelete = await _client.GetFromJsonAsync<List<PlayerCharacter>>(
            $"/api/accounts/{account.Id}/characters");
        Assert.NotNull(afterDelete);
        Assert.DoesNotContain(afterDelete!, c => c.Id == character.Id);
    }

    [Fact]
    public async Task AdminEndpoints_EnforceSqlIsAdmin_AndManageAccountsAndPermissions()
    {
        // 1. Seeded TestAdmin exists on startup with IsAdmin == true
        var adminLogin = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest("TestAdmin"));
        Assert.Equal(HttpStatusCode.OK, adminLogin.StatusCode);

        var testAdmin = await adminLogin.Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(testAdmin);
        Assert.True(testAdmin!.IsAdmin);

        // 2. Missing X-Account-Id -> 401 Unauthorized
        var unauthResponse = await _client.GetAsync("/api/admin/accounts");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // 3. Regular non-admin player -> 403 Forbidden
        var player = await (await _client.PostAsJsonAsync(
            "/api/auth/register",
            new CreateAccountRequest("RegularUser"))).Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(player);
        Assert.False(player!.IsAdmin);

        using (var forbiddenReq = new HttpRequestMessage(HttpMethod.Get, "/api/admin/accounts"))
        {
            forbiddenReq.Headers.Add("X-Account-Id", player.Id.ToString());
            var forbiddenRes = await _client.SendAsync(forbiddenReq);
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);
        }

        // 4. TestAdmin can list accounts -> 200 OK
        using (var listReq = new HttpRequestMessage(HttpMethod.Get, "/api/admin/accounts"))
        {
            listReq.Headers.Add("X-Account-Id", testAdmin.Id.ToString());
            var listRes = await _client.SendAsync(listReq);
            Assert.Equal(HttpStatusCode.OK, listRes.StatusCode);

            var allAccounts = await listRes.Content.ReadFromJsonAsync<List<Account>>();
            Assert.NotNull(allAccounts);
            Assert.Contains(allAccounts!, a => a.Id == player.Id);
        }

        // 5. TestAdmin promotes RegularUser -> RegularUser can now access /api/admin/accounts
        using (var promoteReq = new HttpRequestMessage(HttpMethod.Put, $"/api/admin/accounts/{player.Id}/admin"))
        {
            promoteReq.Headers.Add("X-Account-Id", testAdmin.Id.ToString());
            promoteReq.Content = JsonContent.Create(new SetAdminStatusRequest(true));
            var promoteRes = await _client.SendAsync(promoteReq);
            Assert.Equal(HttpStatusCode.OK, promoteRes.StatusCode);
        }

        using (var promotedCheckReq = new HttpRequestMessage(HttpMethod.Get, "/api/admin/accounts"))
        {
            promotedCheckReq.Headers.Add("X-Account-Id", player.Id.ToString());
            var promotedCheckRes = await _client.SendAsync(promotedCheckReq);
            Assert.Equal(HttpStatusCode.OK, promotedCheckRes.StatusCode);
        }

        // 6. Admin cannot revoke their own admin permissions -> 400 BadRequest
        using (var selfDemoteReq = new HttpRequestMessage(HttpMethod.Put, $"/api/admin/accounts/{testAdmin.Id}/admin"))
        {
            selfDemoteReq.Headers.Add("X-Account-Id", testAdmin.Id.ToString());
            selfDemoteReq.Content = JsonContent.Create(new SetAdminStatusRequest(false));
            var selfDemoteRes = await _client.SendAsync(selfDemoteReq);
            Assert.Equal(HttpStatusCode.BadRequest, selfDemoteRes.StatusCode);
        }

        // 7. Admin deletes RegularUser -> 204 NoContent and account disappears
        using (var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/accounts/{player.Id}"))
        {
            deleteReq.Headers.Add("X-Account-Id", testAdmin.Id.ToString());
            var deleteRes = await _client.SendAsync(deleteReq);
            Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);
        }

        var missingResponse = await _client.GetAsync($"/api/accounts/{player.Id}/characters");
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    [Fact]
    public async Task DuplicateAccount_And_DuplicateCharacterNames_ReturnConflict()
    {
        var acc1Res = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new CreateAccountRequest("UniqueHero"));
        Assert.Equal(HttpStatusCode.OK, acc1Res.StatusCode);
        var acc1 = await acc1Res.Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(acc1);

        // Duplicate account (different casing) -> 409 Conflict
        var dupAccRes = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new CreateAccountRequest("uniquehero"));
        Assert.Equal(HttpStatusCode.Conflict, dupAccRes.StatusCode);

        var acc2 = await (await _client.PostAsJsonAsync(
            "/api/auth/register",
            new CreateAccountRequest("OtherHero"))).Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(acc2);

        // Create character on acc1
        var charRes = await _client.PostAsJsonAsync(
            "/api/characters",
            new CreateCharacterRequest(acc1!.Id, "Dross"));
        Assert.Equal(HttpStatusCode.OK, charRes.StatusCode);

        // Duplicate character on same account -> 409 Conflict
        var dupCharSameAcc = await _client.PostAsJsonAsync(
            "/api/characters",
            new CreateCharacterRequest(acc1.Id, "dross"));
        Assert.Equal(HttpStatusCode.Conflict, dupCharSameAcc.StatusCode);

        // Duplicate character on different account -> 409 Conflict
        var dupCharOtherAcc = await _client.PostAsJsonAsync(
            "/api/characters",
            new CreateCharacterRequest(acc2!.Id, "DROSS"));
        Assert.Equal(HttpStatusCode.Conflict, dupCharOtherAcc.StatusCode);
    }

    [Fact]
    public async Task AdminSettings_CanUpdateTickRateLiveAndRejectOutOfRange()
    {
        var testAdmin = await (await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("TestAdmin"))).Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(testAdmin);

        using (var updateReq = new HttpRequestMessage(HttpMethod.Put, "/api/admin/settings/tick-rate"))
        {
            updateReq.Headers.Add("X-Account-Id", testAdmin!.Id.ToString());
            updateReq.Content = JsonContent.Create(new UpdateTickRateRequest(45));
            var updateRes = await _client.SendAsync(updateReq);
            Assert.Equal(HttpStatusCode.OK, updateRes.StatusCode);

            var updated = await updateRes.Content.ReadFromJsonAsync<ServerSettingsDto>();
            Assert.NotNull(updated);
            Assert.Equal(45, updated!.TickRatePerSecond);
        }

        using (var invalidReq = new HttpRequestMessage(HttpMethod.Put, "/api/admin/settings/tick-rate"))
        {
            invalidReq.Headers.Add("X-Account-Id", testAdmin!.Id.ToString());
            invalidReq.Content = JsonContent.Create(new UpdateTickRateRequest(120));
            var invalidRes = await _client.SendAsync(invalidReq);
            Assert.Equal(HttpStatusCode.BadRequest, invalidRes.StatusCode);
        }

        // Restore default 30 tps so shared fixture stays clean.
        using (var restoreReq = new HttpRequestMessage(HttpMethod.Put, "/api/admin/settings/tick-rate"))
        {
            restoreReq.Headers.Add("X-Account-Id", testAdmin!.Id.ToString());
            restoreReq.Content = JsonContent.Create(new UpdateTickRateRequest(30));
            var restoreRes = await _client.SendAsync(restoreReq);
            Assert.Equal(HttpStatusCode.OK, restoreRes.StatusCode);
        }
    }

    [Fact]
    public async Task AdminCultivationEndpoint_UpdatesStageAspectAndDensity()
    {
        var testAdmin = await (await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("TestAdmin"))).Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(testAdmin);

        var character = await (await _client.PostAsJsonAsync(
            "/api/characters",
            new CreateCharacterRequest(testAdmin!.Id, "CultivationAdminTest"))).Content.ReadFromJsonAsync<PlayerCharacter>();
        Assert.NotNull(character);
        Assert.Equal("Foundation", character!.Stage);
        Assert.Equal(AuraAspects.Pure, character.CoreAspect);

        using var req = new HttpRequestMessage(HttpMethod.Put, $"/api/admin/characters/{character.Id}/cultivation");
        req.Headers.Add("X-Account-Id", testAdmin.Id.ToString());
        req.Content = JsonContent.Create(new UpdateCultivationRequest("Copper", "Fire", 175f));

        var res = await _client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);

        var updated = await res.Content.ReadFromJsonAsync<PlayerCharacter>();
        Assert.NotNull(updated);
        Assert.Equal("Copper", updated!.Stage);
        Assert.Equal("Fire", updated.CoreAspect);
        Assert.Equal(175f, updated.CoreDensity);
    }

    [Fact]
    public async Task AdminAuraSpawnEndpoint_AllowsAdmin_RejectsNonAdmin_AndValidatesInput()
    {
        var testAdmin = await (await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("TestAdmin"))).Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(testAdmin);

        var regularPlayer = await (await _client.PostAsJsonAsync(
            "/api/auth/register",
            new CreateAccountRequest($"NonAdminAura_{Guid.NewGuid():N}"[..24]))).Content.ReadFromJsonAsync<Account>();
        Assert.NotNull(regularPlayer);

        // 1. Admin can spawn a valid Vital Aura field live.
        using (var okReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/aura/spawn"))
        {
            okReq.Headers.Add("X-Account-Id", testAdmin!.Id.ToString());
            okReq.Content = JsonContent.Create(new SpawnAuraFieldRequest(
                ZoneId: "StartingValley_Center",
                Aspect: "Fire",
                X: 25f,
                Y: -15f,
                Radius: 8f,
                AmountPerCell: 300f,
                Density: 2.0f));

            var okRes = await _client.SendAsync(okReq);
            Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);

            var spawned = await okRes.Content.ReadFromJsonAsync<AuraFieldSpawnResult>();
            Assert.NotNull(spawned);
            Assert.Equal("Fire", spawned!.Aspect);
            Assert.True(spawned.CellsInfused >= 4);
            Assert.Equal(2.0f, spawned.Density);
        }

        // 2. Pure and unknown aspects return 400 BadRequest (Pure does not exist as Vital Aura in the world).
        using (var pureReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/aura/spawn"))
        {
            pureReq.Headers.Add("X-Account-Id", testAdmin!.Id.ToString());
            pureReq.Content = JsonContent.Create(new SpawnAuraFieldRequest(
                ZoneId: "StartingValley_Center",
                Aspect: "Pure",
                X: 0f,
                Y: 0f,
                Radius: 8f,
                AmountPerCell: 200f,
                Density: 1.5f));

            var pureRes = await _client.SendAsync(pureReq);
            Assert.Equal(HttpStatusCode.BadRequest, pureRes.StatusCode);
        }

        // 3. Regular non-admin account gets 403 Forbidden.
        using (var forbiddenReq = new HttpRequestMessage(HttpMethod.Post, "/api/admin/aura/spawn"))
        {
            forbiddenReq.Headers.Add("X-Account-Id", regularPlayer!.Id.ToString());
            forbiddenReq.Content = JsonContent.Create(new SpawnAuraFieldRequest(
                ZoneId: "StartingValley_Center",
                Aspect: "Fire",
                X: 0f,
                Y: 0f,
                Radius: 8f,
                AmountPerCell: 200f,
                Density: 1.5f));

            var forbiddenRes = await _client.SendAsync(forbiddenReq);
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);
        }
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
