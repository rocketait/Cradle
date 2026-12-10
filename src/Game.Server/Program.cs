using Game.Core.Repositories;
using Game.Core.Simulation;
using Game.Persistence;
using Game.Server.Configuration;
using Game.Server.Contracts;
using Game.Server.Hubs;
using Game.Server.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var gameSettings = builder.Configuration
    .GetSection(GameSettings.SectionName)
    .Get<GameSettings>() ?? new GameSettings();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is missing.");

// Core simulation + persistence + SignalR registrations.
builder.Services.AddSingleton(gameSettings);
builder.Services.AddSingleton(new TickEngine(gameSettings.TickRatePerSecond));
builder.Services.AddGamePersistence(connectionString);
builder.Services.AddSignalR();

// Register GameLoop as a singleton hosted service so GameHub can also query latest DB connectivity.
builder.Services.AddSingleton<GameLoop>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<GameLoop>());

var app = builder.Build();

// Auto-apply pending EF Core migrations on startup (or EnsureCreated for non-relational test providers).
await using (var scope = app.Services.CreateAsyncScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<GameDbContext>>();
    await using var db = await dbFactory.CreateDbContextAsync();

    if (db.Database.IsRelational())
    {
        await db.Database.MigrateAsync();
    }
    else
    {
        await db.Database.EnsureCreatedAsync();
    }
}

// Graceful shutdown hook to flush any dirty in-memory character state before host exit.
app.Lifetime.ApplicationStopping.Register(() =>
{
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Shutdown");
    logger.LogInformation("Flushing dirty state to SQL before shutdown.");

    var playerRepository = app.Services.GetRequiredService<IPlayerRepository>();
    playerRepository.FlushAllAsync().GetAwaiter().GetResult();
});

// Serve the TypeScript-compiled Game.WebClient dashboard from wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles();

// Minimal REST API endpoints for Build 1 Lobby flows.
app.MapGet("/api/accounts", async (IAccountRepository accounts, CancellationToken ct) =>
{
    var list = await accounts.GetAllAsync(ct);
    return Results.Ok(list);
});

app.MapPost("/api/accounts", async (
    CreateAccountRequest request,
    IAccountRepository accounts,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.DisplayName))
    {
        return Results.BadRequest(new { error = "DisplayName is required." });
    }

    var created = await accounts.CreateAccountAsync(request.DisplayName, ct);
    return Results.Ok(created);
});

app.MapGet("/api/accounts/{accountId:guid}/characters", async (
    Guid accountId,
    IAccountRepository accounts,
    IPlayerRepository players,
    CancellationToken ct) =>
{
    var account = await accounts.GetByIdAsync(accountId, ct);
    if (account is null)
    {
        return Results.NotFound(new { error = "Account not found." });
    }

    var characters = await players.GetByAccountIdAsync(accountId, ct);
    return Results.Ok(characters);
});

app.MapPost("/api/characters", async (
    CreateCharacterRequest request,
    IAccountRepository accounts,
    IPlayerRepository players,
    GameSettings settings,
    CancellationToken ct) =>
{
    if (request.AccountId == Guid.Empty)
    {
        return Results.BadRequest(new { error = "AccountId is required." });
    }

    if (string.IsNullOrWhiteSpace(request.Name))
    {
        return Results.BadRequest(new { error = "Character Name is required." });
    }

    var account = await accounts.GetByIdAsync(request.AccountId, ct);
    if (account is null)
    {
        return Results.NotFound(new { error = "Account not found." });
    }

    var created = await players.CreateCharacterAsync(
        request.AccountId,
        request.Name,
        settings.StartingZoneId,
        ct);

    return Results.Ok(created);
});

app.MapDelete("/api/accounts/{accountId:guid}", async (
    Guid accountId,
    IAccountRepository accounts,
    TickEngine tickEngine,
    GameLoop gameLoop,
    IHubContext<GameHub> hubContext,
    CancellationToken ct) =>
{
    var deleted = await accounts.DeleteAccountAsync(accountId, ct);
    if (!deleted)
    {
        return Results.NotFound(new { error = "Account not found." });
    }

    var evicted = tickEngine.RemoveSessionsForAccount(accountId);
    if (evicted.Count > 0)
    {
        await hubContext.Clients.All.SendAsync(GameHub.ServerStatusEvent, gameLoop.BuildCurrentSnapshot(), ct);
    }

    return Results.NoContent();
});

app.MapDelete("/api/characters/{characterId:guid}", async (
    Guid characterId,
    IPlayerRepository players,
    TickEngine tickEngine,
    GameLoop gameLoop,
    IHubContext<GameHub> hubContext,
    CancellationToken ct) =>
{
    var deleted = await players.DeleteCharacterAsync(characterId, ct);
    if (!deleted)
    {
        return Results.NotFound(new { error = "Character not found." });
    }

    var evicted = tickEngine.RemoveSessionsForCharacter(characterId);
    if (evicted.Count > 0)
    {
        await hubContext.Clients.All.SendAsync(GameHub.ServerStatusEvent, gameLoop.BuildCurrentSnapshot(), ct);
    }

    return Results.NoContent();
});

app.MapHub<GameHub>("/gamehub");

app.Run();

// Exposed for WebApplicationFactory<Program> integration tests in Game.Tests.
public partial class Program;
