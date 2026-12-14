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
builder.Services.AddSingleton<ClientNetLogStore>();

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

    // Load persisted TickRatePerSecond and GameTuningOptions from SQL ServerConfigs.
    var configRepository = scope.ServiceProvider.GetRequiredService<IServerConfigRepository>();
    var tickEngine = scope.ServiceProvider.GetRequiredService<TickEngine>();
    var allConfigs = await configRepository.GetAllAsync();
    if (allConfigs.TryGetValue("TickRatePerSecond", out var savedTickRateRaw) &&
        int.TryParse(savedTickRateRaw, out var savedTickRate) &&
        savedTickRate >= TickEngine.MinTickRatePerSecond &&
        savedTickRate <= TickEngine.MaxTickRatePerSecond)
    {
        tickEngine.SetTickRate(savedTickRate);
    }
    else
    {
        await configRepository.SetValueAsync("TickRatePerSecond", tickEngine.TickRatePerSecond.ToString());
    }

    // Seed factory Tuning Presets (Balanced, Cradle Steep Tiers, Fast Testing) ONCE if not already in SQL,
    // so any custom edits made to them are always preserved across restarts.
    var seedConfigEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var factoryPreset in TuningPresetStore.BuildFactoryPresets())
    {
        var nameKey = TuningPresetStore.GetPrefixForPreset(factoryPreset.Id) + "Name";
        if (!allConfigs.ContainsKey(nameKey))
        {
            foreach (var (k, v) in TuningPresetStore.ToConfigEntries(factoryPreset))
            {
                seedConfigEntries[k] = v;
            }
        }
    }

    if (!allConfigs.ContainsKey(TuningPresetStore.ActivePresetConfigKey))
    {
        seedConfigEntries[TuningPresetStore.ActivePresetConfigKey] = TuningPresetStore.DefaultPresetId;
    }

    // Seed any missing active Tuning:* defaults into SQL ServerConfigs so every tunable value lives in SQL.
    var loadedTuning = GameTuningOptions.FromConfigDictionary(allConfigs);
    foreach (var (k, v) in loadedTuning.ToConfigDictionary())
    {
        if (!allConfigs.ContainsKey(k))
        {
            seedConfigEntries[k] = v;
        }
    }

    if (seedConfigEntries.Count > 0)
    {
        await configRepository.SetValuesAsync(seedConfigEntries);
    }

    // Seed starter multi-elevation Sacred Valley structures if WorldTiles is empty, then load all tiles into TickEngine.
    var worldTileRepository = scope.ServiceProvider.GetRequiredService<IWorldTileRepository>();
    var seededTiles = await worldTileRepository.SeedZoneIfEmptyAsync(
        gameSettings.StartingZoneId,
        WorldMap.BuildStarterValleyTiles(gameSettings.StartingZoneId));
    var seededFactionZoneTiles = 0;
    foreach (var zone in SacredValleyZoneCatalog.SeedableZones)
    {
        var flagKey = $"StarterTilesSeeded:{zone.ZoneId}";
        var flag = await configRepository.GetValueAsync(flagKey);
        if (string.Equals(flag, "true", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        var added = await worldTileRepository.SeedZoneIfEmptyAsync(
            zone.ZoneId,
            SacredValleyZoneCatalog.BuildZoneTiles(zone.ZoneId));
        if (added)
        {
            seededFactionZoneTiles++;
        }

        await configRepository.SetValueAsync(flagKey, "true");
    }

    var resourceNodesFlag = await configRepository.GetValueAsync("StarterResourceNodesSeeded");
    var seededResourceNodes = 0;
    if (!string.Equals(resourceNodesFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededResourceNodes = await worldTileRepository.SeedMissingTilesAsync(
            gameSettings.StartingZoneId,
            WorldMap.BuildStarterResourceNodes(gameSettings.StartingZoneId));
        await configRepository.SetValueAsync("StarterResourceNodesSeeded", "true");
    }

    // Existing valleys that already seeded trees/bushes still get herb/flower/vine/thornvine once.
    var extraFloraFlag = await configRepository.GetValueAsync("StarterExtraFloraSeeded");
    var seededExtraFlora = 0;
    if (!string.Equals(extraFloraFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededExtraFlora = await worldTileRepository.SeedMissingTilesAsync(
            gameSettings.StartingZoneId,
            FloraCatalog.BuildStarterExtraFlora(gameSettings.StartingZoneId));
        await configRepository.SetValueAsync("StarterExtraFloraSeeded", "true");
    }

    // Grain patches + aura / sacred aura trees (Cradle lore flora).
    var sacredFloraFlag = await configRepository.GetValueAsync("StarterSacredFloraSeeded");
    var seededSacredFlora = 0;
    if (!string.Equals(sacredFloraFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededSacredFlora = await worldTileRepository.SeedMissingTilesAsync(
            gameSettings.StartingZoneId,
            SacredFloraCatalog.BuildStarterSacredFlora(gameSettings.StartingZoneId));
        await configRepository.SetValueAsync("StarterSacredFloraSeeded", "true");
    }

    // Hitch posts near farm / grove clusters (idempotent missing-tile seed).
    var hitchFlag = await configRepository.GetValueAsync("StarterHitchPostsSeeded");
    var seededHitchPosts = 0;
    if (!string.Equals(hitchFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededHitchPosts = await worldTileRepository.SeedMissingTilesAsync(
            gameSettings.StartingZoneId,
            DomesticAnimalCatalog.BuildStarterHitchPosts(gameSettings.StartingZoneId));
        await configRepository.SetValueAsync("StarterHitchPostsSeeded", "true");
    }

    // One-shot Wei village redesign reseeds (latest flag wins for live Mars DBs).
    var weiVillageFlag = await configRepository.GetValueAsync("WeiVillageV5Seeded");
    if (!string.Equals(weiVillageFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        await worldTileRepository.DeleteByZoneAsync(SacredValleyZoneCatalog.Ids.Wei);
        await worldTileRepository.SeedMissingTilesAsync(
            SacredValleyZoneCatalog.Ids.Wei,
            SacredValleyZoneCatalog.BuildWeiVillage());
        await configRepository.SetValueAsync("WeiVillageV5Seeded", "true");
        await configRepository.SetValueAsync("WeiVillageV4Seeded", "true");
        await configRepository.SetValueAsync("WeiVillageV3Seeded", "true");
        await configRepository.SetValueAsync("WeiVillageV2Seeded", "true");
        await configRepository.SetValueAsync("WeiHeartLandmarksSeeded", "true");
        await configRepository.SetValueAsync($"StarterTilesSeeded:{SacredValleyZoneCatalog.Ids.Wei}", "true");
    }

    // One-shot Kazan flat terrace + undercroft mine (does not touch Wei/Li tiles).
    // V3: contiguous Z=0 pads under surface buildings; deep gallery/forge/Heartstone at Z=-1
    // with StairsEast at the adit (stops large chambers sitting on slope cuts).
    var kazanVillageFlag = await configRepository.GetValueAsync("KazanVillageV3Seeded");
    if (!string.Equals(kazanVillageFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        await worldTileRepository.DeleteByZoneAsync(SacredValleyZoneCatalog.Ids.Kazan);
        await worldTileRepository.SeedMissingTilesAsync(
            SacredValleyZoneCatalog.Ids.Kazan,
            SacredValleyZoneCatalog.BuildKazanVillage());
        await worldTileRepository.UpsertTerrainVerticesAsync(
            SacredValleyZoneCatalog.BuildKazanVillagePads());

        // Zone delete wipes path-network roads/signs; re-attach Kazan corridors even when
        // SacredValleyPathNetworkV1Seeded is already true on live DBs.
        if (SacredValleyPathNetworkCatalog.BuildAllTilesByZone()
            .TryGetValue(SacredValleyZoneCatalog.Ids.Kazan, out var kazanPathTiles))
        {
            await worldTileRepository.SeedMissingTilesAsync(
                SacredValleyZoneCatalog.Ids.Kazan,
                kazanPathTiles);
        }

        await configRepository.SetValueAsync("KazanVillageV3Seeded", "true");
        await configRepository.SetValueAsync("KazanVillageV2Seeded", "true");
        await configRepository.SetValueAsync("KazanVillageV1Seeded", "true");
        await configRepository.SetValueAsync($"StarterTilesSeeded:{SacredValleyZoneCatalog.Ids.Kazan}", "true");
    }

    // One-shot Li walled village + flattened building pads (does not touch Wei/Kazan tiles).
    // V2: open south-gate tunnel + wall tile Z matched to perimeter pads (fixes invisible collision).
    var liVillageFlag = await configRepository.GetValueAsync("LiVillageV2Seeded");
    if (!string.Equals(liVillageFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        await worldTileRepository.DeleteByZoneAsync(SacredValleyZoneCatalog.Ids.Li);
        await worldTileRepository.SeedMissingTilesAsync(
            SacredValleyZoneCatalog.Ids.Li,
            SacredValleyZoneCatalog.BuildLiVillage());
        await worldTileRepository.UpsertTerrainVerticesAsync(
            SacredValleyZoneCatalog.BuildLiVillagePads());

        // Zone delete wipes path-network roads/signs; re-attach Li corridors even when
        // SacredValleyPathNetworkV1Seeded is already true on live DBs.
        if (SacredValleyPathNetworkCatalog.BuildAllTilesByZone()
            .TryGetValue(SacredValleyZoneCatalog.Ids.Li, out var liPathTiles))
        {
            await worldTileRepository.SeedMissingTilesAsync(
                SacredValleyZoneCatalog.Ids.Li,
                liPathTiles);
        }

        await configRepository.SetValueAsync("LiVillageV2Seeded", "true");
        await configRepository.SetValueAsync("LiVillageV1Seeded", "true");
        await configRepository.SetValueAsync($"StarterTilesSeeded:{SacredValleyZoneCatalog.Ids.Li}", "true");
    }

    // Sacred Valley path network (roads, signs, roadside flora, continuous corridor handoffs).
    // V2 lengthens corridors to ~5 chunks and enables walkable Wei↔Floor↔Li/Kazan tips.
    // V3 adds curved reconnect trails through complex zone polygons (NE/NW lobes, border shoulders).
    // Clears natural props only on corridor XY so Wei forest stays net-conscious (no full Wei reseed).
    var pathNetworkFlag = await configRepository.GetValueAsync(SacredValleyPathNetworkCatalog.SeedFlag);
    var pathNetworkV2Flag = await configRepository.GetValueAsync(SacredValleyPathNetworkCatalog.ContinuousSeedFlag);
    var pathNetworkV3Flag = await configRepository.GetValueAsync(SacredValleyPathNetworkCatalog.ComplexShapesSeedFlag);
    var seededPathNetworkTiles = 0;
    var needsPathNetworkSeed =
        !string.Equals(pathNetworkFlag, "true", StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(pathNetworkV2Flag, "true", StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(pathNetworkV3Flag, "true", StringComparison.OrdinalIgnoreCase);
    if (needsPathNetworkSeed)
    {
        var pathByZone = SacredValleyPathNetworkCatalog.BuildAllTilesByZone();
        var clearCells = SacredValleyPathNetworkCatalog.CorridorClearCells()
            .GroupBy(c => c.ZoneId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(c => (c.X, c.Y)).ToHashSet(), StringComparer.OrdinalIgnoreCase);

        foreach (var (zoneId, tiles) in pathByZone)
        {
            if (clearCells.TryGetValue(zoneId, out var corridorXy))
            {
                var existing = await worldTileRepository.GetByZoneAsync(zoneId);
                foreach (var tile in existing)
                {
                    if (!corridorXy.Contains((tile.TileX, tile.TileY)))
                    {
                        continue;
                    }

                    if (!WorldTileTypes.IsNaturalProp(tile.TileType))
                    {
                        continue;
                    }

                    await worldTileRepository.DeleteAsync(tile.ZoneId, tile.TileX, tile.TileY, tile.Z);
                }
            }

            seededPathNetworkTiles += await worldTileRepository.SeedMissingTilesAsync(zoneId, tiles);
        }

        await configRepository.SetValueAsync(SacredValleyPathNetworkCatalog.SeedFlag, "true");
        await configRepository.SetValueAsync(SacredValleyPathNetworkCatalog.ContinuousSeedFlag, "true");
        await configRepository.SetValueAsync(SacredValleyPathNetworkCatalog.ComplexShapesSeedFlag, "true");
    }

    // Mountain rings = real impassable borders (steep sculpt), with pass notches at EdgeLinks.
    var mountainRingFlag = await configRepository.GetValueAsync(SacredValleyMountainRingCatalog.SeedFlag);
    if (!string.Equals(mountainRingFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        await worldTileRepository.UpsertTerrainVerticesAsync(
            SacredValleyMountainRingCatalog.BuildAllMountainRingVertices());
        await configRepository.SetValueAsync(SacredValleyMountainRingCatalog.SeedFlag, "true");
    }

    var allWorldTiles = await worldTileRepository.GetAllAsync();
    tickEngine.LoadWorldTiles(allWorldTiles);
    var allTerrainVertices = await worldTileRepository.GetAllTerrainVerticesAsync();
    tickEngine.LoadTerrainVertices(allTerrainVertices);

    // Apply SQL-backed live tuning after tiles load so WallHealthMultiplier & GroundHealth sync cleanly.
    tickEngine.UpdateTuning(loadedTuning);

    // Seed missing per-skill overrides and hydrate live skill tuning.
    allConfigs = await configRepository.GetAllAsync();
    var skillTuneSeed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var (k, v) in SkillTuningStore.ToConfigDictionary(SkillTuningStore.BuildDefaults()))
    {
        if (!allConfigs.ContainsKey(k) && k.EndsWith(":XpGainMultiplier", StringComparison.OrdinalIgnoreCase))
        {
            skillTuneSeed[k] = v;
        }
    }

    if (skillTuneSeed.Count > 0)
    {
        await configRepository.SetValuesAsync(skillTuneSeed);
        allConfigs = await configRepository.GetAllAsync();
    }

    tickEngine.LoadSkillTuningFromConfigs(allConfigs);
    tickEngine.LoadChunkWorldEditsFromConfigs(allConfigs);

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

    var seededFactionAuraZones = 0;
    foreach (var zone in SacredValleyZoneCatalog.SeedableZones)
    {
        var flagKey = $"StarterAuraSourcesSeeded:{zone.ZoneId}";
        var flag = await configRepository.GetValueAsync(flagKey);
        if (string.Equals(flag, "true", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        var added = await auraSourceRepository.SeedZoneIfEmptyAsync(
            zone.ZoneId,
            SacredValleyZoneCatalog.BuildZoneAuraSources(zone.ZoneId));
        if (added)
        {
            seededFactionAuraZones++;
        }

        await configRepository.SetValueAsync(flagKey, "true");
    }

    var allAuraSources = await auraSourceRepository.GetAllAsync();
    tickEngine.LoadAuraSources(allAuraSources);

    // Hydrate SQL item catalog (dbo.ItemDefinitions) and persistent world storage containers (Chest, Cart, PackAnimal).
    var inventoryRepository = scope.ServiceProvider.GetRequiredService<IInventoryRepository>();
    await inventoryRepository.SeedItemDefinitionsIfEmptyAsync(InventoryRules.BuildStarterItemDefinitions());
    var allItemDefs = await inventoryRepository.GetAllItemDefinitionsAsync();
    tickEngine.LoadItemCatalog(allItemDefs);

    var seededContainersFlag = await configRepository.GetValueAsync("StarterWorldContainersSeeded");
    var seededContainers = false;
    if (!string.Equals(seededContainersFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededContainers = await inventoryRepository.SeedWorldContainersIfEmptyAsync(
            gameSettings.StartingZoneId,
            InventoryRules.BuildStarterWorldContainers(gameSettings.StartingZoneId));
        await configRepository.SetValueAsync("StarterWorldContainersSeeded", "true");
    }

    // Players craft and place their own Workbench / Sawmill / Forge kits — do not gift free valley stations.
    // Keep BuildStarterCraftStations for tests; mark the seed flag so older startup paths stay idempotent.
    var craftStationsFlag = await configRepository.GetValueAsync("StarterCraftStationsSeeded");
    var seededCraftStations = 0;
    if (!string.Equals(craftStationsFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        await configRepository.SetValueAsync("StarterCraftStationsSeeded", "true");
    }

    var craftMatsFlag = await configRepository.GetValueAsync("StarterCraftPlaytestMatsSeeded");
    var seededCraftMats = 0;
    if (!string.Equals(craftMatsFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededCraftMats = await inventoryRepository.SeedCraftPlaytestMatsIfNeededAsync(
            gameSettings.StartingZoneId);
        await configRepository.SetValueAsync("StarterCraftPlaytestMatsSeeded", "true");
    }

    var domesticFlag = await configRepository.GetValueAsync("StarterDomesticAnimalsSeeded");
    var seededDomesticAnimals = 0;
    if (!string.Equals(domesticFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededDomesticAnimals = await inventoryRepository.SeedMissingDomesticAnimalsAsync(
            gameSettings.StartingZoneId,
            DomesticAnimalCatalog.BuildStarterDomesticAnimals(gameSettings.StartingZoneId));
        await configRepository.SetValueAsync("StarterDomesticAnimalsSeeded", "true");
    }

    // Family hospitality food/water in Wei / Li / Kazan cottages (idempotent by stable container id).
    var hospitalityFlag = await configRepository.GetValueAsync("ClanHospitalityChestsSeeded");
    var seededHospitalityChests = 0;
    if (!string.Equals(hospitalityFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        seededHospitalityChests = await inventoryRepository.SeedMissingWorldContainersByIdAsync(
            SacredValleyNpcCatalog.BuildHospitalityChests());
        await configRepository.SetValueAsync("ClanHospitalityChestsSeeded", "true");
    }

    // Kazan Mountain's Heart Primer stash (idempotent; pairs with KazanVillageV1Seeded tiles/pads).
    var kazanPrimerFlag = await configRepository.GetValueAsync("KazanMountainPrimerSeeded");
    if (!string.Equals(kazanPrimerFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        await inventoryRepository.SeedMissingWorldContainersByIdAsync(
            SacredValleyNpcCatalog.BuildKazanPrimerStash());
        await configRepository.SetValueAsync("KazanMountainPrimerSeeded", "true");
    }

    // Li Serpent Tree Primer stash (idempotent; pairs with LiVillageV1Seeded tiles/pads).
    var liPrimerFlag = await configRepository.GetValueAsync("LiSerpentPrimerSeeded");
    if (!string.Equals(liPrimerFlag, "true", StringComparison.OrdinalIgnoreCase))
    {
        await inventoryRepository.SeedMissingWorldContainersByIdAsync(
            SacredValleyNpcCatalog.BuildLiPrimerStash());
        await configRepository.SetValueAsync("LiSerpentPrimerSeeded", "true");
    }

    var allWorldContainers = await inventoryRepository.GetWorldContainersAsync();
    tickEngine.LoadWorldContainers(allWorldContainers);

    app.Logger.LogInformation(
        "Loaded {TileCount} persistent 3D world tiles, {VertexCount} terrain vertices, {AuraSourceCount} SQL aura sources, {ItemCount} item defs, and {ContainerCount} world containers into TickEngine (seeded tiles: {SeededTiles}, seeded faction zones: {SeededFactionZones}, seeded resource nodes: {SeededResourceNodes}, seeded extra flora: {SeededExtraFlora}, seeded sacred flora: {SeededSacredFlora}, seeded hitch posts: {SeededHitchPosts}, seeded path network tiles: {SeededPathNetworkTiles}, seeded auras: {SeededAuras}, seeded faction auras: {SeededFactionAuras}, seeded containers: {SeededContainers}, seeded craft stations: {SeededCraftStations}, seeded craft mats: {SeededCraftMats}, seeded livestock: {SeededDomesticAnimals}, seeded hospitality chests: {SeededHospitalityChests}).",
        allWorldTiles.Count,
        allTerrainVertices.Count,
        allAuraSources.Count,
        allItemDefs.Count,
        allWorldContainers.Count,
        seededTiles,
        seededFactionZoneTiles,
        seededResourceNodes,
        seededExtraFlora,
        seededSacredFlora,
        seededHitchPosts,
        seededPathNetworkTiles,
        seededAuras,
        seededFactionAuraZones,
        seededContainers,
        seededCraftStations,
        seededCraftMats,
        seededDomesticAnimals,
        seededHospitalityChests);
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

app.MapGet("/admin/players", (IWebHostEnvironment env) =>
{
    var playersPagePath = Path.Combine(env.WebRootPath, "admin-players.html");
    return File.Exists(playersPagePath)
        ? Results.File(playersPagePath, "text/html; charset=utf-8")
        : Results.NotFound("Admin Players UI has not been built yet.");
});

app.MapGet("/admin/npcs", (IWebHostEnvironment env) =>
{
    var npcsPagePath = Path.Combine(env.WebRootPath, "admin-npcs.html");
    return File.Exists(npcsPagePath)
        ? Results.File(npcsPagePath, "text/html; charset=utf-8")
        : Results.NotFound("Admin NPCs UI has not been built yet.");
});

app.MapGet("/admin/map", (IWebHostEnvironment env) =>
{
    var mapPagePath = Path.Combine(env.WebRootPath, "admin-map.html");
    return File.Exists(mapPagePath)
        ? Results.File(mapPagePath, "text/html; charset=utf-8")
        : Results.NotFound("Admin Valley Map UI has not been built yet.");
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

app.MapGet("/api/affiliations", () =>
{
    static AffiliationDto ToDto(AffiliationDefinition def) => new(
        def.Id,
        def.Name,
        def.Kind.ToString(),
        def.PathName,
        def.Summary,
        def.PathGoalWeights,
        def.SignatureTechniqueIds,
        def.PrimaryColor,
        def.SecondaryColor);

    return Results.Ok(new
    {
        clans = AffiliationCatalog.Clans.Select(ToDto).ToArray(),
        schools = AffiliationCatalog.Schools.Select(ToDto).ToArray()
    });
});

app.MapGet("/api/zones/sacred-valley", () =>
{
    var zones = SacredValleyZoneCatalog.All.Select(z => new SacredValleyZoneDto(
        z.ZoneId,
        z.DisplayName,
        z.Kind.ToString(),
        z.Summary,
        z.AffiliationId,
        z.PrimaryAuraAspects,
        z.ConnectedZoneIds)).ToArray();
    return Results.Ok(zones);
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

    // Player create: Wei/Li/Kazan only (blank → Wei-weighted roll). Schools are mid-game joins.
    if (!string.IsNullOrWhiteSpace(request.SchoolId))
    {
        return Results.BadRequest(new { error = "Schools are joined in-world — pick Wei, Li, or Kazan at create." });
    }

    if (AffiliationCatalog.ResolveStartingClanId(request.ClanId) is null &&
        !string.IsNullOrWhiteSpace(request.ClanId) &&
        !string.Equals(request.ClanId.Trim(), AffiliationCatalog.Ids.Clanless, StringComparison.OrdinalIgnoreCase))
    {
        return Results.BadRequest(new { error = $"Starting clan must be wei, li, or kazan (got '{request.ClanId}')." });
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
            request.ClanId,
            schoolId: null,
            ct);

        return Results.Ok(created);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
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

adminGroup.MapGet("/chunk-world", (TickEngine tickEngine) =>
{
    return Results.Ok(BuildChunkWorldMapDto(tickEngine));
});

adminGroup.MapPut("/chunk-world/placements/{zoneId}", async (
    string zoneId,
    ChunkWorldNudgePlacementRequest request,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    var shift = request.ShiftLinkedEdges ?? true;
    bool ok;
    string message;
    if (request.OriginGX is float ox && request.OriginGY is float oy)
    {
        ok = tickEngine.TrySetZoneOrigin(zoneId, ox, oy, shift, out message);
    }
    else if (request.DeltaGX is float dx || request.DeltaGY is float dy)
    {
        ok = tickEngine.TryNudgeZoneOrigin(
            zoneId,
            request.DeltaGX ?? 0f,
            request.DeltaGY ?? 0f,
            shift,
            out message);
    }
    else
    {
        return Results.BadRequest(new { error = "Provide originGX/originGY or deltaGX/deltaGY." });
    }

    if (!ok)
    {
        return Results.BadRequest(new { error = message });
    }

    await PersistChunkWorldEditsAsync(tickEngine, configRepository, ct);
    return Results.Ok(new { message, map = BuildChunkWorldMapDto(tickEngine) });
});

adminGroup.MapPut("/chunk-world/edges/{label}", async (
    string label,
    ChunkWorldUpdateEdgeRequest request,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    bool ok;
    string message;
    if (request.DeltaGX is float || request.DeltaGY is float)
    {
        ok = tickEngine.TryNudgeEdge(label, request.DeltaGX ?? 0f, request.DeltaGY ?? 0f, out message);
        if (ok && request.IsWalkable is bool walkAfterNudge)
        {
            ok = tickEngine.TrySetEdgeWalkable(label, walkAfterNudge, out message);
        }
    }
    else if (request.MinGX is float || request.MaxGX is float ||
             request.MinGY is float || request.MaxGY is float ||
             request.IsWalkable is not null)
    {
        if (!tickEngine.ChunkWorld.TryGetEdge(label, out var current))
        {
            return Results.BadRequest(new { error = $"Unknown edge '{label}'." });
        }

        ok = tickEngine.TryUpdateEdge(
            label,
            request.MinGX ?? current.MinGX,
            request.MaxGX ?? current.MaxGX,
            request.MinGY ?? current.MinGY,
            request.MaxGY ?? current.MaxGY,
            request.IsWalkable,
            out message);
    }
    else
    {
        return Results.BadRequest(new
        {
            error = "Provide deltaGX/deltaGY, absolute bounds, and/or isWalkable."
        });
    }

    if (!ok)
    {
        return Results.BadRequest(new { error = message });
    }

    await PersistChunkWorldEditsAsync(tickEngine, configRepository, ct);
    return Results.Ok(new { message, map = BuildChunkWorldMapDto(tickEngine) });
});

adminGroup.MapPost("/chunk-world/edges/{label}/walkable", async (
    string label,
    ChunkWorldWalkableRequest request,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    if (!tickEngine.TrySetEdgeWalkable(label, request.IsWalkable, out var message))
    {
        return Results.BadRequest(new { error = message });
    }

    await PersistChunkWorldEditsAsync(tickEngine, configRepository, ct);
    return Results.Ok(new { message, map = BuildChunkWorldMapDto(tickEngine) });
});

adminGroup.MapGet("/chunk-world/bake-preview", (string? edgeLabel, TickEngine tickEngine) =>
{
    var samples = tickEngine.PreviewEdgeHeightDeltas(edgeLabel);
    var maxDelta = samples.Count == 0 ? 0f : samples.Max(s => s.DeltaH);
    return Results.Ok(new
    {
        edgeLabel,
        maxDelta,
        threshold = WorldMap.MaxStepHeight / 2f,
        samples = samples.Select(s => new
        {
            label = s.Label,
            gx = s.GX,
            gy = s.GY,
            deltaH = s.DeltaH
        })
    });
});

adminGroup.MapPost("/chunk-world/bake", async (
    ChunkWorldBakeRequest? request,
    TickEngine tickEngine,
    IWorldTileRepository worldTileRepository,
    CancellationToken ct) =>
{
    var label = request?.EdgeLabel;
    var vertices = tickEngine.BakeEdgeHeights(label);
    if (vertices.Count > 0)
    {
        await worldTileRepository.UpsertTerrainVerticesAsync(vertices, ct);
    }

    var samples = tickEngine.PreviewEdgeHeightDeltas(label);
    var maxDelta = tickEngine.GetMaxEdgeHeightDelta();
    return Results.Ok(new
    {
        message = string.IsNullOrWhiteSpace(label)
            ? $"Baked all edge heights ({vertices.Count} vertices upserted)."
            : $"Baked edge '{label}' ({vertices.Count} vertices upserted).",
        verticesUpserted = vertices.Count,
        maxDelta,
        threshold = WorldMap.MaxStepHeight / 2f,
        samples = samples.Select(s => new
        {
            label = s.Label,
            gx = s.GX,
            gy = s.GY,
            deltaH = s.DeltaH
        }),
        map = BuildChunkWorldMapDto(tickEngine)
    });
});

adminGroup.MapPost("/chunk-world/teleport-to-edge", (
    ChunkWorldTeleportRequest request,
    TickEngine tickEngine) =>
{
    if (string.IsNullOrWhiteSpace(request.EdgeLabel))
    {
        return Results.BadRequest(new { error = "edgeLabel is required." });
    }

    if (!tickEngine.TryAdminTeleportToEdge(request.EdgeLabel, request.CharacterName, out var message))
    {
        return Results.BadRequest(new { error = message });
    }

    return Results.Ok(new { message, map = BuildChunkWorldMapDto(tickEngine) });
});

adminGroup.MapPost("/chunk-world/reset", async (
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    tickEngine.ResetChunkWorldEdits();
    await configRepository.DeleteByPrefixAsync(ChunkWorldEditStore.KeyPrefix, ct);
    return Results.Ok(new
    {
        message = "Chunk-world placements and edges reset to catalog defaults.",
        map = BuildChunkWorldMapDto(tickEngine)
    });
});

static object BuildChunkWorldMapDto(TickEngine tickEngine)
{
    var layer = tickEngine.ChunkWorld;
    var placements = layer.Placements.Select(p =>
    {
        var (minX, minY, maxX, maxY) = p.GlobalAabb;
        var poly = p.GlobalPolygon;
        return new
        {
            zoneId = p.ZoneId,
            originGX = p.OriginGX,
            originGY = p.OriginGY,
            flipScaleX = p.FlipScaleX,
            flipScaleY = p.FlipScaleY,
            minGX = minX,
            minGY = minY,
            maxGX = maxX,
            maxGY = maxY,
            hasPolygon = p.HasPolygon,
            polygon = poly.Select(v => new { gx = v.X, gy = v.Y }).ToArray()
        };
    });

    var edges = layer.EdgeLinks.Select(e => new
    {
        zoneA = e.ZoneA,
        zoneB = e.ZoneB,
        minGX = e.MinGX,
        maxGX = e.MaxGX,
        minGY = e.MinGY,
        maxGY = e.MaxGY,
        label = e.Label,
        isWalkable = e.IsWalkable
    });

    var sessions = tickEngine.GetActiveSessions().Select(s => new
    {
        characterName = s.CharacterName,
        zoneId = s.ZoneId,
        x = s.X,
        y = s.Y
    });

    return new { placements, edges, sessions };
}

static async Task PersistChunkWorldEditsAsync(
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct)
{
    await configRepository.DeleteByPrefixAsync(ChunkWorldEditStore.KeyPrefix, ct);
    var batch = tickEngine.ExportChunkWorldEditsToConfigs();
    if (batch.Count > 0)
    {
        await configRepository.SetValuesAsync(batch, ct);
    }
}

adminGroup.MapGet("/net-logs", (ClientNetLogStore netLogs) =>
{
    return Results.Ok(new
    {
        directory = netLogs.DirectoryPath,
        relativeDirectory = ClientNetLogStore.RelativeDirectory,
        items = netLogs.ListRecent()
    });
});

adminGroup.MapGet("/net-logs/{fileName}", async (
    string fileName,
    ClientNetLogStore netLogs,
    CancellationToken ct) =>
{
    var (ok, _, json, error) = await netLogs.TryReadAsync(fileName, ct).ConfigureAwait(false);
    if (!ok || json is null)
    {
        return Results.Json(new { error = error ?? "Not found." }, statusCode: StatusCodes.Status404NotFound);
    }

    return Results.Content(json, "application/json");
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

static async Task<TuningStateSnapshot> BuildTuningStateAsync(
    IServerConfigRepository configRepository,
    TickEngine tickEngine,
    CancellationToken ct)
{
    var allConfigs = await configRepository.GetAllAsync(ct);
    var presets = TuningPresetStore.LoadPresetsFromConfigs(allConfigs);
    var activeId = allConfigs.TryGetValue(TuningPresetStore.ActivePresetConfigKey, out var rawActive)
        ? TuningPresetStore.NormalizeId(rawActive)
        : TuningPresetStore.DefaultPresetId;

    if (!presets.Any(p => string.Equals(p.Id, activeId, StringComparison.OrdinalIgnoreCase)) && presets.Count > 0)
    {
        activeId = presets[0].Id;
    }

    return new TuningStateSnapshot(activeId, tickEngine.GetTuning(), presets);
}

adminGroup.MapGet("/tuning", async (
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    var snapshot = await BuildTuningStateAsync(configRepository, tickEngine, ct);
    return Results.Ok(snapshot);
});

adminGroup.MapGet("/skill-tuning", (
    TickEngine tickEngine) => Results.Ok(tickEngine.GetSkillTuningState()));

adminGroup.MapPut("/skill-tuning", async (
    SaveSkillTuningRequest request,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    if (request.Entries is null)
    {
        return Results.BadRequest(new { error = "Skill tuning entries are required." });
    }

    var snapshot = tickEngine.UpdateSkillTuning(request.Entries);
    await configRepository.DeleteByPrefixAsync(SkillTuningStore.KeyPrefix, ct);
    await configRepository.SetValuesAsync(SkillTuningStore.ToConfigDictionary(snapshot.Entries), ct);
    return Results.Ok(snapshot);
});

adminGroup.MapPut("/tuning", async (
    SaveTuningRequest request,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    if (request.Values is null)
    {
        return Results.BadRequest(new { error = "Tuning values payload is required." });
    }

    var applied = tickEngine.UpdateTuning(request.Values);
    var allConfigs = await configRepository.GetAllAsync(ct);
    var existingPresets = TuningPresetStore.LoadPresetsFromConfigs(allConfigs);

    var requestedId = !string.IsNullOrWhiteSpace(request.PresetId)
        ? TuningPresetStore.NormalizeId(request.PresetId)
        : allConfigs.TryGetValue(TuningPresetStore.ActivePresetConfigKey, out var rawActive)
            ? TuningPresetStore.NormalizeId(rawActive)
            : TuningPresetStore.DefaultPresetId;

    var targetPreset = existingPresets.FirstOrDefault(p =>
        string.Equals(p.Id, requestedId, StringComparison.OrdinalIgnoreCase))
        ?? existingPresets.FirstOrDefault()
        ?? new TuningPreset(TuningPresetStore.DefaultPresetId, "Balanced", true, applied);

    var updatedPreset = targetPreset with { Values = applied };

    var batch = applied.ToConfigDictionary();
    batch[TuningPresetStore.ActivePresetConfigKey] = updatedPreset.Id;
    foreach (var (k, v) in TuningPresetStore.ToConfigEntries(updatedPreset))
    {
        batch[k] = v;
    }

    await configRepository.SetValuesAsync(batch, ct);
    var snapshot = await BuildTuningStateAsync(configRepository, tickEngine, ct);
    return Results.Ok(snapshot);
});

adminGroup.MapPost("/tuning/presets/{presetId}/activate", async (
    string presetId,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    var normalizedId = TuningPresetStore.NormalizeId(presetId);
    var allConfigs = await configRepository.GetAllAsync(ct);
    var presets = TuningPresetStore.LoadPresetsFromConfigs(allConfigs);
    var target = presets.FirstOrDefault(p =>
        string.Equals(p.Id, normalizedId, StringComparison.OrdinalIgnoreCase));

    if (target is null)
    {
        return Results.NotFound(new { error = $"Tuning preset '{presetId}' was not found." });
    }

    var applied = tickEngine.UpdateTuning(target.Values);
    var batch = applied.ToConfigDictionary();
    batch[TuningPresetStore.ActivePresetConfigKey] = target.Id;
    await configRepository.SetValuesAsync(batch, ct);

    var snapshot = await BuildTuningStateAsync(configRepository, tickEngine, ct);
    return Results.Ok(snapshot);
});

adminGroup.MapPost("/tuning/presets", async (
    CreateTuningPresetRequest request,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    var name = (request.Name ?? string.Empty).Trim();
    if (string.IsNullOrWhiteSpace(name) || name.Length > 40)
    {
        return Results.BadRequest(new { error = "Preset name must be between 1 and 40 characters." });
    }

    var id = TuningPresetStore.NormalizeId(name);
    if (string.IsNullOrWhiteSpace(id))
    {
        return Results.BadRequest(new { error = "Preset name must include at least one letter or number." });
    }

    if (TuningPresetStore.GetFactoryPreset(id) is not null)
    {
        return Results.Conflict(new { error = $"'{name}' matches a built-in preset. Select that preset and click Save to modify it instead." });
    }

    var applied = tickEngine.UpdateTuning(request.Values ?? tickEngine.GetTuning());
    var preset = new TuningPreset(id, name, IsBuiltIn: false, Values: applied);

    var batch = applied.ToConfigDictionary();
    batch[TuningPresetStore.ActivePresetConfigKey] = preset.Id;
    foreach (var (k, v) in TuningPresetStore.ToConfigEntries(preset))
    {
        batch[k] = v;
    }

    await configRepository.SetValuesAsync(batch, ct);
    var snapshot = await BuildTuningStateAsync(configRepository, tickEngine, ct);
    return Results.Ok(snapshot);
});

adminGroup.MapPost("/tuning/presets/{presetId}/reset", async (
    string presetId,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    var normalizedId = TuningPresetStore.NormalizeId(presetId);
    var factory = TuningPresetStore.GetFactoryPreset(normalizedId);
    if (factory is null)
    {
        return Results.BadRequest(new { error = $"'{presetId}' is not a built-in preset and has no factory default to reset to." });
    }

    var allConfigs = await configRepository.GetAllAsync(ct);
    var activeId = allConfigs.TryGetValue(TuningPresetStore.ActivePresetConfigKey, out var rawActive)
        ? TuningPresetStore.NormalizeId(rawActive)
        : TuningPresetStore.DefaultPresetId;

    var batch = TuningPresetStore.ToConfigEntries(factory);
    if (string.Equals(activeId, factory.Id, StringComparison.OrdinalIgnoreCase))
    {
        var applied = tickEngine.UpdateTuning(factory.Values);
        foreach (var (k, v) in applied.ToConfigDictionary())
        {
            batch[k] = v;
        }
    }

    await configRepository.SetValuesAsync(batch, ct);
    var snapshot = await BuildTuningStateAsync(configRepository, tickEngine, ct);
    return Results.Ok(snapshot);
});

adminGroup.MapDelete("/tuning/presets/{presetId}", async (
    string presetId,
    TickEngine tickEngine,
    IServerConfigRepository configRepository,
    CancellationToken ct) =>
{
    var normalizedId = TuningPresetStore.NormalizeId(presetId);
    if (TuningPresetStore.GetFactoryPreset(normalizedId) is not null)
    {
        return Results.BadRequest(new { error = "Built-in presets cannot be deleted (use Reset Preset instead)." });
    }

    var allConfigs = await configRepository.GetAllAsync(ct);
    var presets = TuningPresetStore.LoadPresetsFromConfigs(allConfigs);
    var target = presets.FirstOrDefault(p =>
        string.Equals(p.Id, normalizedId, StringComparison.OrdinalIgnoreCase));
    if (target is null)
    {
        return Results.NotFound(new { error = $"Preset '{presetId}' was not found." });
    }

    await configRepository.DeleteByPrefixAsync(TuningPresetStore.GetPrefixForPreset(target.Id), ct);

    var activeId = allConfigs.TryGetValue(TuningPresetStore.ActivePresetConfigKey, out var rawActive)
        ? TuningPresetStore.NormalizeId(rawActive)
        : TuningPresetStore.DefaultPresetId;

    if (string.Equals(activeId, target.Id, StringComparison.OrdinalIgnoreCase))
    {
        var fallback = presets.FirstOrDefault(p =>
            string.Equals(p.Id, TuningPresetStore.DefaultPresetId, StringComparison.OrdinalIgnoreCase))
            ?? TuningPresetStore.BuildFactoryPresets()[0];
        var applied = tickEngine.UpdateTuning(fallback.Values);
        var batch = applied.ToConfigDictionary();
        batch[TuningPresetStore.ActivePresetConfigKey] = fallback.Id;
        await configRepository.SetValuesAsync(batch, ct);
    }

    var snapshot = await BuildTuningStateAsync(configRepository, tickEngine, ct);
    return Results.Ok(snapshot);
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
        character.MaxHealth = CombatRules.GetStageMaxHealth(character.Stage);
        if (!request.Health.HasValue && !request.FillHealth)
        {
            character.Health = character.MaxHealth;
        }
    }

    PlayerCore targetCore;
    if (request.CoreId.HasValue && request.CoreId.Value != Guid.Empty)
    {
        targetCore = character.Cores.FirstOrDefault(c => c.Id == request.CoreId.Value)
                     ?? character.EnsureActiveCore();
    }
    else
    {
        targetCore = character.EnsureActiveCore();
    }

    if (!string.IsNullOrWhiteSpace(request.CoreAspect))
    {
        if (!AuraAspects.IsValid(request.CoreAspect))
        {
            return Results.BadRequest(new { error = $"Unknown CoreAspect '{request.CoreAspect}'." });
        }

        if (!string.IsNullOrWhiteSpace(request.SecondaryAspect))
        {
            if (!AuraAspects.IsValid(request.SecondaryAspect))
            {
                return Results.BadRequest(new { error = $"Unknown SecondaryAspect '{request.SecondaryAspect}'." });
            }

            if (string.Equals(request.CoreAspect, request.SecondaryAspect, StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { error = "SecondaryAspect must differ from CoreAspect." });
            }

            var secondary = Math.Clamp(request.SecondaryWeight ?? 0.40f, 0.15f, 0.50f);
            targetCore.AspectCompositionJson = CoreAspectMix.Serialize(new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                [AuraAspects.Normalize(request.CoreAspect)] = 1f - secondary,
                [AuraAspects.Normalize(request.SecondaryAspect)] = secondary
            });
        }
        else
        {
            targetCore.AspectCompositionJson = CoreAspectMix.SingleAspectJson(request.CoreAspect);
        }

        character.AttunementAspect = null;
        character.AttunementProgress = 0f;
    }

    if (request.CoreDensity.HasValue)
    {
        targetCore.CoreDensity = CoreDensityScale.AlignToStage(character.Stage, request.CoreDensity.Value);
    }
    else if (!string.IsNullOrWhiteSpace(request.Stage))
    {
        targetCore.CoreDensity = CoreDensityScale.AlignToStage(character.Stage, targetCore.CoreDensity);
    }

    if (request.MadraMax.HasValue && request.MadraMax.Value > 0f)
    {
        targetCore.MadraMax = MathF.Round(request.MadraMax.Value, 1);
    }

    if (request.FillMadra)
    {
        targetCore.MadraCurrent = targetCore.MadraMax;
    }
    else if (request.MadraCurrent.HasValue)
    {
        var floor = -targetCore.MadraMax * targetCore.UnderchargeLimitRatio;
        targetCore.MadraCurrent = Math.Clamp(
            request.MadraCurrent.Value,
            floor,
            targetCore.MadraMax * targetCore.OverchargeLimitRatio);
    }

    if (request.FillHealth)
    {
        character.Health = character.MaxHealth;
    }
    else if (request.Health.HasValue)
    {
        character.Health = Math.Clamp(request.Health.Value, 0f, character.MaxHealth);
    }

    if (request.ChannelHeat.HasValue)
    {
        character.ChannelHeat = Math.Clamp(request.ChannelHeat.Value, 0f, 100f);
    }

    if (request.X.HasValue)
    {
        character.X = request.X.Value;
    }

    if (request.Y.HasValue)
    {
        character.Y = request.Y.Value;
    }

    if (request.Z.HasValue)
    {
        character.Z = request.Z.Value;
    }

    if (request.ActivateCore && request.CoreId.HasValue && request.CoreId.Value != Guid.Empty)
    {
        var activate = character.Cores.FirstOrDefault(c => c.Id == request.CoreId.Value);
        if (activate is not null)
        {
            character.ActiveCoreId = activate.Id;
            character.AttunementAspect = null;
            character.AttunementProgress = 0f;
        }
    }

    // Admin-only Path affiliation pickers (players learn Paths from teachers in the world).
    if (!string.IsNullOrWhiteSpace(request.ClanId))
    {
        var clan = AffiliationCatalog.NormalizeClanId(request.ClanId);
        if (clan is null)
        {
            return Results.BadRequest(new { error = $"Unknown clan id '{request.ClanId}'." });
        }

        character.ClanId = clan;
    }

    if (request.ClearSchool)
    {
        character.SchoolId = null;
    }
    else if (!string.IsNullOrWhiteSpace(request.SchoolId))
    {
        if (!AffiliationCatalog.TryNormalizeSchoolId(request.SchoolId, out var school))
        {
            return Results.BadRequest(new { error = $"Unknown school id '{request.SchoolId}'." });
        }

        character.SchoolId = school;
    }

    if (!string.IsNullOrWhiteSpace(request.ClanId) ||
        !string.IsNullOrWhiteSpace(request.SchoolId) ||
        request.ClearSchool)
    {
        var goalJson = AffiliationCatalog.BuildPathGoalJson(character.ClanId, character.SchoolId);
        character.EnsureActiveCore().TargetAspectRatioJson = goalJson;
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
        request.CoreAspect,
        request.CoreDensity,
        request.CoreId,
        request.SecondaryAspect,
        request.SecondaryWeight,
        request.MadraCurrent,
        request.MadraMax,
        request.FillMadra,
        request.Health,
        request.FillHealth,
        request.ChannelHeat,
        request.ClearChannelBurn,
        request.X,
        request.Y,
        request.Z,
        request.ActivateCore);

    return Results.Ok(character);
});

adminGroup.MapPost("/characters/{characterId:guid}/cores/split", async (
    Guid characterId,
    IPlayerRepository players,
    TickEngine tickEngine,
    CancellationToken ct) =>
{
    var character = await players.GetByIdAsync(characterId, ct);
    if (character is null)
    {
        return Results.NotFound(new { error = "Character not found." });
    }

    // Prefer live sim when the character is in-world so both halves appear immediately.
    if (tickEngine.ApplyAdminForceSplitCore(characterId, out var liveUpdated, out var liveMessage))
    {
        if (liveUpdated is null)
        {
            return Results.BadRequest(new { error = liveMessage });
        }

        players.MarkStateUpdated(liveUpdated);
        await players.FlushCharacterAsync(liveUpdated.Id, ct);
        return Results.Ok(new { message = liveMessage, character = liveUpdated });
    }

    if (!string.Equals(liveMessage, "Character is not currently in-world.", StringComparison.Ordinal))
    {
        return Results.BadRequest(new { error = liveMessage });
    }

    if (!CoreSplitRules.TryForceAdminSplit(character, out _, out var message))
    {
        return Results.BadRequest(new { error = message });
    }

    players.MarkStateUpdated(character);
    await players.FlushCharacterAsync(character.Id, ct);
    return Results.Ok(new { message, character });
});

adminGroup.MapGet("/aura/sources", async (
    IAuraSourceRepository auraSources,
    CancellationToken ct) =>
{
    var list = await auraSources.GetAllAsync(ct);
    return Results.Ok(list);
});

adminGroup.MapGet("/items", async (
    IInventoryRepository inventory,
    CancellationToken ct) =>
{
    var items = await inventory.GetAllItemDefinitionsAsync(ct);
    return Results.Ok(items);
});

adminGroup.MapGet("/world-containers", async (
    IInventoryRepository inventory,
    CancellationToken ct) =>
{
    var containers = await inventory.GetWorldContainersAsync(ct: ct);
    return Results.Ok(containers);
});

adminGroup.MapPost("/world-containers", async (
    SpawnWorldContainerRequest request,
    IInventoryRepository inventory,
    TickEngine tickEngine,
    GameSettings settings,
    CancellationToken ct) =>
{
    if (!ContainerTypes.IsWorldContainer(request.ContainerType) ||
        ContainerTypes.IsGroundItem(request.ContainerType))
    {
        return Results.BadRequest(new { error = "ContainerType must be WorldChest, Cart, or PackAnimal." });
    }

    var (defaultName, maxSlots, maxWeight, maxBulk, stealable, isPrivate) =
        ContainerTypes.GetDefaults(request.ContainerType);
    var zoneId = string.IsNullOrWhiteSpace(request.ZoneId) ? settings.StartingZoneId : request.ZoneId.Trim();
    var resolvedZ = MathF.Abs(request.Z) < 0.001f
        ? tickEngine.SampleTerrainHeight(zoneId, request.X, request.Y)
        : request.Z;

    var container = new InventoryContainer
    {
        Id = Guid.NewGuid(),
        OwnerCharacterId = null,
        ContainerType = request.ContainerType,
        Name = string.IsNullOrWhiteSpace(request.Name) ? defaultName : request.Name.Trim(),
        MaxSlots = maxSlots,
        MaxWeight = maxWeight,
        MaxItemBulk = maxBulk,
        IsStealable = stealable,
        IsPrivate = isPrivate,
        IsEquipped = false,
        IsFollowing = false,
        ZoneId = zoneId,
        X = request.X,
        Y = request.Y,
        Z = resolvedZ,
        UpdatedAt = DateTime.UtcNow
    };

    var saved = await inventory.UpsertContainerAsync(container, ct);
    tickEngine.UpsertWorldContainer(saved);
    return Results.Ok(saved);
});

adminGroup.MapDelete("/world-containers/{containerId:guid}", async (
    Guid containerId,
    IInventoryRepository inventory,
    TickEngine tickEngine,
    CancellationToken ct) =>
{
    var deletedSql = await inventory.DeleteContainerAsync(containerId, ct);
    var removedLive = tickEngine.RemoveWorldContainer(containerId);
    if (!deletedSql && !removedLive)
    {
        return Results.NotFound(new { error = "World container not found." });
    }

    return Results.Ok(new { deleted = true, containerId });
});

adminGroup.MapPost("/characters/{characterId:guid}/grant-item", async (
    Guid characterId,
    GrantItemRequest request,
    IPlayerRepository players,
    IInventoryRepository inventory,
    TickEngine tickEngine,
    CancellationToken ct) =>
{
    var character = await players.GetByIdAsync(characterId, ct);
    if (character is null)
    {
        return Results.NotFound(new { error = "Character not found." });
    }

    var personal = await inventory.EnsurePersonalContainersAsync(characterId, includeStarterItems: true, ct);
    tickEngine.LoadPersonalContainers(characterId, personal);

    if (!tickEngine.TryGrantItemToCharacter(
            characterId,
            request.ItemDefinitionId,
            request.Quantity,
            request.ContainerId,
            out var message,
            out var modified) ||
        modified is null)
    {
        return Results.BadRequest(new { error = message });
    }

    await inventory.UpsertContainerAsync(modified, ct);
    return Results.Ok(new { message, container = modified });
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

adminGroup.MapGet("/npcs", (TickEngine tickEngine) =>
    Results.Ok(tickEngine.GetNpcAdminState()));

adminGroup.MapPut("/npcs/templates/{templateId}", (
    string templateId,
    NpcTemplateTuningUpdateRequest request,
    TickEngine tickEngine) =>
{
    if (!tickEngine.TryUpdateNpcTemplateTuning(templateId, request, out var updated, out var message))
    {
        return Results.NotFound(new { error = message });
    }

    return Results.Ok(new { message, template = updated, state = tickEngine.GetNpcAdminState() });
});

adminGroup.MapPut("/npcs/shops/{shopId}/stock", (
    string shopId,
    ShopStockUpdateRequest request,
    TickEngine tickEngine) =>
{
    if (!tickEngine.TryUpdateShopStockTuning(shopId, request, out var updated, out var message))
    {
        return Results.BadRequest(new { error = message });
    }

    return Results.Ok(new { message, shop = updated, state = tickEngine.GetNpcAdminState() });
});

adminGroup.MapPut("/npcs/guard-threshold", (
    GuardThresholdRequest request,
    TickEngine tickEngine) =>
{
    tickEngine.TrySetGuardAggroThreshold(request.Threshold, out var message);
    return Results.Ok(new { message, state = tickEngine.GetNpcAdminState() });
});

adminGroup.MapPut("/npcs/world-time", (
    WorldTimeOfDayRequest request,
    TickEngine tickEngine) =>
{
    tickEngine.SetWorldTimeOfDayHours(request.Hours);
    var hours = tickEngine.GetWorldTimeOfDayHours();
    return Results.Ok(new
    {
        message = $"World time set to {hours:0.##}h (duties refreshed).",
        state = tickEngine.GetNpcAdminState()
    });
});

adminGroup.MapPost("/npcs/reset", (TickEngine tickEngine) =>
{
    tickEngine.TryResetNpcAdminDefaults(out var message);
    return Results.Ok(new { message, state = tickEngine.GetNpcAdminState() });
});

app.MapHub<GameHub>("/gamehub");

app.Run();

// Exposed for WebApplicationFactory<Program> integration tests in Game.Tests.
public partial class Program;
