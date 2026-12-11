using Game.Core.Exceptions;
using Game.Core.Models;
using Game.Core.Repositories;
using Game.Core.Simulation;
using Game.Core.Spatial;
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

// Auto-apply pending EF Core migrations on startup when enabled (set Database:AutoMigrateOnStartup=false
// in production when deploying schema via Game.Database.dacpac / SqlPackage), and ensure an admin exists.
var autoMigrateOnStartup = app.Configuration.GetValue("Database:AutoMigrateOnStartup", true);

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<GameDbContext>>();
    await using var db = await dbFactory.CreateDbContextAsync();

    if (db.Database.IsRelational())
    {
        if (autoMigrateOnStartup)
        {
            await db.Database.MigrateAsync();
        }
    }
    else
    {
        await db.Database.EnsureCreatedAsync();
    }

    var accountRepository = scope.ServiceProvider.GetRequiredService<IAccountRepository>();
    var seededAdmin = await accountRepository.EnsureSeedAdminAsync("TestAdmin");
    if (seededAdmin is not null)
    {
        app.Logger.LogInformation(
            "Seeded default admin account '{DisplayName}' ({AccountId}).",
            seededAdmin.DisplayName,
            seededAdmin.Id);
    }

    // Load persisted TickRatePerSecond from ServerConfigs if present; otherwise seed from appsettings.json.
    var configRepository = scope.ServiceProvider.GetRequiredService<IServerConfigRepository>();
    var tickEngine = scope.ServiceProvider.GetRequiredService<TickEngine>();
    var savedTickRateRaw = await configRepository.GetValueAsync("TickRatePerSecond");
    if (int.TryParse(savedTickRateRaw, out var savedTickRate) &&
        savedTickRate >= TickEngine.MinTickRatePerSecond &&
        savedTickRate <= TickEngine.MaxTickRatePerSecond)
    {
        tickEngine.SetTickRate(savedTickRate);
    }
    else
    {
        await configRepository.SetValueAsync("TickRatePerSecond", tickEngine.TickRatePerSecond.ToString());
    }

    // Seed starter multi-elevation Sacred Valley structures if WorldTiles is empty, then load all tiles into TickEngine.
    var worldTileRepository = scope.ServiceProvider.GetRequiredService<IWorldTileRepository>();
    var seededTiles = await worldTileRepository.SeedZoneIfEmptyAsync(
        gameSettings.StartingZoneId,
        WorldMap.BuildStarterValleyTiles(gameSettings.StartingZoneId));
    var allWorldTiles = await worldTileRepository.GetAllAsync();
    tickEngine.LoadWorldTiles(allWorldTiles);
    var allTerrainVertices = await worldTileRepository.GetAllTerrainVerticesAsync();
    tickEngine.LoadTerrainVertices(allTerrainVertices);

    // Hydrate Vital Aura sources exclusively from SQL (dbo.AuraSources).
    // Seed initial starter valley sources ONCE on a brand-new DB; after that, SQL edits/deletions are 100% authoritative.
    var auraSourceRepository = scope.ServiceProvider.GetRequiredService<IAuraSourceRepository>();
    var seededAuraFlag = await configRepository.GetValueAsync("StarterAuraSourcesSeeded");
    var seededAuras = false;
    if (!string.Equals(seededAuraFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededAuras = await auraSourceRepository.SeedZoneIfEmptyAsync(
            gameSettings.StartingZoneId,
            VitalAuraField.BuildStarterValleySources(gameSettings.StartingZoneId));
        await configRepository.SetValueAsync("StarterAuraSourcesSeeded", "true");
    }
    var allAuraSources = await auraSourceRepository.GetAllAsync();
    tickEngine.LoadAuraSources(allAuraSources);

    app.Logger.LogInformation(
        "Loaded {TileCount} persistent 3D world tiles, {VertexCount} terrain vertices, and {AuraSourceCount} SQL aura sources into TickEngine (seeded tiles: {SeededTiles}, seeded auras: {SeededAuras}).",
        allWorldTiles.Count,
        allTerrainVertices.Count,
        allAuraSources.Count,
        seededTiles,
        seededAuras);
}

// Graceful shutdown hook to checkpoint active positions and flush dirty character state before host exit.
app.Lifetime.ApplicationStopping.Register(() =>
{
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Shutdown");
    logger.LogInformation("Flushing dirty state to SQL before shutdown.");

    var tickEngine = app.Services.GetRequiredService<TickEngine>();
    var playerRepository = app.Services.GetRequiredService<IPlayerRepository>();
    foreach (var moved in tickEngine.DrainDirtyCharacters())
    {
        playerRepository.MarkStateUpdated(moved);
    }

    playerRepository.FlushAllAsync().GetAwaiter().GetResult();
});

// Serve the TypeScript-compiled Game.WebClient pages (index.html for players, admin.html for admins).
// Send Cache-Control: no-cache so mobile browsers always revalidate JS/CSS after updates.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.CacheControl = "no-cache, must-revalidate";
    }
});

app.MapGet("/admin", (IWebHostEnvironment env) =>
{
    var adminPagePath = Path.Combine(env.WebRootPath, "admin.html");
    return File.Exists(adminPagePath)
        ? Results.File(adminPagePath, "text/html; charset=utf-8")
        : Results.NotFound("Admin UI has not been built yet.");
});

// -------------------------------------------------------------------------
// Player Auth & Character Endpoints (never expose other players' accounts)
// -------------------------------------------------------------------------

app.MapPost("/api/auth/login", async (
    LoginRequest request,
    IAccountRepository accounts,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.DisplayName))
    {
        return Results.BadRequest(new { error = "Account name is required." });
    }

    var account = await accounts.GetByDisplayNameAsync(request.DisplayName, ct);
    if (account is null)
    {
        return Results.NotFound(new { error = $"No account named \"{request.DisplayName.Trim()}\" was found." });
    }

    return Results.Ok(account);
});

app.MapPost("/api/auth/register", async (
    CreateAccountRequest request,
    IAccountRepository accounts,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.DisplayName))
    {
        return Results.BadRequest(new { error = "DisplayName is required." });
    }

    try
    {
        var created = await accounts.CreateAccountAsync(request.DisplayName, isAdmin: false, ct);
        return Results.Ok(created);
    }
    catch (DuplicateNameException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
});

app.MapGet("/api/auth/accounts/{accountId:guid}", async (
    Guid accountId,
    IAccountRepository accounts,
    CancellationToken ct) =>
{
    var account = await accounts.GetByIdAsync(accountId, ct);
    return account is null
        ? Results.NotFound(new { error = "Account not found." })
        : Results.Ok(account);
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

    try
    {
        var created = await players.CreateCharacterAsync(
            request.AccountId,
            request.Name,
            settings.StartingZoneId,
            ct);

        return Results.Ok(created);
    }
    catch (DuplicateNameException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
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

// -------------------------------------------------------------------------
// Admin Endpoints (gated by SQL Account.IsAdmin via X-Account-Id header;
// swap this single endpoint filter to RequireAuthorization when passwords/JWT land)
// -------------------------------------------------------------------------

const string AdminAccountItemKey = "VerifiedAdminAccount";

var adminGroup = app.MapGroup("/api/admin")
    .AddEndpointFilter(async (context, next) =>
    {
        var httpContext = context.HttpContext;
        if (!httpContext.Request.Headers.TryGetValue("X-Account-Id", out var rawAccountId) ||
            !Guid.TryParse(rawAccountId.ToString(), out var callerAccountId))
        {
            return Results.Json(
                new { error = "Admin sign-in required (missing X-Account-Id header)." },
                statusCode: StatusCodes.Status401Unauthorized);
        }

        var accounts = httpContext.RequestServices.GetRequiredService<IAccountRepository>();
        var caller = await accounts.GetByIdAsync(callerAccountId, httpContext.RequestAborted);
        if (caller is null || !caller.IsAdmin)
        {
            return Results.Json(
                new { error = "Forbidden: admin permissions are required." },
                statusCode: StatusCodes.Status403Forbidden);
        }

        httpContext.Items[AdminAccountItemKey] = caller;
        return await next(context);
    });

adminGroup.MapGet("/accounts", async (IAccountRepository accounts, CancellationToken ct) =>
{
    var list = await accounts.GetAllAsync(ct);
    return Results.Ok(list);
});

adminGroup.MapGet("/sessions", (TickEngine tickEngine) =>
{
    var sessions = tickEngine.GetActiveSessions();
    return Results.Ok(sessions);
});

adminGroup.MapGet("/settings", (TickEngine tickEngine, GameSettings settings) =>
{
    return Results.Ok(new ServerSettingsDto(tickEngine.TickRatePerSecond, settings.StartingZoneId));
});

adminGroup.MapPut("/settings/tick-rate", async (
    UpdateTickRateRequest request,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    GameSettings settings,
    GameLoop gameLoop,
    IHubContext<GameHub> hubContext,
    CancellationToken ct) =>
{
    if (request.TickRatePerSecond < TickEngine.MinTickRatePerSecond ||
        request.TickRatePerSecond > TickEngine.MaxTickRatePerSecond)
    {
        return Results.BadRequest(new
        {
            error = $"TickRatePerSecond must be between {TickEngine.MinTickRatePerSecond} and {TickEngine.MaxTickRatePerSecond}."
        });
    }

    tickEngine.SetTickRate(request.TickRatePerSecond);
    await configRepository.SetValueAsync("TickRatePerSecond", request.TickRatePerSecond.ToString(), ct);
    await hubContext.Clients.All.SendAsync(GameHub.ServerStatusEvent, gameLoop.BuildCurrentSnapshot(), ct);

    return Results.Ok(new ServerSettingsDto(tickEngine.TickRatePerSecond, settings.StartingZoneId));
});

adminGroup.MapGet("/accounts/{accountId:guid}/characters", async (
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

adminGroup.MapPost("/accounts", async (
    AdminCreateAccountRequest request,
    IAccountRepository accounts,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.DisplayName))
    {
        return Results.BadRequest(new { error = "DisplayName is required." });
    }

    try
    {
        var created = await accounts.CreateAccountAsync(request.DisplayName, request.IsAdmin, ct);
        return Results.Ok(created);
    }
    catch (DuplicateNameException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
});

adminGroup.MapPut("/accounts/{accountId:guid}/admin", async (
    Guid accountId,
    SetAdminStatusRequest request,
    HttpContext httpContext,
    IAccountRepository accounts,
    CancellationToken ct) =>
{
    var caller = (Account)httpContext.Items[AdminAccountItemKey]!;
    if (caller.Id == accountId && !request.IsAdmin)
    {
        return Results.BadRequest(new { error = "You cannot revoke your own admin permissions." });
    }

    var updated = await accounts.SetAdminStatusAsync(accountId, request.IsAdmin, ct);
    return updated is null
        ? Results.NotFound(new { error = "Account not found." })
        : Results.Ok(updated);
});

adminGroup.MapDelete("/accounts/{accountId:guid}", async (
    Guid accountId,
    HttpContext httpContext,
    IAccountRepository accounts,
    TickEngine tickEngine,
    GameLoop gameLoop,
    IHubContext<GameHub> hubContext,
    CancellationToken ct) =>
{
    var caller = (Account)httpContext.Items[AdminAccountItemKey]!;
    if (caller.Id == accountId)
    {
        return Results.BadRequest(new { error = "You cannot delete the admin account you are currently signed in with." });
    }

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

adminGroup.MapDelete("/characters/{characterId:guid}", async (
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

adminGroup.MapPut("/characters/{characterId:guid}/cultivation", async (
    Guid characterId,
    UpdateCultivationRequest request,
    IPlayerRepository players,
    IAccountRepository accounts,
    TickEngine tickEngine,
    CancellationToken ct) =>
{
    var character = await players.GetByIdAsync(characterId, ct);
    if (character is null)
    {
        return Results.NotFound(new { error = "Character not found." });
    }

    if (!string.IsNullOrWhiteSpace(request.Stage))
    {
        var normalizedStage = request.Stage.Trim();
        if (!normalizedStage.Equals("Foundation", StringComparison.OrdinalIgnoreCase) &&
            !normalizedStage.Equals("Copper", StringComparison.OrdinalIgnoreCase))
        {
            return Results.BadRequest(new { error = "Supported stages for Build 3 are Foundation and Copper." });
        }

        character.Stage = normalizedStage.Equals("Copper", StringComparison.OrdinalIgnoreCase)
            ? "Copper"
            : "Foundation";
    }

    var activeCore = character.EnsureActiveCore();

    if (!string.IsNullOrWhiteSpace(request.CoreAspect))
    {
        if (!AuraAspects.IsValid(request.CoreAspect))
        {
            return Results.BadRequest(new { error = $"Unknown CoreAspect '{request.CoreAspect}'." });
        }

        activeCore.AspectCompositionJson = CoreAspectMix.SingleAspectJson(request.CoreAspect);
        character.AttunementAspect = null;
        character.AttunementProgress = 0f;
    }

    if (request.CoreDensity.HasValue)
    {
        activeCore.CoreDensity = CoreDensityScale.AlignToStage(character.Stage, request.CoreDensity.Value);
    }
    else if (!string.IsNullOrWhiteSpace(request.Stage))
    {
        activeCore.CoreDensity = CoreDensityScale.AlignToStage(character.Stage, activeCore.CoreDensity);
    }

    character.SyncMirrorsFromActiveCore();
    character.LastSeenAt = DateTime.UtcNow;
    players.MarkStateUpdated(character);
    await players.FlushCharacterAsync(character.Id, ct);
    await accounts.UpdateHighestStageIfHigherAsync(character.AccountId, character.Stage, ct);

    // Apply immediately to live simulation if this character is currently in-world.
    tickEngine.ApplyAdminCultivationUpdate(
        character.Id,
        character.Stage,
        character.CoreAspect,
        character.CoreDensity);

    return Results.Ok(character);
});

adminGroup.MapGet("/aura/sources", async (
    IAuraSourceRepository auraSources,
    CancellationToken ct) =>
{
    var list = await auraSources.GetAllAsync(ct);
    return Results.Ok(list);
});

adminGroup.MapDelete("/aura/sources/{sourceId:guid}", async (
    Guid sourceId,
    IAuraSourceRepository auraSources,
    TickEngine tickEngine,
    CancellationToken ct) =>
{
    var deletedSql = await auraSources.DeleteAsync(sourceId, ct);
    var removedLive = tickEngine.RemoveAuraSource(sourceId);
    if (!deletedSql && !removedLive)
    {
        return Results.NotFound(new { error = "Aura source not found." });
    }

    return Results.Ok(new { deleted = true, sourceId });
});

adminGroup.MapPost("/aura/spawn", async (
    SpawnAuraFieldRequest request,
    IAuraSourceRepository auraSources,
    TickEngine tickEngine,
    GameSettings settings,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Aspect) || !AuraAspects.IsValidWorldAura(request.Aspect))
    {
        return Results.BadRequest(new
        {
            error = $"Invalid world Vital Aura aspect '{request.Aspect}'. Pure Madra does not exist as Vital Aura; supported: {string.Join(", ", AuraAspects.WorldAuraAspects)}."
        });
    }

    if (request.Radius < 2f || request.Radius > 32f)
    {
        return Results.BadRequest(new { error = "Radius must be between 2 and 32 units." });
    }

    if (request.AmountPerCell < 5f || request.AmountPerCell > 5000f)
    {
        return Results.BadRequest(new { error = "AmountPerCell must be between 5 and 5000." });
    }

    if (request.Density < 0.2f || request.Density > 5.0f)
    {
        return Results.BadRequest(new { error = "Density must be between 0.2 and 5.0." });
    }

    if (!string.IsNullOrWhiteSpace(request.SecondaryAspect))
    {
        if (!AuraAspects.IsValidWorldAura(request.SecondaryAspect))
        {
            return Results.BadRequest(new { error = $"Invalid world SecondaryAspect '{request.SecondaryAspect}'. Pure cannot exist as Vital Aura." });
        }

        if (AuraAspects.AreOpposites(request.Aspect, request.SecondaryAspect))
        {
            return Results.BadRequest(new { error = $"{request.Aspect} and {request.SecondaryAspect} are opposite aspects and cannot mix." });
        }
    }

    var zoneId = string.IsNullOrWhiteSpace(request.ZoneId)
        ? settings.StartingZoneId
        : request.ZoneId.Trim();

    Guid? savedSourceId = null;
    string? savedName = null;

    if (request.PersistToSql)
    {
        var normalizedAspect = AuraAspects.Normalize(request.Aspect);
        var defaultName = string.IsNullOrWhiteSpace(request.Name)
            ? $"{normalizedAspect} Source ({request.X:0.#}, {request.Y:0.#}, Z:{request.Z:0.#})"
            : request.Name.Trim();

        var source = new WorldAuraSource
        {
            Id = Guid.NewGuid(),
            ZoneId = zoneId,
            Name = defaultName.Length > 80 ? defaultName[..80] : defaultName,
            SourceKind = string.IsNullOrWhiteSpace(request.SourceKind) ? "AdminField" : request.SourceKind.Trim(),
            X = request.X,
            Y = request.Y,
            Z = request.Z,
            Aspect = normalizedAspect,
            SecondaryAspect = string.IsNullOrWhiteSpace(request.SecondaryAspect) ? null : AuraAspects.Normalize(request.SecondaryAspect),
            SecondaryRatio = string.IsNullOrWhiteSpace(request.SecondaryAspect) ? 0f : Math.Clamp(request.SecondaryRatio, 0.15f, 0.50f),
            PeakDensity = request.Density,
            PeakAmount = request.AmountPerCell,
            Radius = request.Radius,
            RegenPerSecond = Math.Clamp(request.RegenPerSecond, 0f, 250f),
            IsActive = true
        };

        var persisted = await auraSources.UpsertAsync(source, ct);
        tickEngine.UpsertAuraSource(persisted);
        savedSourceId = persisted.Id;
        savedName = persisted.Name;
    }

    var result = tickEngine.SpawnAdminAuraField(
        zoneId,
        request.X,
        request.Y,
        request.Aspect,
        request.Radius,
        request.AmountPerCell,
        request.Density,
        request.SecondaryAspect,
        request.SecondaryRatio,
        request.Z);

    return Results.Ok(result with { SourceId = savedSourceId, Name = savedName });
});

app.MapHub<GameHub>("/gamehub");

app.Run();

// Exposed for WebApplicationFactory<Program> integration tests in Game.Tests.
public partial class Program;
