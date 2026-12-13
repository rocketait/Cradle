using Game.Core.Models;
using Game.Core.Simulation;
using Game.Core.Spatial;
using Xunit;

namespace Game.Tests;

public sealed class TickEngineTests
{
    [Fact]
    public void StepOnce_AdvancesCurrentTickDeterministically()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);

        Assert.Equal(0, engine.CurrentTick);
        Assert.Equal(1, engine.StepOnce());
        Assert.Equal(2, engine.StepOnce());
        Assert.Equal(2, engine.CurrentTick);
    }

    [Fact]
    public async Task RunAsync_AdvancesTicksUsingPeriodicTimer()
    {
        var engine = new TickEngine(tickRatePerSecond: 60);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(120));

        await engine.RunAsync(cts.Token);

        Assert.True(engine.CurrentTick > 0, "Expected TickEngine to advance at least one tick.");
    }

    [Fact]
    public void SetTickRate_UpdatesRateAndKeepsMovementSpeedInvariant()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        engine.SetTickRate(30);

        Assert.Equal(30, engine.TickRatePerSecond);
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.SetTickRate(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => engine.SetTickRate(61));

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SpeedCheck",
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-speed", character);
        engine.SetPlayerInput("conn-speed", new MovementInput(1f, 0f));

        // 30 ticks at 30 tps = exactly 1 second -> Foundation BaseMoveSpeed (4.125 units/sec).
        for (var i = 0; i < 30; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-speed", out var moved));
        Assert.NotNull(moved);
        Assert.InRange(moved!.X, 4.08f, 4.17f);
    }

    [Fact]
    public void EnterWorld_And_LeaveWorld_TrackActiveSessionsCleanly()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Lindon",
            Stage = "Foundation",
            ZoneId = "StartingValley_Center"
        };

        var entered = engine.EnterWorld("conn-1", character);

        Assert.Equal(1, engine.ActivePlayerCount);
        Assert.Equal("Lindon", entered.CharacterName);
        Assert.True(engine.TryGetSession("conn-1", out var active));
        Assert.NotNull(active);

        var snapshot = engine.CreateStatusSnapshot(databaseConnected: true);
        Assert.Equal(1, snapshot.ActivePlayerCount);
        Assert.Equal(20, snapshot.TickRate);
        Assert.True(snapshot.DatabaseConnected);

        var removed = engine.LeaveWorld("conn-1", out var departed);

        Assert.True(removed);
        Assert.NotNull(departed);
        Assert.Equal(character.Id, departed!.CharacterId);
        Assert.Equal(0, engine.ActivePlayerCount);
    }

    [Fact]
    public void SetPlayerInput_And_StepOnce_MovesAuthoritativelyAndClampsSpeedExploits()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Lindon",
            Stage = "Foundation",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f
        };

        engine.EnterWorld("conn-1", character);

        // Attempt a speed exploit by sending an oversized vector; server must clamp to unit length.
        Assert.True(engine.SetPlayerInput("conn-1", new MovementInput(100f, 0f)));

        // Advance exactly 1 second (20 ticks at 20 tps). Foundation BaseMoveSpeed = 4.125 units/sec.
        for (var i = 0; i < 20; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-1", out var moved));
        Assert.NotNull(moved);
        Assert.InRange(moved!.X, 4.08f, 4.17f);
        Assert.InRange(moved.Y, -0.01f, 0.01f);

        // Dirty movement queue returns the moved character once, then clears.
        var dirty = engine.DrainDirtyCharacters();
        Assert.Single(dirty);
        Assert.InRange(dirty[0].X, 4.08f, 4.17f);
        Assert.Empty(engine.DrainDirtyCharacters());

        // Leaving world returns the latest authoritative coordinates for final SQL flush.
        Assert.True(engine.LeaveWorld("conn-1", out _, out var finalState));
        Assert.NotNull(finalState);
        Assert.InRange(finalState!.X, 4.08f, 4.17f);
    }

    [Fact]
    public void BuildWorldSnapshot_FiltersEntitiesBy3x3ChunkNeighborhood()
    {
        var engine = new TickEngine(tickRatePerSecond: 20);

        var playerA = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PlayerA",
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f // Chunk (0, 0)
        };
        var playerB = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PlayerB",
            ZoneId = "StartingValley_Center",
            X = ChunkCoord.ChunkSize + 1f,
            Y = 0f // Chunk (1, 0) — neighbor of (0, 0)
        };
        var playerC = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PlayerC",
            ZoneId = "StartingValley_Center",
            X = ChunkCoord.ChunkSize * 2f + 2f,
            Y = 0f // Chunk (2, 0) — outside 3x3 of (0, 0)
        };

        engine.EnterWorld("conn-a", playerA);
        engine.EnterWorld("conn-b", playerB);
        engine.EnterWorld("conn-c", playerC);

        // From Chunk (0, 0), PlayerA sees self + PlayerB, but NOT PlayerC.
        var initialSnapshot = engine.BuildWorldSnapshotForConnection("conn-a");
        Assert.NotNull(initialSnapshot);
        Assert.Equal(0, initialSnapshot!.ChunkX);
        Assert.Contains(initialSnapshot.Entities, e => e.CharacterId == playerA.Id);
        Assert.Contains(initialSnapshot.Entities, e => e.CharacterId == playerB.Id);
        Assert.DoesNotContain(initialSnapshot.Entities, e => e.CharacterId == playerC.Id);

        // Move PlayerA east across the chunk boundary into Chunk (1, 0) (~4.25 seconds -> ~17.5 units).
        engine.SetPlayerInput("conn-a", new MovementInput(1f, 0f));
        for (var i = 0; i < 85; i++)
        {
            engine.StepOnce();
        }

        // Now in Chunk (1, 0), PlayerC in Chunk (2, 0) enters PlayerA's 3x3 neighborhood.
        var afterCrossing = engine.BuildWorldSnapshotForConnection("conn-a");
        Assert.NotNull(afterCrossing);
        Assert.Equal(1, afterCrossing!.ChunkX);
        Assert.Contains(afterCrossing.Entities, e => e.CharacterId == playerC.Id);
    }

    [Fact]
    public void BuildWorldSnapshotsForAllPlayers_OmitsUnchangedStaticGeometry()
    {
        var map = new WorldMap();
        map.SetTile("StartingValley_Center", 0, 0, 0f, WorldTileTypes.Tree);
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.EnterWorld("conn-geo", new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Geo",
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f
        });

        engine.StepOnce();
        var first = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        Assert.NotNull(first.TileStream);
        Assert.True(first.TileStream!.Replace);
        // Tick-driven open is header-only; tiles arrive on drips / hub force.
        Assert.Empty(first.WorldTiles ?? Array.Empty<WorldTileSnapshot>());
        Assert.True(first.NetSendStride >= 1);

        // Drain the tiny one-tile stream before asserting idle omission.
        var collected = 0;
        for (var i = 0; i < 20 && collected < first.TileStream.Total; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.TileStream?.Generation == first.TileStream.Generation)
                {
                    collected += snap.WorldTiles?.Count ?? 0;
                }
            }
        }

        Assert.Equal(first.TileStream.Total, collected);

        // Idle net cadence skips some sim ticks — step past the stride then confirm tiles stay omitted.
        for (var i = 0; i < 8; i++)
        {
            engine.StepOnce();
        }

        var second = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        Assert.Null(second.TileStream);
        Assert.Null(second.TerrainVertices);
        // Tiny flora health patches are OK; a full neighborhood restream is not.
        Assert.True(second.WorldTiles is null || second.WorldTiles.Count < 8);
        Assert.Equal(
            TickEngine.ResolveNetSendStride(20, idle: true, ClientNetQuality.Mid),
            second.NetSendStride);

        // Hub/action path still forces geometry with the first tile slice attached.
        var forced = engine.BuildWorldSnapshotForConnection("conn-geo");
        Assert.NotNull(forced!.WorldTiles);
        Assert.Contains(forced.WorldTiles!, t => t.TileType == WorldTileTypes.Tree);
        Assert.Equal(1, forced.NetSendStride);
    }

    [Fact]
    public void BuildWorldSnapshots_StreamsLargeTileNeighborhoodsInCappedSlices()
    {
        var map = new WorldMap();
        map.LoadTiles(SacredValleyZoneCatalog.BuildWeiVillage());
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.EnterWorld("conn-wei", new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "WeiWalker",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            X = 0.5f,
            Y = 0.5f
        });
        engine.SetWorldTimeOfDayHours(14.25f);
        Assert.Equal(ClientNetQuality.High, engine.SetNetQuality("conn-wei", "High"));

        engine.StepOnce();
        var first = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        Assert.NotNull(first.TileStream);
        Assert.True(first.TileStream!.Replace);
        Assert.Equal(0, first.TileStream.Offset);
        Assert.True(first.TileStream.Total > ClientNetQualityBudgets.MaxTilesPerMessage(ClientNetQuality.High));
        // Tick-driven opens announce the stream without packing the first tile slice beside SelfCore/NPCs.
        Assert.NotNull(first.WorldTiles);
        Assert.Empty(first.WorldTiles!);
        Assert.NotNull(first.SelfCore); // hot state on the opening header

        // Opening header must not pack the NPC list (that was the ~5KB fat open).
        Assert.True(first.Npcs is null || first.Npcs.Count == 0);

        var collected = 0;
        var generation = first.TileStream.Generation;
        var maxTiles = ClientNetQualityBudgets.MaxTilesPerMessage(ClientNetQuality.High);
        // Drain remaining slices — drips are separate messages from hot packets.
        for (var i = 0; i < 80 && collected < first.TileStream.Total; i++)
        {
            engine.StepOnce();
            var batch = engine.BuildWorldSnapshotsForAllPlayers();
            foreach (var (_, snap) in batch)
            {
                if (snap.TileStream is null || snap.WorldTiles is null || snap.WorldTiles.Count == 0)
                {
                    continue;
                }

                if (snap.TileStream.Generation != generation)
                {
                    // Finished gen1; a throttled flora restream may start afterward.
                    i = 80;
                    break;
                }

                Assert.True(snap.WorldTiles.Count <= maxTiles);
                Assert.False(snap.TileStream.Replace);
                // Drips must carry live TOD (not default 0) — exact hour drifts as StepOnce advances the clock.
                Assert.InRange(snap.WorldTimeOfDayHours, 14f, 16f);
                // Pure drips stay entity-empty (hot packets are separate).
                Assert.Empty(snap.Entities);

                collected += snap.WorldTiles.Count;
            }
        }

        Assert.Equal(first.TileStream.Total, collected);
    }

    [Fact]
    public void BuildWorldSnapshots_NpcPoseChanges_SendMotionDeltasNotFullCatalog()
    {
        var map = new WorldMap();
        map.LoadTiles(SacredValleyZoneCatalog.BuildWeiVillage());
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.LoadNpcs(SacredValleyNpcCatalog.BuildAll());
        engine.SetWorldTimeOfDayHours(10f);
        engine.EnterWorld("conn-npc-delta", new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "NpcWatcher",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            X = 0.5f,
            Y = 0.5f
        });
        Assert.Equal(ClientNetQuality.High, engine.SetNetQuality("conn-npc-delta", "High"));

        engine.StepOnce();
        var opening = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        Assert.NotNull(opening.TileStream);

        var collected = 0;
        for (var i = 0; i < 80 && collected < opening.TileStream!.Total; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.TileStream?.Generation == opening.TileStream.Generation && snap.WorldTiles is not null)
                {
                    collected += snap.WorldTiles.Count;
                }
            }
        }

        Assert.Equal(opening.TileStream!.Total, collected);

        WorldStateSnapshot? fullCatalog = null;
        for (var i = 0; i < 40 && fullCatalog is null; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.TileStream is not null && (snap.Entities is null || snap.Entities.Count == 0))
                {
                    continue;
                }

                if (!snap.NpcDelta && snap.Npcs is { Count: > 0 })
                {
                    fullCatalog = snap;
                    break;
                }
            }
        }

        Assert.NotNull(fullCatalog);
        var catalogCount = fullCatalog!.Npcs!.Count;
        Assert.True(catalogCount >= 2);

        var sawDelta = false;
        var fullAgain = 0;
        for (var i = 0; i < 500; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.TileStream is not null && (snap.Entities is null || snap.Entities.Count == 0))
                {
                    continue;
                }

                if (snap.NpcDelta && snap.NpcMotions is { Count: > 0 })
                {
                    sawDelta = true;
                    Assert.Null(snap.Npcs);
                    Assert.True(snap.NpcMotions.Count < catalogCount);
                }
                else if (!snap.NpcDelta && snap.Npcs is { Count: > 0 })
                {
                    fullAgain++;
                }
            }
        }

        Assert.True(sawDelta, "Expected at least one npcDelta motion packet while Wei NPCs patrol.");
        Assert.Equal(0, fullAgain);
    }

    [Fact]
    public void PassiveFloraHealthGrowth_DoesNotBumpGeometryVersionOrRestream()
    {
        // Wei has lots of living flora — previously health ticks bumped version every ~0.5s and
        // restreamed ~1100 tiles forever (netlog-analysis Ping spikes).
        var map = new WorldMap();
        map.LoadTiles(SacredValleyZoneCatalog.BuildWeiVillage());
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.EnterWorld("conn-wei", new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "WeiIdle",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            X = 0.5f,
            Y = 0.5f
        });
        engine.SetNetQuality("conn-wei", "High");

        engine.StepOnce();
        var opening = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        Assert.NotNull(opening.TileStream);
        var versionAfterEnter = engine.WorldGeometryVersion;

        // Drain first neighborhood stream (opening is header-only).
        var collected = 0;
        for (var i = 0; i < 80 && collected < opening.TileStream!.Total; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.TileStream?.Generation == opening.TileStream.Generation && snap.WorldTiles is not null)
                {
                    collected += snap.WorldTiles.Count;
                }
            }
        }

        Assert.Equal(opening.TileStream!.Total, collected);
        var versionAfterDrain = engine.WorldGeometryVersion;

        // ~5s of flora growth ticks — must not bump broadcast version or full-TileStream.
        // Dirty health patches (WorldTiles without TileStream) are OK.
        var fullRestreams = 0;
        var patchPackets = 0;
        for (var i = 0; i < 100; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.TileStream is not null)
                {
                    fullRestreams++;
                }
                else if (snap.WorldTiles is { Count: > 0 })
                {
                    patchPackets++;
                }
            }
        }

        Assert.Equal(versionAfterEnter, versionAfterDrain);
        Assert.Equal(versionAfterDrain, engine.WorldGeometryVersion);
        Assert.Equal(0, fullRestreams);
        Assert.True(patchPackets >= 0); // patches optional if flora already at max health
    }

    [Fact]
    public void TileMutations_SendDirtyPatches_NotFullNeighborhoodStream()
    {
        var map = new WorldMap();
        map.LoadTiles(SacredValleyZoneCatalog.BuildWeiVillage());
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Patcher",
            ZoneId = SacredValleyZoneCatalog.Ids.Wei,
            X = 0.5f,
            Y = 0.5f,
            Stage = "Copper"
        };
        engine.EnterWorld("conn-patch", character);
        engine.SetNetQuality("conn-patch", "High");

        engine.StepOnce();
        // Drain initial stream (opening is header-only).
        var opening = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        var collected = 0;
        for (var i = 0; i < 80 && opening.TileStream is not null && collected < opening.TileStream.Total; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.TileStream?.Generation == opening.TileStream.Generation)
                {
                    collected += snap.WorldTiles?.Count ?? 0;
                }
            }
        }

        var versionBefore = engine.WorldGeometryVersion;
        // Single-tile admin paint should patch, not bump structural version / full restream.
        engine.SetWorldTile(SacredValleyZoneCatalog.Ids.Wei, 1, 1, 0f, WorldTileTypes.Bush);

        engine.StepOnce();
        // Advance past net stride so a hot packet lands.
        for (var i = 0; i < 4; i++)
        {
            engine.StepOnce();
        }

        var batch = engine.BuildWorldSnapshotsForAllPlayers();
        Assert.NotEmpty(batch);
        var patchSnap = batch.Single().Snapshot;
        Assert.Null(patchSnap.TileStream);
        Assert.NotNull(patchSnap.WorldTiles);
        // May include recent flora health patches + the bush paint — still << Wei neighborhood (~1100).
        Assert.True(patchSnap.WorldTiles!.Count < 64, $"patch should be tiny, got {patchSnap.WorldTiles.Count}");
        Assert.Contains(patchSnap.WorldTiles, t => t.TileX == 1 && t.TileY == 1 && t.TileType == WorldTileTypes.Bush);
        Assert.Equal(versionBefore, engine.WorldGeometryVersion);
    }

    [Fact]
    public void BuildWorldSnapshots_StaticGeometryIsChangeDriven_NotPeriodicWipe()
    {
        // Empty map — no flora growth bumping geometry version. Proves catch-up is ~60s, not ~2s.
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: new WorldMap());
        engine.EnterWorld("conn-net", new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Net",
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f
        });

        engine.StepOnce();
        var opening = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        Assert.NotNull(opening.TileStream);
        Assert.Equal(0, opening.TileStream!.Total);

        // Advance well past the old ~2s refresh but under the ~60s catch-up window.
        for (var i = 0; i < 80; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                Assert.True(
                    snap.TileStream is null && snap.WorldTiles is null,
                    $"unexpected tile payload at step {i} tick={snap.ServerTick} " +
                    $"gen={snap.TileStream?.Generation} total={snap.TileStream?.Total}");
            }
        }
    }

    [Fact]
    public void BuildWorldSnapshotsForAllPlayers_RespectsIdleNetSendCadence()
    {
        // Empty map so the first send does not enqueue a multi-slice tile stream.
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: new WorldMap());
        engine.EnterWorld("conn-net", new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Net",
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f
        });

        Assert.Equal(ClientNetQuality.Mid, engine.GetNetQuality("conn-net"));
        var idleStride = TickEngine.ResolveNetSendStride(20, idle: true, ClientNetQuality.Mid);
        var activeStride = TickEngine.ResolveNetSendStride(20, idle: false, ClientNetQuality.Mid);

        engine.StepOnce();
        Assert.Single(engine.BuildWorldSnapshotsForAllPlayers());
        // Immediate re-broadcast on the same cadence window should be skipped.
        engine.StepOnce();
        Assert.Empty(engine.BuildWorldSnapshotsForAllPlayers());
        Assert.True(idleStride >= 2);

        engine.SetPlayerInput("conn-net", new MovementInput(1f, 0f));
        for (var i = 0; i < activeStride + 1; i++)
        {
            engine.StepOnce();
        }

        var active = engine.BuildWorldSnapshotsForAllPlayers();
        Assert.Single(active);
        Assert.Equal(activeStride, active[0].Snapshot.NetSendStride);
    }

    [Fact]
    public void ChunkWalk_StreamsOnlyNewlyVisibleTiles_NotFullNeighborhood()
    {
        // Open synthetic map (no Wei collision) with dense tiles across chunks 0–2.
        const string zone = "WalkZone";
        var map = new WorldMap();
        for (var x = 0; x < 48; x++)
        {
            for (var y = 0; y < 16; y++)
            {
                map.SetTile(zone, x, y, 0f, WorldTileTypes.StoneFloor);
            }
        }

        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: map);
        engine.EnterWorld("conn-walk", new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Walker",
            ZoneId = zone,
            X = 8.5f,
            Y = 8.5f
        });
        engine.SetNetQuality("conn-walk", "High");

        engine.StepOnce();
        var opening = engine.BuildWorldSnapshotsForAllPlayers().Single().Snapshot;
        Assert.NotNull(opening.TileStream);
        Assert.True(opening.TileStream!.Replace);
        var firstTotal = opening.TileStream.Total;
        Assert.True(firstTotal > 200, $"expected dense neighborhood, got {firstTotal}");

        var collected = 0;
        for (var i = 0; i < 80 && collected < firstTotal; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.TileStream?.Generation == opening.TileStream.Generation)
                {
                    collected += snap.WorldTiles?.Count ?? 0;
                }
            }
        }

        Assert.Equal(firstTotal, collected);

        // Walk one chunk east — delta should be ~1/3 of a full 3x3 restream.
        engine.SetPlayerInput("conn-walk", new MovementInput(1f, 0f));
        WorldStateSnapshot? moved = null;
        for (var i = 0; i < 200; i++)
        {
            engine.StepOnce();
            foreach (var (_, snap) in engine.BuildWorldSnapshotsForAllPlayers())
            {
                if (snap.ChunkX >= 1 && snap.TileStream is not null)
                {
                    moved = snap;
                    break;
                }
            }

            if (moved is not null)
            {
                break;
            }
        }

        Assert.NotNull(moved);
        Assert.True(moved!.ChunkX >= 1, $"expected chunk cross, got chunk {moved.ChunkX}");
        Assert.NotNull(moved.TileStream);
        Assert.False(moved.TileStream!.Replace);
        Assert.True(
            moved.TileStream.Total < firstTotal * 0.55,
            $"delta stream should be much smaller than full neighborhood: delta={moved.TileStream.Total} full={firstTotal}");
        Assert.True(moved.TileStream.Total > 0);
    }

    [Fact]
    public void WorldMap_NeighborhoodDelta_OmitsOverlappingChunks()
    {
        var map = new WorldMap();
        for (var x = 0; x < 48; x++)
        {
            for (var y = 0; y < 16; y++)
            {
                map.SetTile("Z", x, y, 0f, WorldTileTypes.StoneFloor);
            }
        }

        var full = map.GetTilesInNeighborhood("Z", new ChunkCoord(1, 0), chunkRadius: 1);
        var delta = map.GetTilesInNeighborhoodDelta("Z", new ChunkCoord(0, 0), new ChunkCoord(1, 0), chunkRadius: 1);
        Assert.True(full.Count > 200);
        Assert.True(delta.Count > 0);
        Assert.True(delta.Count < full.Count * 0.55);
        Assert.All(delta, t => Assert.True(t.TileX >= 32)); // only the new eastern column of chunks
    }

    [Fact]
    public void SetNetQuality_ChangesTileBudgetAndSendStride()
    {
        var engine = new TickEngine(tickRatePerSecond: 20, worldMap: new WorldMap());
        engine.EnterWorld("conn-q", new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Q",
            ZoneId = "StartingValley_Center",
            X = 0.5f,
            Y = 0.5f
        });

        Assert.Equal(ClientNetQuality.Low, engine.SetNetQuality("conn-q", "low"));
        Assert.Equal(8, ClientNetQualityBudgets.ActiveSendHz(ClientNetQuality.Low));
        Assert.Equal(6, ClientNetQualityBudgets.IdleSendHz(ClientNetQuality.Low));
        Assert.Equal(24, ClientNetQualityBudgets.MaxTilesPerMessage(ClientNetQuality.Low));
        Assert.True(
            TickEngine.ResolveNetSendStride(20, idle: false, ClientNetQuality.Low)
            >= TickEngine.ResolveNetSendStride(20, idle: false, ClientNetQuality.High));

        Assert.Equal(ClientNetQuality.High, engine.SetNetQuality("conn-q", "HIGH"));
        Assert.Equal(40, ClientNetQualityBudgets.MaxTilesPerMessage(ClientNetQuality.High));
        Assert.Equal(10, ClientNetQualityBudgets.IdleSendHz(ClientNetQuality.High));
        Assert.Equal(10, ClientNetQualityBudgets.ActiveSendHz(ClientNetQuality.Mid));
        Assert.Equal(8, ClientNetQualityBudgets.IdleSendHz(ClientNetQuality.Mid));
        Assert.Equal(32, ClientNetQualityBudgets.MaxTilesPerMessage(ClientNetQuality.Mid));
        // Idle no longer falls back to stride-4 gaps on High (was the smoothness killer).
        Assert.Equal(
            TickEngine.ResolveNetSendStride(20, idle: true, ClientNetQuality.High),
            TickEngine.ResolveNetSendStride(20, idle: false, ClientNetQuality.High));
    }

    [Fact]
    public void SensoryGating_StripsVitalAuraForFoundation_AndIncludesForCopper()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var foundationChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundationViewer",
            Stage = "Foundation",
            CoreAspect = AuraAspects.Fire,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f // Fire Aura pocket
        };

        var copperChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperViewer",
            Stage = "Copper",
            CoreAspect = AuraAspects.Fire,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f
        };

        engine.EnterWorld("conn-f", foundationChar);
        engine.EnterWorld("conn-c", copperChar);
        engine.StepOnce();

        var foundationSnap = engine.BuildWorldSnapshotForConnection("conn-f");
        Assert.NotNull(foundationSnap);
        Assert.Null(foundationSnap!.AuraCells);
        Assert.NotNull(foundationSnap.SelfCore);
        Assert.Null(foundationSnap.SelfCore!.PerceivedAmbientAspect);

        var copperSnap = engine.BuildWorldSnapshotForConnection("conn-c");
        Assert.NotNull(copperSnap);
        Assert.NotNull(copperSnap!.AuraCells);
        Assert.NotEmpty(copperSnap.AuraCells!);
        Assert.DoesNotContain(copperSnap.AuraCells!, c => c.Aspect == AuraAspects.Pure);
        Assert.Equal(AuraAspects.Fire, copperSnap.SelfCore!.PerceivedAmbientAspect);
        Assert.Equal("Harmonious", copperSnap.SelfCore.AuraResonanceStatus);
    }

    [Fact]
    public void Cycling_OverfillsCoreToGrowCapacity_AndOppositeAuraIsRejected()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // 1. Pure core cycling in Pure Aura spring at 100% fullness overfills and expands MadraMax.
        var pureChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureCycler",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 100f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-pure", pureChar);
        Assert.True(engine.SetCoreAction("conn-pure", CoreAction.Cycle));

        for (var i = 0; i < 60; i++) // 2 seconds at 30 tps
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-pure", out var grown));
        Assert.NotNull(grown);
        Assert.True(grown!.MadraCurrent > 100f, "Expected cycling past 100% to overfill the core.");
        Assert.True(grown.MadraMax > 100f, "Expected overfilling to permanently expand MadraMax.");

        // 2. Fire core cycling inside the Water pocket (opposites!) is rejected: 0% shift & Madra Burn.
        var opposedChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "OpposedCycler",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 40f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = -8f,
            Y = -10f // Water pocket (opposite of Fire)
        };

        engine.EnterWorld("conn-opposed", opposedChar);
        Assert.True(engine.SetCoreAction("conn-opposed", CoreAction.Cycle));

        for (var i = 0; i < 540; i++) // 18s at 6 heat/sec -> hits 100% and burns
        {
            engine.StepOnce();
        }

        var burnSnap = engine.BuildWorldSnapshotForConnection("conn-opposed");
        Assert.NotNull(burnSnap?.SelfCore);
        Assert.Equal("Opposed", burnSnap!.SelfCore!.AuraResonanceStatus);
        Assert.True(burnSnap.SelfCore.IsBurned, "Expected opposite aura cycling to trigger Madra Burn.");
        Assert.Equal(AuraAspects.Fire, burnSnap.SelfCore.CoreAspect);
        Assert.Equal(0f, burnSnap.SelfCore.AttunementProgress);
    }

    [Fact]
    public void Cycling_ShiftsAffinityFasterFromPure_ThanFromAspectedCore()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var pureChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureShifter",
            CoreAspect = AuraAspects.Pure,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f // Fire pocket
        };

        var swordChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SwordShifter",
            CoreAspect = AuraAspects.Sword,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f // Fire pocket (compatible with Sword, but slower than Pure)
        };

        engine.EnterWorld("conn-p", pureChar);
        engine.EnterWorld("conn-s", swordChar);
        engine.SetCoreAction("conn-p", CoreAction.Cycle);
        engine.SetCoreAction("conn-s", CoreAction.Cycle);

        // Step 2 seconds (60 ticks): Pure should progress much faster than Sword.
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-p", out var pureMid));
        Assert.True(engine.TryGetCharacterState("conn-s", out var swordMid));
        Assert.Equal(AuraAspects.Fire, pureMid!.AttunementAspect);
        Assert.Equal(AuraAspects.Fire, swordMid!.AttunementAspect);
        Assert.True(
            pureMid.AttunementProgress > swordMid.AttunementProgress * 2f,
            "Expected Pure -> Fire to shift significantly faster than Sword -> Fire.");

        // Continue cycling (cooling briefly between bursts) until Pure completes shift to Fire.
        for (var burst = 0; burst < 20; burst++)
        {
            engine.SetCoreAction("conn-p", CoreAction.None);
            for (var cool = 0; cool < 60; cool++) engine.StepOnce();
            engine.SetCoreAction("conn-p", CoreAction.Cycle);
            for (var cyc = 0; cyc < 180; cyc++) engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-p", out var shifted));
        Assert.Equal(AuraAspects.Fire, shifted!.CoreAspect);
        Assert.Equal(0f, shifted.AttunementProgress);
    }

    [Fact]
    public void PassiveCoreRegen_TricklesUpToMadraMaxWithoutOverfilling()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "RegenCheck",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 50f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-regen", character);

        // Idle for 2 seconds -> passive regen trickles upward slowly.
        for (var i = 0; i < 60; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-regen", out var afterIdle));
        Assert.True(afterIdle!.MadraCurrent > 50.15f, $"Expected passive core Madra trickle regen, got {afterIdle.MadraCurrent}");
        Assert.True(afterIdle.MadraCurrent <= 100f, "Passive regen must never overfill past MadraMax.");
    }

    [Fact]
    public void CastStriker_SpendsMadra_SpawnsAspectStyledEffect_AndBroadcastsToNearbyPlayers()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FireCaster",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 60f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f
        };

        var observer = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "Observer",
            ZoneId = "StartingValley_Center",
            X = 3f,
            Y = 0f
        };

        engine.EnterWorld("conn-cast", caster);
        engine.EnterWorld("conn-obs", observer);

        Assert.True(engine.TryCastStriker("conn-cast", out var effect, out _));
        Assert.NotNull(effect);
        Assert.Equal(AuraAspects.Fire, effect!.Aspect);
        Assert.Equal("Flame", effect.Style);

        // Cooldown prevents immediate double-cast.
        Assert.False(engine.TryCastStriker("conn-cast", out _, out _));

        // Verify Madra was deducted and nearby observer receives the live Striker effect.
        Assert.True(engine.TryGetCharacterState("conn-cast", out var afterCast));
        var expectedStrikerCost = MadraDensityRules.ResolveDisplayMadraCost(
            TickEngine.StrikerMadraCost,
            afterCast!.CoreDensity);
        Assert.Equal(60f - expectedStrikerCost, afterCast.MadraCurrent, 1);

        var obsSnap = engine.BuildWorldSnapshotForConnection("conn-obs");
        Assert.NotNull(obsSnap?.ActiveEffects);
        Assert.Contains(obsSnap!.ActiveEffects!, e => e.EffectId == effect.EffectId && e.Style == "Flame");
    }

    [Fact]
    public void Overcharge_PersistsWithoutDecay_WhenIdle()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "OverchargeKeeper",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 120f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-oc", character);

        // Idle for 3 seconds (90 ticks): overcharge must NOT decay back down to 100.
        for (var i = 0; i < 90; i++)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-oc", out var afterIdle));
        Assert.Equal(120f, afterIdle!.MadraCurrent, 1);
    }

    [Fact]
    public void ChannelStrain_ScalesGentlyBelowHalf_AndSteeplyWhenOverchargingOrFocusing()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var lowCore = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "LowCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 15f, // < 50% full
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        var overCore = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "OverCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 105f, // overcharging
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        var focusCore = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FocusCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 80f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-low", lowCore);
        engine.EnterWorld("conn-over", overCore);
        engine.EnterWorld("conn-focus", focusCore);

        engine.SetCoreAction("conn-low", CoreAction.Cycle);
        engine.SetCoreAction("conn-over", CoreAction.Cycle);
        engine.SetCoreAction("conn-focus", CoreAction.Focus);

        for (var i = 0; i < 30; i++) // 1 second
        {
            engine.StepOnce();
        }

        var lowSnap = engine.BuildWorldSnapshotForConnection("conn-low")!.SelfCore!;
        var overSnap = engine.BuildWorldSnapshotForConnection("conn-over")!.SelfCore!;
        var focusSnap = engine.BuildWorldSnapshotForConnection("conn-focus")!.SelfCore!;

        Assert.True(lowSnap.ChannelStrain < 10f, $"Expected gentle strain below 50% full, got {lowSnap.ChannelStrain}");
        Assert.True(overSnap.ChannelStrain > lowSnap.ChannelStrain * 3f, "Expected overcharging strain to climb much faster.");
        Assert.True(focusSnap.ChannelStrain > lowSnap.ChannelStrain * 3f, "Expected focusing strain to climb much faster.");
    }

    [Fact]
    public void NegativeMadra_AllowedViaStriker_ExpandsCoreAndAppliesHighestStrain()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "DeficitTester",
            CoreAspect = AuraAspects.Pure,
            // Foundation density-scaled Striker spend is ~60; start just above that so the cast deficits.
            MadraCurrent = 40f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-def", character);

        // Casting basic Striker from low Madra succeeds into deficit at severest Channel Strain
        // and stretches MadraMax slightly while accumulating UnderchargeFatigue.
        Assert.True(engine.TryCastStriker("conn-def", out _, out _));

        var afterCast = engine.BuildWorldSnapshotForConnection("conn-def")!.SelfCore!;
        Assert.True(afterCast.MadraCurrent < 0f, "Expected Striker cast to push Madra negative.");
        Assert.True(afterCast.ChannelStrain >= 40f, $"Expected severest Channel Strain on deficit cast, got {afterCast.ChannelStrain}");
        Assert.True(afterCast.MadraMax > 100f, "Expected negative Madra plunge to expand MadraMax.");
        Assert.True(afterCast.UnderchargeGrowthEfficiency < 100f, "Expected undercharge fatigue to accumulate.");
        Assert.False(afterCast.CanFocus, "Cannot Focus while Madra is negative.");

        // Second cast from deep deficit would drop below -25% floor -> must be rejected.
        for (var i = 0; i < 25; i++) engine.StepOnce();
        Assert.False(engine.TryCastStriker("conn-def", out _, out _));
    }

    [Fact]
    public void Focus_BlockedWhenMadraNegativeOrZero_AndStopsAtZero()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var negChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "NegativeCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = -5f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        var tinyChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "TinyPositiveCore",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 6f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-neg", negChar);
        engine.EnterWorld("conn-tiny", tinyChar);

        // Starting Focus with negative Madra is rejected immediately.
        Assert.False(engine.SetCoreAction("conn-neg", CoreAction.Focus));

        // Focusing from small positive Madra compresses until 0, then automatically stops without going negative.
        Assert.True(engine.SetCoreAction("conn-tiny", CoreAction.Focus));
        for (var i = 0; i < 120; i++) // 4 seconds (at 2.0 Madra/s -> drains 6 Madra cleanly)
        {
            engine.StepOnce();
        }

        Assert.True(engine.TryGetCharacterState("conn-tiny", out var drained));
        Assert.True(drained!.MadraCurrent >= 0f, $"Focus must never push Madra negative, got {drained.MadraCurrent}");
        Assert.True(drained.CoreDensity > 0f, "Expected Focus to gain CoreDensity before hitting zero.");
        var tinySnap = engine.BuildWorldSnapshotForConnection("conn-tiny")!.SelfCore!;
        Assert.Equal("None", tinySnap.ActiveAction);
    }

    [Fact]
    public void AffinityShift_TakesLongerAtHigherStageAndHigherCoreDensity()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var foundationFresh = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundFresh",
            Stage = "Foundation",
            CoreAspect = AuraAspects.Pure,
            CoreDensity = 0f,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f // Fire pocket
        };

        var foundationDense = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundDense",
            Stage = "Foundation",
            CoreAspect = AuraAspects.Pure,
            CoreDensity = 80f,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f
        };

        var copperMid = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperMid",
            Stage = "Copper",
            CoreAspect = AuraAspects.Pure,
            CoreDensity = 160f,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f
        };

        engine.EnterWorld("conn-ff", foundationFresh);
        engine.EnterWorld("conn-fd", foundationDense);
        engine.EnterWorld("conn-cf", copperMid);

        engine.SetCoreAction("conn-ff", CoreAction.Cycle);
        engine.SetCoreAction("conn-fd", CoreAction.Cycle);
        engine.SetCoreAction("conn-cf", CoreAction.Cycle);

        for (var i = 0; i < 60; i++) // 2 seconds
        {
            engine.StepOnce();
        }

        engine.TryGetCharacterState("conn-ff", out var ff);
        engine.TryGetCharacterState("conn-fd", out var fd);
        engine.TryGetCharacterState("conn-cf", out var cf);

        Assert.True(ff!.AttunementProgress > fd!.AttunementProgress * 1.8f,
            $"Expected denser Foundation core ({fd.AttunementProgress}) to shift slower than fresh core ({ff.AttunementProgress}).");
        Assert.True(fd.AttunementProgress > cf!.AttunementProgress * 1.3f,
            $"Expected Copper core at 160 density ({cf.AttunementProgress}) to shift slower than Foundation at 80 ({fd.AttunementProgress}).");
    }

    [Fact]
    public void CoreSwingGrowth_HasDiminishingReturns_AndResetsAcrossCustomThreshold()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Custom per-character swing threshold at 60% (not hardcoded 50%).
        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "SwingTester",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 105f,
            MadraMax = 100f,
            CoreSwingThreshold = 0.60f,
            ChannelStrainMultiplier = 0.1f, // keep strain low while observing multi-second overcharge fatigue
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-swing", character);
        engine.SetCoreAction("conn-swing", CoreAction.Cycle);

        // Measure first 3s of overcharge growth vs later 3s of sustained overcharge growth.
        var startMax = 100f;
        for (var i = 0; i < 90; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-swing", out var after3s);
        var firstWindowGain = after3s!.MadraMax - startMax;

        for (var i = 0; i < 300; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-swing", out var after13s);
        var prevMax = after13s!.MadraMax;

        for (var i = 0; i < 90; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-swing", out var after16s);
        var lateWindowGain = after16s!.MadraMax - prevMax;

        Assert.True(firstWindowGain > 0f, "Expected initial overcharge growth.");
        Assert.True(after16s.OverchargeFatigue > 0.3f, "Expected overcharge fatigue to accumulate.");
        Assert.True(lateWindowGain < firstWindowGain * 0.65f,
            $"Expected diminishing returns while staying overcharged (1st window: {firstWindowGain}, late window: {lateWindowGain}).");

        // Now spend Madra via Focus/Striker down to 65% (still ABOVE custom 60% threshold): fatigue must NOT reset yet.
        engine.SetCoreAction("conn-swing", CoreAction.Focus);
        for (var i = 0; i < 900; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-swing", out var check);
            if (check!.MadraCurrent <= check.MadraMax * 0.68f) break;
        }
        engine.TryGetCharacterState("conn-swing", out var aboveThreshold);
        Assert.True(aboveThreshold!.MadraCurrent > aboveThreshold.MadraMax * 0.60f);
        Assert.True(aboveThreshold.OverchargeFatigue > 0.3f, "Fatigue must stay active above custom 60% threshold.");

        // Drop below custom 60% threshold: OverchargeFatigue must immediately reset to 0!
        for (var i = 0; i < 900; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-swing", out var check);
            if (check!.MadraCurrent < check.MadraMax * 0.55f) break;
        }
        engine.TryGetCharacterState("conn-swing", out var belowThreshold);
        Assert.True(belowThreshold!.MadraCurrent < belowThreshold.MadraMax * 0.60f);
        Assert.Equal(0f, belowThreshold.OverchargeFatigue);

        // Next test UnderchargeFatigue reset when swinging back ABOVE custom 60% threshold.
        var underChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "UnderSwingTester",
            CoreAspect = AuraAspects.Fire,
            // Density-scaled basic Striker costs ~60 display Madra at Foundation; start low enough to deficit.
            MadraCurrent = 40f,
            MadraMax = 100f,
            CoreSwingThreshold = 0.60f,
            CycleEfficiencyMultiplier = 3.0f,
            ChannelStrainMultiplier = 0.1f,
            ZoneId = "StartingValley_Center",
            X = 11f,
            Y = 6f
        };
        engine.EnterWorld("conn-uswing", underChar);
        Assert.True(engine.TryCastStriker("conn-uswing", out _, out _)); // deficit cast sets UnderchargeFatigue > 0
        engine.TryGetCharacterState("conn-uswing", out var afterDeficit);
        Assert.True(afterDeficit!.UnderchargeFatigue > 0f);

        // Cycle back up past 60% threshold -> UnderchargeFatigue resets to 0.
        engine.SetCoreAction("conn-uswing", CoreAction.Cycle);
        for (var i = 0; i < 600; i++)
        {
            engine.StepOnce();
            engine.TryGetCharacterState("conn-uswing", out var check);
            if (check!.MadraCurrent > check.MadraMax * 0.62f) break;
        }
        engine.TryGetCharacterState("conn-uswing", out var recovered);
        Assert.True(recovered!.MadraCurrent > recovered.MadraMax * 0.60f);
        Assert.Equal(0f, recovered.UnderchargeFatigue);
    }

    [Fact]
    public void PerCharacterCultivationStats_ModulateRegenStrainAndGrowth()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var baseline = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BaselineArtist",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 40f,
            MadraMax = 100f,
            MadraRegenRate = 1.4f,
            ChannelStrainMultiplier = 1.0f,
            CoreGrowthMultiplier = 1.0f,
            ZoneId = "StartingValley_Center"
        };

        var gifted = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "GiftedArtist",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 40f,
            MadraMax = 100f,
            MadraRegenRate = 4.2f,          // 3x passive regen
            ChannelStrainMultiplier = 0.5f, // half channel strain
            CoreGrowthMultiplier = 2.0f,    // 2x core pool growth
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-base", baseline);
        engine.EnterWorld("conn-gift", gifted);

        // 1. Passive regen check over 1 second idle.
        for (var i = 0; i < 30; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-base", out var baseAfterRegen);
        engine.TryGetCharacterState("conn-gift", out var giftAfterRegen);

        var baseRegen = baseAfterRegen!.MadraCurrent - 40f;
        var giftRegen = giftAfterRegen!.MadraCurrent - 40f;
        Assert.True(giftRegen > baseRegen * 2.1f,
            $"Expected higher MadraRegenRate to markedly boost passive regen (base={baseRegen}, gift={giftRegen}).");

        // 2. Strain multiplier check via Focus for 1 second.
        engine.SetCoreAction("conn-base", CoreAction.Focus);
        engine.SetCoreAction("conn-gift", CoreAction.Focus);
        for (var i = 0; i < 30; i++) engine.StepOnce();

        engine.TryGetCharacterState("conn-base", out var baseAfterFocus);
        engine.TryGetCharacterState("conn-gift", out var giftAfterFocus);
        Assert.InRange(giftAfterFocus!.ChannelHeat / baseAfterFocus!.ChannelHeat, 0.45f, 0.55f);

        // 3. CoreGrowthMultiplier check via deficit Striker burst.
        var baseGrower = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BaseGrower",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 5f,
            MadraMax = 100f,
            CoreGrowthMultiplier = 1.0f,
            ZoneId = "StartingValley_Center"
        };
        var fastGrower = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FastGrower",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 5f,
            MadraMax = 100f,
            CoreGrowthMultiplier = 2.0f,
            ZoneId = "StartingValley_Center"
        };
        engine.EnterWorld("conn-bg", baseGrower);
        engine.EnterWorld("conn-fg", fastGrower);
        Assert.True(engine.TryCastStriker("conn-bg", out _, out _));
        Assert.True(engine.TryCastStriker("conn-fg", out _, out _));
        engine.TryGetCharacterState("conn-bg", out var bgState);
        engine.TryGetCharacterState("conn-fg", out var fgState);
        Assert.InRange((fgState!.MadraMax - 100f) / (bgState!.MadraMax - 100f), 1.95f, 2.05f);
    }

    [Fact]
    public void Focus_BuildsCoreDensity_AndBreakthroughUnlocksCopperSight()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var character = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "BreakthroughTester",
            Stage = "Foundation",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 110f,
            MadraMax = 100f,
            CoreDensity = 99.2f,
            ZoneId = "StartingValley_Center",
            X = 3.5f,
            Y = -3.5f
        };

        engine.EnterWorld("conn-bt", character);
        Assert.True(engine.SetCoreAction("conn-bt", CoreAction.Focus));

        for (var i = 0; i < 180; i++) // 6 seconds of compression -> reaches 100%
        {
            engine.StepOnce();
        }

        var readySnap = engine.BuildWorldSnapshotForConnection("conn-bt");
        Assert.NotNull(readySnap?.SelfCore);
        Assert.Equal(100f, readySnap!.SelfCore!.CoreDensity);
        Assert.True(readySnap.SelfCore.CanBreakthrough);
        Assert.True(readySnap.SelfCore.MadraCurrent < 110f, "Expected Focus to consume stored Madra.");
        Assert.Null(readySnap.AuraCells);

        Assert.True(engine.TryBreakthrough("conn-bt", out var copper, out _));
        Assert.NotNull(copper);
        Assert.Equal("Copper", copper!.Stage);
        // CoreDensity is continuous across stages (Copper starts at the 100 breakpoint; HUD shows 0% stage progress).
        Assert.Equal(CoreDensityScale.CopperBreakpoint, copper.CoreDensity);
        Assert.Equal(130f, copper.MadraMax);

        var copperSnap = engine.BuildWorldSnapshotForConnection("conn-bt");
        Assert.NotNull(copperSnap?.AuraCells);
        Assert.NotEmpty(copperSnap!.AuraCells!);
        Assert.Equal(100f, copperSnap.SelfCore!.CoreDensity);
        Assert.Equal(0f, copperSnap.SelfCore.CoreDensityStagePercent);

        // Focusing as Copper advances continuous CoreDensity into the 100..200 bracket.
        Assert.True(engine.SetCoreAction("conn-bt", CoreAction.Focus));
        for (var i = 0; i < 150; i++) engine.StepOnce();
        var copperAfterFocus = engine.BuildWorldSnapshotForConnection("conn-bt")!.SelfCore!;
        Assert.True(copperAfterFocus.CoreDensity > 100.5f);
        Assert.True(copperAfterFocus.CoreDensityStagePercent > 0.5f);
    }

    [Fact]
    public void Cycling_ConsumesLocalAuraAmount_UntilCellIsDepleted()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Spawn a small finite Fire aura pocket at an empty coordinate.
        var spawned = engine.SpawnAdminAuraField(
            "StartingValley_Center",
            x: 62f,
            y: 62f,
            aspect: AuraAspects.Fire,
            radius: 2f,
            amountPerCell: 20f,
            density: 1.0f);
        Assert.True(spawned.CellsInfused >= 1);

        var before = engine.SampleAuraAt("StartingValley_Center", 62f, 62f);
        Assert.Equal(AuraAspects.Fire, before.Aspect);
        Assert.InRange(before.Amount, 19.5f, 20.5f);

        var cycler = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "AuraDrainer",
            Stage = "Copper",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 10f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = 62f,
            Y = 62f
        };

        engine.EnterWorld("conn-drain", cycler);
        engine.SetCoreAction("conn-drain", CoreAction.Cycle);

        // Cycle for 14 seconds (at 1.6 aura/s -> fully exhausts the 20-unit pocket).
        for (var i = 0; i < 420; i++)
        {
            engine.StepOnce();
        }

        var after = engine.SampleAuraAt("StartingValley_Center", 62f, 62f);
        Assert.Equal(0f, after.Amount);
        Assert.Equal(0f, after.Density);

        // Step one more tick so HUD resonance reflects the drained cell.
        engine.StepOnce();
        var snap = engine.BuildWorldSnapshotForConnection("conn-drain")!.SelfCore!;
        Assert.Equal("Depleted", snap.AuraResonanceStatus);
        Assert.Equal(0f, snap.PerceivedAmbientAmount);
    }

    [Fact]
    public void Cycling_YieldsMoreMadraInHigherDensityAura_RelativeToStageAndCoreDensity()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Two separate fields: thin (0.6x) vs rich (2.4x), ample amount so neither depletes in 1s.
        engine.SpawnAdminAuraField("StartingValley_Center", 82f, 82f, AuraAspects.Fire, radius: 3f, amountPerCell: 300f, density: 0.6f);
        engine.SpawnAdminAuraField("StartingValley_Center", 122f, 122f, AuraAspects.Fire, radius: 3f, amountPerCell: 300f, density: 2.4f);

        var lowFieldFound = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundLowField",
            Stage = "Foundation",
            CoreDensity = 0f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 10f,
            MadraMax = 100f,
            MadraRegenRate = 0.01f,
            ZoneId = "StartingValley_Center",
            X = 82f,
            Y = 82f
        };

        var highFieldFound = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundHighField",
            Stage = "Foundation",
            CoreDensity = 0f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 10f,
            MadraMax = 100f,
            MadraRegenRate = 0.01f,
            ZoneId = "StartingValley_Center",
            X = 122f,
            Y = 122f
        };

        var lowFieldCopper = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperLowField",
            Stage = "Copper",
            CoreDensity = 180f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 10f,
            MadraMax = 100f,
            MadraRegenRate = 0.01f,
            ZoneId = "StartingValley_Center",
            X = 82f,
            Y = 82f
        };

        engine.EnterWorld("conn-lf", lowFieldFound);
        engine.EnterWorld("conn-hf", highFieldFound);
        engine.EnterWorld("conn-lc", lowFieldCopper);

        engine.SetCoreAction("conn-lf", CoreAction.Cycle);
        engine.SetCoreAction("conn-hf", CoreAction.Cycle);
        engine.SetCoreAction("conn-lc", CoreAction.Cycle);

        for (var i = 0; i < 30; i++) engine.StepOnce(); // 1 second

        engine.TryGetCharacterState("conn-lf", out var lf);
        engine.TryGetCharacterState("conn-hf", out var hf);
        engine.TryGetCharacterState("conn-lc", out var lc);

        var lfGain = lf!.MadraCurrent - 10f;
        var hfGain = hf!.MadraCurrent - 10f;
        var lcGain = lc!.MadraCurrent - 10f;

        Assert.True(hfGain > lfGain * 2.5f,
            $"Expected denser aura (2.4x) to yield much more Madra than thin aura (0.6x): high={hfGain}, low={lfGain}.");
        Assert.True(lfGain > lcGain * 1.8f,
            $"Expected Foundation (0% density) to get more Madra per unit from 0.6x aura than dense Copper: found={lfGain}, copper={lcGain}.");
    }

    [Fact]
    public void CastStriker_ReleasesLessAuraThanMadraSpent_IntoArea()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Stand on empty ground inside chunk (0, 0) outside all landmark radii.
        var caster = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "AuraReleaser",
            Stage = "Copper",
            CoreDensity = 150f,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 60f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = -2f,
            Y = 2f
        };

        engine.EnterWorld("conn-rel", caster);

        var beforeOrigin = engine.SampleAuraAt("StartingValley_Center", -2f, 2f);
        var beforeAhead = engine.SampleAuraAt("StartingValley_Center", -2f, 5.5f);
        Assert.Equal(0f, beforeOrigin.Amount);
        Assert.Equal(0f, beforeAhead.Amount);

        Assert.True(engine.TryCastStriker("conn-rel", out _, out _));

        var afterOrigin = engine.SampleAuraAt("StartingValley_Center", -2f, 2f);
        var afterAhead = engine.SampleAuraAt("StartingValley_Center", -2f, 5.5f);
        var totalReleased = afterOrigin.Amount + afterAhead.Amount;

        Assert.Equal(AuraAspects.Fire, afterOrigin.Aspect);
        Assert.Equal(AuraAspects.Fire, afterAhead.Aspect);
        Assert.True(totalReleased > 0f, "Expected Striker cast to release Fire Vital Aura into the area.");
        Assert.True(
            totalReleased < MadraDensityRules.ResolveDisplayMadraCost(TickEngine.StrikerMadraCost, 150f),
            $"Released aura ({totalReleased}) must be strictly less than Madra spent.");

        // Released density reflects caster's single continuous CoreDensity rating (no stage lookup needed).
        var expectedDensity = CoreDensityScale.ToDensityRating(150f);
        Assert.InRange(afterOrigin.Density, expectedDensity - 0.05f, expectedDensity + 0.05f);
    }

    [Fact]
    public void AdminSpawnAuraField_VisibleToCopperSight_AndHiddenFromFoundation()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var spawned = engine.SpawnAdminAuraField(
            "StartingValley_Center",
            x: 202f,
            y: 202f,
            aspect: AuraAspects.Sword,
            radius: 6f,
            amountPerCell: 250f,
            density: 2.2f);

        Assert.Equal(AuraAspects.Sword, spawned.Aspect);
        Assert.True(spawned.CellsInfused > 1);

        var foundation = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FoundObserver",
            Stage = "Foundation",
            ZoneId = "StartingValley_Center",
            X = 202f,
            Y = 202f
        };
        var copper = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CopperObserver",
            Stage = "Copper",
            ZoneId = "StartingValley_Center",
            X = 202f,
            Y = 202f
        };

        engine.EnterWorld("conn-fo", foundation);
        engine.EnterWorld("conn-co", copper);
        engine.StepOnce();

        var foundSnap = engine.BuildWorldSnapshotForConnection("conn-fo")!;
        Assert.Null(foundSnap.AuraCells);
        Assert.Null(foundSnap.SelfCore!.PerceivedAmbientAmount);

        var copperSnap = engine.BuildWorldSnapshotForConnection("conn-co")!;
        Assert.NotNull(copperSnap.AuraCells);
        Assert.Contains(copperSnap.AuraCells!, c => c.Aspect == AuraAspects.Sword && c.Amount >= 200f && c.Density >= 2.0f);
        Assert.Equal(AuraAspects.Sword, copperSnap.SelfCore!.PerceivedAmbientAspect);
        Assert.True(copperSnap.SelfCore.PerceivedAmbientAmount >= 200f);
    }

    [Fact]
    public void SplitCore_LockedToFoundationAndCopper_Splits4040With20Lost_AndPreservesDensity()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var copperArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "TwinStarCopper",
            Stage = "Copper",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 100f,
            MadraMax = 100f,
            CoreDensity = 145f,
            CoreSplitRetentionRatio = 0.40f,
            ZoneId = "StartingValley_Center"
        };

        var ironArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "IronLocked",
            Stage = "Iron",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 100f,
            MadraMax = 100f,
            CoreDensity = 220f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-twin", copperArtist);
        engine.EnterWorld("conn-iron", ironArtist);

        // Iron stage cannot split cores.
        Assert.False(engine.TrySplitActiveCore("conn-iron", out _, out _));

        // Copper stage splits 40/40 (20% lost) while preserving full 145 CoreDensity on BOTH cores.
        Assert.True(engine.TrySplitActiveCore("conn-twin", out var updated, out _));
        Assert.NotNull(updated);
        Assert.Equal(2, updated!.Cores.Count);
        Assert.Equal(40f, updated.Cores[0].MadraMax, 1);
        Assert.Equal(40f, updated.Cores[1].MadraMax, 1);
        Assert.Equal(40f, updated.Cores[0].MadraCurrent, 1);
        Assert.Equal(40f, updated.Cores[1].MadraCurrent, 1);
        Assert.Equal(145f, updated.Cores[0].CoreDensity, 1);
        Assert.Equal(145f, updated.Cores[1].CoreDensity, 1);

        // Attempting a second split immediately fails because 40 < MinMadraMaxToSplit (60).
        Assert.False(engine.TrySplitActiveCore("conn-twin", out _, out _));
    }

    [Fact]
    public void SwitchCore_RapidSuccessionAppliesAdjustableStrain_WhileCalmSwitchIsFree()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var twin = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CoreSwapper",
            Stage = "Foundation",
            MadraCurrent = 100f,
            MadraMax = 100f,
            CoreSwitchStrainCost = 20f,
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-swap", twin);
        Assert.True(engine.TrySplitActiveCore("conn-swap", out var split, out _));
        var core1Id = split!.Cores[0].Id;
        var core2Id = split.Cores[1].Id;

        // Rest 8 seconds (240 ticks at 3.5/s recovery) so 25% split strain and switch window clear completely.
        for (var i = 0; i < 240; i++) engine.StepOnce();
        engine.TryGetCharacterState("conn-swap", out var rested);
        Assert.Equal(0f, rested!.ChannelHeat);

        // Calm switch after resting -> 0 strain.
        Assert.True(engine.TrySelectCore("conn-swap", core2Id, out _));
        engine.TryGetCharacterState("conn-swap", out var afterCalmSwitch);
        Assert.Equal(core2Id, afterCalmSwitch!.ActiveCoreId);
        Assert.Equal(0f, afterCalmSwitch.ChannelHeat);

        // Rapid switch immediately back to Core 1 -> applies adjustable CoreSwitchStrainCost (~20).
        Assert.True(engine.TrySelectCore("conn-swap", core1Id, out _));
        engine.TryGetCharacterState("conn-swap", out var afterRapidSwitch);
        Assert.Equal(core1Id, afterRapidSwitch!.ActiveCoreId);
        Assert.InRange(afterRapidSwitch.ChannelHeat, 18f, 22f);
    }

    [Fact]
    public void CyclingTechniques_ApplyDistinctBonusesAndTradeoffs()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Separate rich Fire fields for each technique so they don't compete for the same cell.
        engine.SpawnAdminAuraField("StartingValley_Center", 302f, 302f, AuraAspects.Fire, 3f, 400f, 1.2f); // Balanced
        engine.SpawnAdminAuraField("StartingValley_Center", 342f, 302f, AuraAspects.Fire, 3f, 400f, 1.2f); // Wellspring
        engine.SpawnAdminAuraField("StartingValley_Center", 382f, 302f, AuraAspects.Fire, 3f, 400f, 1.2f); // PurificationWheel
        engine.SpawnAdminAuraField("StartingValley_Center", 422f, 302f, AuraAspects.Fire, 3f, 400f, 1.2f); // RavenousDraw
        engine.SpawnAdminAuraField("StartingValley_Center", 462f, 302f, AuraAspects.Fire, 3f, 400f, 1.2f); // StillWater

        PlayerCharacter MakeArtist(string name, float x, float startMadra) => new()
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = name,
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = startMadra,
            MadraMax = 100f,
            MadraRegenRate = 1.4f,
            ZoneId = "StartingValley_Center",
            X = x,
            Y = 302f
        };

        engine.EnterWorld("c-bal", MakeArtist("Balanced", 302f, 20f));
        engine.EnterWorld("c-well", MakeArtist("Wellspring", 342f, 20f));
        engine.EnterWorld("c-wheel", MakeArtist("PurifWheel", 382f, 102f)); // Overcharging to compare MadraMax growth
        engine.EnterWorld("c-bal-oc", MakeArtist("BalancedOC", 302f, 102f));
        engine.EnterWorld("c-rav", MakeArtist("Ravenous", 422f, 20f));
        engine.EnterWorld("c-still", MakeArtist("StillWater", 462f, 20f));

        Assert.True(engine.TrySetCyclingTechnique("c-well", CyclingTechniques.Wellspring, null, out _));
        Assert.True(engine.TrySetCyclingTechnique("c-wheel", CyclingTechniques.PurificationWheel, null, out _));
        Assert.True(engine.TrySetCyclingTechnique("c-rav", CyclingTechniques.RavenousDraw, null, out _));
        Assert.True(engine.TrySetCyclingTechnique("c-still", CyclingTechniques.StillWater, null, out _));

        foreach (var conn in new[] { "c-bal", "c-well", "c-wheel", "c-bal-oc", "c-rav", "c-still" })
        {
            engine.SetCoreAction(conn, CoreAction.Cycle);
        }

        for (var i = 0; i < 300; i++) engine.StepOnce(); // 10 seconds

        engine.TryGetCharacterState("c-bal", out var bal);
        engine.TryGetCharacterState("c-well", out var well);
        engine.TryGetCharacterState("c-wheel", out var wheel);
        engine.TryGetCharacterState("c-bal-oc", out var balOc);
        engine.TryGetCharacterState("c-rav", out var rav);
        engine.TryGetCharacterState("c-still", out var still);

        // 1. Wellspring permanently boosts passive MadraRegenRate.
        Assert.True(well!.MadraRegenRate > 1.55f, $"Expected Wellspring to grow MadraRegenRate, got {well.MadraRegenRate}");

        // 2. Purification Wheel expands MadraMax faster than Balanced, at higher Channel Strain.
        Assert.True((wheel!.MadraMax - 100f) > (balOc!.MadraMax - 100f) * 1.8f);
        Assert.True(wheel.ChannelHeat > balOc.ChannelHeat * 1.4f);

        // 3. Ravenous Draw fills Madra faster while depleting ambient aura much faster than Balanced.
        Assert.True(rav!.MadraCurrent > bal!.MadraCurrent * 1.25f);
        var ravCellRemaining = engine.SampleAuraAt("StartingValley_Center", 422f, 302f).Amount;
        var stillCellRemaining = engine.SampleAuraAt("StartingValley_Center", 462f, 302f).Amount;
        Assert.True(ravCellRemaining < stillCellRemaining - 30f,
            $"Expected Ravenous Draw to drain area aura much faster (rav={ravCellRemaining}, still={stillCellRemaining}).");

        // 4. Still Water causes far less Channel Strain while filling slower than Balanced.
        Assert.True(still!.ChannelHeat < bal.ChannelHeat * 0.55f);
        Assert.True(still.MadraCurrent < bal.MadraCurrent);
    }

    [Fact]
    public void RefiningFilter_PurifiesMixedCore_AndIsolatesSingleAspectFromMixedAura()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Spawn a mixed Fire + Sword Vital Aura field (60% Fire / 40% Sword).
        var spawned = engine.SpawnAdminAuraField(
            "StartingValley_Center",
            x: 502f,
            y: 502f,
            aspect: AuraAspects.Fire,
            radius: 4f,
            amountPerCell: 400f,
            density: 1.5f,
            secondaryAspect: AuraAspects.Sword,
            secondaryRatio: 0.40f);
        Assert.Equal(AuraAspects.Sword, spawned.SecondaryAspect);

        // 1. Pure core cycling in mixed Fire+Sword field with RefiningFilter(Fire) absorbs ONLY Fire (0% Sword).
        var filterPure = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureFilter",
            CoreAspect = AuraAspects.Pure,
            ZoneId = "StartingValley_Center",
            X = 502f,
            Y = 502f
        };

        // 2. Pure core cycling in the same mixed field with AspectImprint absorbs BOTH Fire and Sword into a hybrid mix.
        var imprintPure = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureImprint",
            CoreAspect = AuraAspects.Pure,
            ZoneId = "StartingValley_Center",
            X = 502f,
            Y = 502f
        };

        // 3. Already-mixed 60% Fire / 40% Sword core using RefiningFilter(Fire) purifies toward 100% Fire.
        var mixedCoreId = Guid.NewGuid();
        var mixedArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "HybridPurifier",
            ActiveCoreId = mixedCoreId,
            ZoneId = "StartingValley_Center",
            X = 502f,
            Y = 502f,
            Cores =
            [
                new PlayerCore
                {
                    Id = mixedCoreId,
                    Name = "Primary Core",
                    AspectCompositionJson = """{"Fire":0.6,"Sword":0.4}""",
                    ActiveCyclingTechnique = CyclingTechniques.RefiningFilter,
                    TargetPurifyAspect = AuraAspects.Fire,
                    MadraCurrent = 40f,
                    MadraMax = 100f
                }
            ]
        };

        engine.EnterWorld("conn-fp", filterPure);
        engine.EnterWorld("conn-ip", imprintPure);
        engine.EnterWorld("conn-mp", mixedArtist);

        Assert.True(engine.TrySetCyclingTechnique("conn-fp", CyclingTechniques.RefiningFilter, AuraAspects.Fire, out _));
        Assert.True(engine.TrySetCyclingTechnique("conn-ip", CyclingTechniques.AspectImprint, null, out _));

        engine.SetCoreAction("conn-fp", CoreAction.Cycle);
        engine.SetCoreAction("conn-ip", CoreAction.Cycle);
        engine.SetCoreAction("conn-mp", CoreAction.Cycle);

        for (var i = 0; i < 150; i++) engine.StepOnce(); // 5 seconds

        engine.TryGetCharacterState("conn-fp", out var fpState);
        engine.TryGetCharacterState("conn-ip", out var ipState);
        engine.TryGetCharacterState("conn-mp", out var mpState);

        var fpMix = CoreAspectMix.Parse(fpState!.EnsureActiveCore().AspectCompositionJson);
        var ipMix = CoreAspectMix.Parse(ipState!.EnsureActiveCore().AspectCompositionJson);
        var mpMix = CoreAspectMix.Parse(mpState!.EnsureActiveCore().AspectCompositionJson);

        Assert.True(CoreAspectMix.GetWeight(fpMix, AuraAspects.Fire) > 0.15f, "Expected RefiningFilter to draw Fire.");
        Assert.Equal(0f, CoreAspectMix.GetWeight(fpMix, AuraAspects.Sword));

        Assert.True(CoreAspectMix.GetWeight(ipMix, AuraAspects.Fire) > 0.25f, "Expected AspectImprint to rapidly absorb Fire.");
        Assert.True(CoreAspectMix.GetWeight(ipMix, AuraAspects.Sword) > 0.15f, "Expected AspectImprint to also blend Sword from mixed aura.");

        Assert.True(CoreAspectMix.GetWeight(mpMix, AuraAspects.Fire) > 0.85f,
            $"Expected RefiningFilter to purify mixed core toward Fire, got {mpState.EnsureActiveCore().GetAspectSummary()}");
    }

    [Fact]
    public void NoPureVitalAura_ExistsInWorld_PureCoresGenerateInternally_AndDilutedMixActsLikeWater()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // 1. Admin spawn rejects Pure Vital Aura (does not exist in the world).
        Assert.Throws<ArgumentException>(() =>
            engine.SpawnAdminAuraField("StartingValley_Center", 0f, 0f, AuraAspects.Pure, 6f, 200f, 1.0f));

        // 2. Pure Striker cast releases ZERO Vital Aura into the world (Pure dissipates cleanly).
        var pureArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureInternal",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 100f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = -2f,
            Y = 2f // Dry ground
        };
        engine.EnterWorld("conn-pi", pureArtist);
        Assert.True(engine.TryCastStriker("conn-pi", out _, out _));
        Assert.Equal(0f, engine.SampleAuraAt("StartingValley_Center", -2f, 2f).Amount);
        Assert.Equal(0f, engine.SampleAuraAt("StartingValley_Center", -2f, 5.5f).Amount);

        // 3. Pure core on dry ground generates Pure Madra internally & expands capacity via Purification Wheel.
        var pureWheel = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PureWheel",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 102f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = -2f,
            Y = 2f
        };
        engine.EnterWorld("conn-pw", pureWheel);
        Assert.True(engine.TrySetCyclingTechnique("conn-pw", CyclingTechniques.PurificationWheel, null, out _));
        engine.SetCoreAction("conn-pw", CoreAction.Cycle);
        for (var i = 0; i < 120; i++) engine.StepOnce(); // 4 seconds

        var wheelSnap = engine.BuildWorldSnapshotForConnection("conn-pw")!.SelfCore!;
        Assert.Equal("Internal", wheelSnap.AuraResonanceStatus);
        Assert.True(wheelSnap.MadraMax > 101.5f, "Expected Pure core to stretch capacity internally with Purification Wheel.");

        // 4. Inside a mixed core (60% Fire / 40% Pure), Pure acts like water: effective aspect is Fire,
        // potency is diluted (< 100%), and Fire Flame range scales with potency.
        var dilutedCoreId = Guid.NewGuid();
        var dilutedFire = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "DilutedFire",
            ActiveCoreId = dilutedCoreId,
            ZoneId = "StartingValley_Center",
            X = -2f,
            Y = 2f,
            Cores =
            [
                new PlayerCore
                {
                    Id = dilutedCoreId,
                    Name = "Primary Core",
                    AspectCompositionJson = """{"Fire":0.6,"Pure":0.4}""",
                    MadraCurrent = 60f,
                    MadraMax = 100f
                }
            ]
        };
        var fullFire = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FullFire",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 60f,
            MadraMax = 100f,
            ZoneId = "StartingValley_Center",
            X = -2f,
            Y = 2f
        };
        engine.EnterWorld("conn-df", dilutedFire);
        engine.EnterWorld("conn-ff", fullFire);

        var dfSnap = engine.BuildWorldSnapshotForConnection("conn-df")!.SelfCore!;
        Assert.Equal(AuraAspects.Fire, dfSnap.CoreAspect);
        Assert.True(dfSnap.AspectPotency < 90f, $"Expected 40% Pure dilution to reduce potency, got {dfSnap.AspectPotency}%");

        Assert.True(engine.TryCastStriker("conn-df", out var dilutedFx, out _));
        Assert.True(engine.TryCastStriker("conn-ff", out var fullFx, out _));
        Assert.Equal(AuraAspects.Fire, dilutedFx!.Aspect);
        Assert.Equal("Flame", dilutedFx.Style);
        Assert.True(dilutedFx.Range < fullFx!.Range);
    }

    [Fact]
    public void TargetAspectRatio_SpeedsUpMovingTowardGoal_AndSlowsMovingAway_WhileStillAllowingOverride()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        // Spawn two ample Fire fields.
        engine.SpawnAdminAuraField("StartingValley_Center", 702f, 702f, AuraAspects.Fire, 3f, 500f, 1.2f);
        engine.SpawnAdminAuraField("StartingValley_Center", 742f, 702f, AuraAspects.Fire, 3f, 500f, 1.2f);

        // 1. Validate opposite target ratio rejection (Fire + Water).
        var validationChar = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "GoalValidator",
            ZoneId = "StartingValley_Center"
        };
        engine.EnterWorld("conn-val", validationChar);
        Assert.False(engine.TrySetCoreTargetRatio("conn-val", new Dictionary<string, float>
        {
            [AuraAspects.Fire] = 0.5f,
            [AuraAspects.Water] = 0.5f
        }, out _));

        // 2. Moving TOWARD goal: Pure core with goal 60% Fire / 40% Sword climbs toward Fire faster than freeform Pure core.
        var goalClimber = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "GoalClimber",
            CoreAspect = AuraAspects.Pure,
            ZoneId = "StartingValley_Center",
            X = 702f,
            Y = 702f
        };
        var freeClimber = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FreeClimber",
            CoreAspect = AuraAspects.Pure,
            ZoneId = "StartingValley_Center",
            X = 742f,
            Y = 702f
        };

        engine.EnterWorld("conn-gc", goalClimber);
        engine.EnterWorld("conn-fc", freeClimber);
        Assert.True(engine.TrySetCoreTargetRatio("conn-gc", new Dictionary<string, float>
        {
            [AuraAspects.Fire] = 0.60f,
            [AuraAspects.Sword] = 0.40f
        }, out _));

        engine.SetCoreAction("conn-gc", CoreAction.Cycle);
        engine.SetCoreAction("conn-fc", CoreAction.Cycle);
        for (var i = 0; i < 45; i++) engine.StepOnce(); // 1.5s

        engine.TryGetCharacterState("conn-gc", out var gcAfter);
        engine.TryGetCharacterState("conn-fc", out var fcAfter);
        var gcFire = CoreAspectMix.GetWeight(CoreAspectMix.Parse(gcAfter!.EnsureActiveCore().AspectCompositionJson), AuraAspects.Fire);
        var fcFire = CoreAspectMix.GetWeight(CoreAspectMix.Parse(fcAfter!.EnsureActiveCore().AspectCompositionJson), AuraAspects.Fire);
        Assert.True(gcFire > fcFire * 1.4f,
            $"Expected core moving toward its Fire goal ({gcFire:F3}) to blend faster than freeform ({fcFire:F3}).");

        // 3. Moving AWAY / overshooting goal: already at 60% Fire / 40% Sword, cycling Fire resists overshooting
        //    (much slower than freeform), YET still moves past 60% (doable!).
        var goalAnchorCoreId = Guid.NewGuid();
        var goalAnchor = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "GoalAnchor",
            ActiveCoreId = goalAnchorCoreId,
            ZoneId = "StartingValley_Center",
            X = 702f,
            Y = 702f,
            Cores =
            [
                new PlayerCore
                {
                    Id = goalAnchorCoreId,
                    AspectCompositionJson = """{"Fire":0.6,"Sword":0.4}""",
                    TargetAspectRatioJson = """{"Fire":0.6,"Sword":0.4}""",
                    MadraCurrent = 20f,
                    MadraMax = 100f
                }
            ]
        };
        var freeAnchorCoreId = Guid.NewGuid();
        var freeAnchor = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "FreeAnchor",
            ActiveCoreId = freeAnchorCoreId,
            ZoneId = "StartingValley_Center",
            X = 742f,
            Y = 702f,
            Cores =
            [
                new PlayerCore
                {
                    Id = freeAnchorCoreId,
                    AspectCompositionJson = """{"Fire":0.6,"Sword":0.4}""",
                    MadraCurrent = 20f,
                    MadraMax = 100f
                }
            ]
        };

        engine.EnterWorld("conn-ga", goalAnchor);
        engine.EnterWorld("conn-fa", freeAnchor);
        engine.SetCoreAction("conn-ga", CoreAction.Cycle);
        engine.SetCoreAction("conn-fa", CoreAction.Cycle);
        for (var i = 0; i < 60; i++) engine.StepOnce(); // 2s

        engine.TryGetCharacterState("conn-ga", out var gaAfter);
        engine.TryGetCharacterState("conn-fa", out var faAfter);
        var gaFire = CoreAspectMix.GetWeight(CoreAspectMix.Parse(gaAfter!.EnsureActiveCore().AspectCompositionJson), AuraAspects.Fire);
        var faFire = CoreAspectMix.GetWeight(CoreAspectMix.Parse(faAfter!.EnsureActiveCore().AspectCompositionJson), AuraAspects.Fire);

        Assert.True(gaFire > 0.605f, $"Expected deliberate cycling to still be able to push past goal (got {gaFire:F3}).");
        Assert.True((gaFire - 0.60f) < (faFire - 0.60f) * 0.45f,
            $"Expected overshooting target ratio ({gaFire - 0.60f:F3}) to be much slower than freeform ({faFire - 0.60f:F3}).");
    }

    [Fact]
    public void ManualCycling_ContractedCircleDrivesFocus_AndCompletesCirculatoryLoops()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);

        var artist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "ManualFocuser",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 80f,
            MadraMax = 100f,
            CoreDensity = 0f,
            ResonanceSeed = 6, // 60 BPM -> 1.0 beat/sec (every 30 ticks)
            ZoneId = "StartingValley_Center"
        };

        engine.EnterWorld("conn-mf", artist);

        // Contract inward tightly (r <= 0.36) and feather Pressure inside Focus's sweet spot (65–90%) with rhythmic Breath!
        Assert.True(engine.SetCyclingControl("conn-mf", new CyclingControlInput(Pressure: true, FlowDirection: 1, RadialDir: -1)));
        engine.TriggerBreathPulse("conn-mf");
        var lastBeatTick = 0;

        for (var i = 1; i <= 90; i++) // 3 seconds
        {
            // Feather Pressure: hold while below 80%, release above 80% so we stay right in Focus's green sweet spot.
            var cur = engine.BuildWorldSnapshotForConnection("conn-mf")!.SelfCore!.CyclingFlow!;
            var shouldPress = cur.PressureLevel < 0.80f;
            engine.SetCyclingControl("conn-mf", new CyclingControlInput(Pressure: shouldPress, FlowDirection: 0, RadialDir: -1));

            // Fire Breath once per beat peak (never double-tapping inside cooldown).
            if (i - lastBeatTick >= 20 && (cur.BreathPhase < 0.06f || cur.BreathPhase > 0.94f))
            {
                engine.TriggerBreathPulse("conn-mf");
                lastBeatTick = i;
            }
            engine.StepOnce();
        }

        var snap = engine.BuildWorldSnapshotForConnection("conn-mf")!.SelfCore!;
        Assert.NotNull(snap.CyclingFlow);
        Assert.Equal("Focus", snap.CyclingFlow!.DetectedPattern);
        Assert.True(snap.CyclingFlow.CompletedLoops >= 1, $"Expected at least 1 completed circulatory loop, got {snap.CyclingFlow.CompletedLoops}");
        Assert.True(snap.CyclingFlow.FlowQuality > 0.6f, $"Expected strong FlowQuality, got {snap.CyclingFlow.FlowQuality}");
        Assert.True(snap.CoreDensity > 0.25f, $"Expected tight contracted circle to compress Madra into CoreDensity, got {snap.CoreDensity}");
    }

    [Fact]
    public void ManualCycling_ExpandContractPumpDrivesRavenousDraw_AndCCWInnerGrindDrivesPurificationWheel()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        engine.SpawnAdminAuraField("StartingValley_Center", 802f, 802f, AuraAspects.Fire, 4f, 500f, 1.4f);

        // 1. Expand -> Contract pump on Ravenous' preferred CCW detects RavenousDraw and pulls Fire aura!
        var pumper = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "AuraPumper",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 15f,
            MadraMax = 100f,
            ResonanceSeed = 2, // 0 personal BPM offset
            ZoneId = "StartingValley_Center",
            X = 802f,
            Y = 802f
        };
        engine.EnterWorld("conn-pump", pumper);
        Assert.True(engine.TrySetCyclingTechnique("conn-pump", CyclingTechniques.RavenousDraw, null, out _));

        engine.SetCyclingControl("conn-pump", new CyclingControlInput(Pressure: true, FlowDirection: -1, RadialDir: 1));
        engine.TriggerBreathPulse("conn-pump");
        for (var i = 0; i < 30; i++) engine.StepOnce();

        engine.SetCyclingControl("conn-pump", new CyclingControlInput(Pressure: true, FlowDirection: -1, RadialDir: -1));
        engine.TriggerBreathPulse("conn-pump");
        for (var i = 0; i < 35; i++) engine.StepOnce();

        // Hold mid-radius briefly — must stay Ravenous (not steal to Wheel/Filter just because CCW).
        engine.SetCyclingControl("conn-pump", new CyclingControlInput(Pressure: false, FlowDirection: -1, RadialDir: 0));
        for (var i = 0; i < 15; i++) engine.StepOnce();

        var pumpSnap = engine.BuildWorldSnapshotForConnection("conn-pump")!.SelfCore!;
        Assert.Equal(CyclingTechniques.RavenousDraw, pumpSnap.CyclingFlow!.DetectedPattern);
        Assert.Equal(CyclingTechniques.RavenousDraw, pumpSnap.ActiveCyclingTechnique);
        Assert.Equal(-1, pumpSnap.CyclingFlow.FlowDirection);
        Assert.True(pumpSnap.CyclingFlow.BreathBpm > 72f, $"Expected frantic RavenousDraw breath tempo, got {pumpSnap.CyclingFlow.BreathBpm}");
        Assert.True(pumpSnap.MadraCurrent > 22f, $"Expected RavenousDraw pump to pull Madra rapidly, got {pumpSnap.MadraCurrent}");
        Assert.True(pumpSnap.CyclingFlow.FlowQuality > 0.2f, $"Expected CCW Ravenous to score positively, got {pumpSnap.CyclingFlow.FlowQuality}");

        // 2. Toggle direction to CCW -> Breath ALWAYS pulses CCW (never CW), and inner-mid grind detects
        //    PurificationWheel with a very slow breath tempo (~18 BPM) and remembers it as last-used cycling.
        var grinder = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "WheelGrinder",
            CoreAspect = AuraAspects.Pure,
            MadraCurrent = 102f,
            MadraMax = 100f,
            ResonanceSeed = 2, // 0 personal BPM offset
            ZoneId = "StartingValley_Center"
        };
        engine.EnterWorld("conn-grind", grinder);

        var flipped = engine.ToggleCyclingDirection("conn-grind");
        Assert.Equal(-1, flipped!.FlowDirection);

        // Breath while toggled CCW must push angular velocity NEGATIVE (counter-clockwise!).
        var beatSnap = engine.TriggerBreathPulse("conn-grind");
        Assert.Equal("Perfect!", beatSnap!.LastBreathRating);
        Assert.True(beatSnap.AngularVelocity < -1f, $"Expected Breath to push CCW when FlowDirection=-1, got {beatSnap.AngularVelocity}");

        // Hold Pressure to build intensity up into PurificationWheel's sweet spot (72–94%), then verify decay when released.
        engine.SetCyclingControl("conn-grind", new CyclingControlInput(Pressure: true, FlowDirection: 0, RadialDir: 0));
        for (var i = 0; i < 75; i++) engine.StepOnce(); // 2.5s -> pressure high, BPM smoothly slows toward 18 BPM

        var grindSnap = engine.BuildWorldSnapshotForConnection("conn-grind")!.SelfCore!;
        Assert.Equal(CyclingTechniques.PurificationWheel, grindSnap.CyclingFlow!.DetectedPattern);
        Assert.Equal(CyclingTechniques.PurificationWheel, grindSnap.ActiveCyclingTechnique);
        Assert.True(grindSnap.CyclingFlow.BreathBpm < 24f, $"Expected very slow PurificationWheel breath tempo, got {grindSnap.CyclingFlow.BreathBpm}");
        Assert.True(grindSnap.CyclingFlow.PressureLevel > 0.70f);
        Assert.True(grindSnap.MadraMax > 101f, $"Expected manual PurificationWheel grind to expand MadraMax, got {grindSnap.MadraMax}");

        // Releasing Pressure causes the vertical intensity gauge to decay smoothly.
        var peakPressure = grindSnap.CyclingFlow.PressureLevel;
        engine.SetCyclingControl("conn-grind", new CyclingControlInput(Pressure: false, FlowDirection: 0, RadialDir: 0));
        for (var i = 0; i < 30; i++) engine.StepOnce();
        var decayedSnap = engine.BuildWorldSnapshotForConnection("conn-grind")!.SelfCore!;
        Assert.True(decayedSnap.CyclingFlow!.PressureLevel < peakPressure - 0.25f,
            $"Expected pressure to decay when released (peak={peakPressure}, after={decayedSnap.CyclingFlow.PressureLevel}).");
    }

    [Fact]
    public void SwitchingCyclingTechnique_UpdatesBreathTimerImmediately_AndExternalCycleUsesLastUsedTechnique()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        var artist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "TempoSwitcher",
            CoreAspect = AuraAspects.Pure,
            ResonanceSeed = 2, // 0 personal BPM offset
            ZoneId = "StartingValley_Center"
        };
        engine.EnterWorld("conn-ts", artist);

        // Selecting PurificationWheel immediately slows Breath tempo to 18 BPM and moves Pressure zone to 72–94%.
        Assert.True(engine.TrySetCyclingTechnique("conn-ts", CyclingTechniques.PurificationWheel, null, out _));
        var wheelSnap = engine.BuildWorldSnapshotForConnection("conn-ts")!.SelfCore!;
        Assert.Equal(CyclingTechniques.PurificationWheel, wheelSnap.ActiveCyclingTechnique);
        Assert.Equal(18f, wheelSnap.CyclingFlow!.BreathBpm);
        Assert.InRange(wheelSnap.CyclingFlow.TargetPressureMin, 0.70f, 0.74f);

        // Switching to RavenousDraw immediately speeds Breath tempo up to 84 BPM and flips to CCW straw pull!
        Assert.True(engine.TrySetCyclingTechnique("conn-ts", CyclingTechniques.RavenousDraw, null, out _));
        var ravSnap = engine.BuildWorldSnapshotForConnection("conn-ts")!.SelfCore!;
        Assert.Equal(CyclingTechniques.RavenousDraw, ravSnap.ActiveCyclingTechnique);
        Assert.Equal(84f, ravSnap.CyclingFlow!.BreathBpm);
        Assert.Equal(-1, ravSnap.CyclingFlow.FlowDirection);

        // Selecting Focus updates the guide/breath timer (44 BPM) WITHOUT overwriting the last-used Cycle technique!
        Assert.True(engine.TrySetCyclingTechnique("conn-ts", "Focus", null, out _));
        var focusSnap = engine.BuildWorldSnapshotForConnection("conn-ts")!.SelfCore!;
        Assert.Equal("Focus", focusSnap.CyclingFlow!.DetectedPattern);
        Assert.Equal(44f, focusSnap.CyclingFlow.BreathBpm);
        Assert.Equal(CyclingTechniques.RavenousDraw, focusSnap.ActiveCyclingTechnique);
    }

    [Fact]
    public void DryGroundInternalCycling_GrowsAspectedCoreCapacityAndRegen_SlowerThanWithAura()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        engine.SpawnAdminAuraField("StartingValley_Center", 902f, 902f, AuraAspects.Fire, 4f, 1500f, 1.5f);

        // 1. Aspected Fire core on completely dry ground (zero aura) at 50/100 Madra using PurificationWheel:
        //    still expands MadraMax and slowly strengthens MadraRegenRate internally (like Lindon!).
        var dryArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "DryGrinder",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 60f,
            MadraMax = 100f,
            MadraRegenRate = 0.18f,
            ZoneId = "StartingValley_Center",
            X = 0f,
            Y = 0f // Dry center ground (no ambient aura)
        };

        // 2. Identical Fire core overcharging inside rich Fire Vital Aura: grows MadraMax much faster!
        var auraArtist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "AuraGrinder",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 105f,
            MadraMax = 100f,
            MadraRegenRate = 0.18f,
            ZoneId = "StartingValley_Center",
            X = 902f,
            Y = 902f
        };

        Assert.Equal(0f, engine.SampleAuraAt("StartingValley_Center", 0f, 0f).Amount);

        engine.EnterWorld("conn-dry", dryArtist);
        engine.EnterWorld("conn-aura", auraArtist);
        Assert.True(engine.TrySetCyclingTechnique("conn-dry", CyclingTechniques.PurificationWheel, null, out _));
        Assert.True(engine.TrySetCyclingTechnique("conn-aura", CyclingTechniques.PurificationWheel, null, out _));
        engine.SetCoreAction("conn-dry", CoreAction.Cycle);
        engine.SetCoreAction("conn-aura", CoreAction.Cycle);

        for (var i = 0; i < 150; i++) engine.StepOnce(); // 5 seconds

        engine.TryGetCharacterState("conn-dry", out var dryAfter);
        engine.TryGetCharacterState("conn-aura", out var auraAfter);

        var dryMaxGain = dryAfter!.MadraMax - 100f;
        var auraMaxGain = auraAfter!.MadraMax - 100f;

        Assert.True(dryMaxGain > 0.3f, $"Expected dry-ground PurificationWheel to stretch MadraMax internally, got +{dryMaxGain:F3}");
        Assert.True(dryAfter.MadraRegenRate > 0.185f, $"Expected dry-ground cycling to slowly strengthen passive regen, got {dryAfter.MadraRegenRate:F4}");
        Assert.True(auraMaxGain > dryMaxGain * 2.5f,
            $"Expected aura-assisted overcharging (+{auraMaxGain:F3}) to stretch MadraMax much faster than dry ground (+{dryMaxGain:F3}).");
    }

    [Fact]
    public void SeededSqlAuraSources_HaveLargeReservoirs_AndEmptyFieldHasNoHardcodedAura()
    {
        var field = new VitalAuraField();

        // With no SQL sources loaded, VitalAuraField contains zero hardcoded world aura.
        Assert.Empty(field.SampleNeighborhood("StartingValley_Center", new ChunkCoord(1, 1), radius: 0));

        // Once SQL starter sources are loaded, reservoirs are substantial (>= 1000 peak).
        field.LoadSources(VitalAuraField.BuildStarterValleySources("StartingValley_Center"));
        var fireSource = field.SampleAt("StartingValley_Center", 11f, 6f);
        Assert.True(fireSource.Amount >= 1000f, $"Expected Fire aura source reservoir >= 1000, got {fireSource.Amount:F1}");

        var cells = field.SampleNeighborhood("StartingValley_Center", new ChunkCoord(0, 0), radius: 1);
        Assert.NotEmpty(cells);
        Assert.True(cells.Max(c => c.Amount) >= 1000f);
    }

    [Fact]
    public void RavenousDraw_AndAspectImprint_HaveDistinctBreathTempoAndPressureBands()
    {
        var (ravBpm, ravMin, ravMax) = CyclingCirculator.GetPatternTargets(CyclingTechniques.RavenousDraw);
        var (impBpm, impMin, impMax) = CyclingCirculator.GetPatternTargets(CyclingTechniques.AspectImprint);

        Assert.True(ravBpm >= 80f, $"Expected RavenousDraw frantic tempo, got {ravBpm}");
        Assert.True(impBpm <= 32f, $"Expected AspectImprint slow soak tempo, got {impBpm}");
        Assert.True(ravBpm - impBpm >= 40f, "Ravenous and Aspect tempos should feel clearly distinct.");
        Assert.True(ravMin > impMax, "Ravenous pressure band should sit above Aspect soak band.");

        var engine = new TickEngine(tickRatePerSecond: 30);
        var artist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "PathComparer",
            CoreAspect = AuraAspects.Pure,
            ResonanceSeed = 2,
            ZoneId = "StartingValley_Center"
        };
        engine.EnterWorld("conn-path", artist);

        Assert.True(engine.TrySetCyclingTechnique("conn-path", CyclingTechniques.AspectImprint, null, out _));
        var imprint = engine.BuildWorldSnapshotForConnection("conn-path")!.SelfCore!;
        Assert.Equal(28f, imprint.CyclingFlow!.BreathBpm);
        Assert.InRange(imprint.CyclingFlow.TargetPressureMin, 0.28f, 0.34f);

        Assert.True(engine.TrySetCyclingTechnique("conn-path", CyclingTechniques.RavenousDraw, null, out _));
        var ravenous = engine.BuildWorldSnapshotForConnection("conn-path")!.SelfCore!;
        Assert.Equal(84f, ravenous.CyclingFlow!.BreathBpm);
        Assert.InRange(ravenous.CyclingFlow.TargetPressureMin, 0.70f, 0.76f);
        Assert.Equal(-1, CyclingCirculator.GetPreferredFlowDirection(CyclingTechniques.RavenousDraw));
        Assert.Equal(1, CyclingCirculator.GetPreferredFlowDirection(CyclingTechniques.AspectImprint));
    }

    [Fact]
    public void RavenousDraw_CcwPreferred_DoesNotGetStolenByWheelFilterClassification()
    {
        var engine = new TickEngine(tickRatePerSecond: 30);
        engine.SpawnAdminAuraField("StartingValley_Center", 820f, 820f, AuraAspects.Fire, 3f, 400f, 1.2f);
        var artist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "CcwRavenous",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 20f,
            MadraMax = 100f,
            ResonanceSeed = 2,
            ZoneId = "StartingValley_Center",
            X = 820f,
            Y = 820f
        };
        engine.EnterWorld("conn-ccw-rav", artist);
        Assert.True(engine.TrySetCyclingTechnique("conn-ccw-rav", CyclingTechniques.RavenousDraw, null, out _));

        // Pump Expand↔Contract on preferred CCW.
        engine.SetCyclingControl("conn-ccw-rav", new CyclingControlInput(true, -1, 1));
        for (var i = 0; i < 25; i++) engine.StepOnce();
        engine.SetCyclingControl("conn-ccw-rav", new CyclingControlInput(true, -1, -1));
        for (var i = 0; i < 25; i++) engine.StepOnce();
        // Pause radial while still CCW — old classifier would re-label this as Wheel/Filter.
        engine.SetCyclingControl("conn-ccw-rav", new CyclingControlInput(true, -1, 0));
        for (var i = 0; i < 20; i++) engine.StepOnce();

        var snap = engine.BuildWorldSnapshotForConnection("conn-ccw-rav")!.SelfCore!;
        Assert.Equal(CyclingTechniques.RavenousDraw, snap.CyclingFlow!.DetectedPattern);
        Assert.Equal(CyclingTechniques.RavenousDraw, snap.ActiveCyclingTechnique);
        Assert.Equal(-1, snap.CyclingFlow.FlowDirection);
        Assert.True(snap.CyclingFlow.BreathBpm > 64f, $"Expected Ravenous tempo while CCW, got {snap.CyclingFlow.BreathBpm}");
        Assert.True(snap.CyclingFlow.FlowQuality > 0.15f, $"Expected preferred-dir scoring, got {snap.CyclingFlow.FlowQuality}");
    }

    [Fact]
    public void RavenousDraw_Selected_CcwOuterOrbit_IsNotRefiningFilter()
    {
        // Regression: "thinks it's Reiner's filter instead of ravenous"
        // Ravenous pumps on the outer ring while CCW — free discovery used to map that to RefiningFilter.
        var engine = new TickEngine(tickRatePerSecond: 30);
        engine.SpawnAdminAuraField("StartingValley_Center", 830f, 830f, AuraAspects.Fire, 3f, 400f, 1.2f);
        var artist = new PlayerCharacter
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            Name = "NotFilter",
            CoreAspect = AuraAspects.Fire,
            MadraCurrent = 25f,
            MadraMax = 100f,
            ResonanceSeed = 2,
            ZoneId = "StartingValley_Center",
            X = 830f,
            Y = 830f
        };
        engine.EnterWorld("conn-not-filter", artist);
        Assert.True(engine.TrySetCyclingTechnique("conn-not-filter", CyclingTechniques.RavenousDraw, null, out _));

        // Expand to outer ring (Filter territory under the old CCW rule) and hold pressure CCW — no pump required.
        engine.SetCyclingControl("conn-not-filter", new CyclingControlInput(true, -1, 1));
        for (var i = 0; i < 55; i++) engine.StepOnce();
        engine.SetCyclingControl("conn-not-filter", new CyclingControlInput(true, -1, 0));
        for (var i = 0; i < 30; i++) engine.StepOnce();

        var snap = engine.BuildWorldSnapshotForConnection("conn-not-filter")!.SelfCore!;
        Assert.True(snap.CyclingFlow!.StreamRadius >= 0.58f,
            $"Expected outer orbit (Filter false-positive zone), got r={snap.CyclingFlow.StreamRadius}");
        Assert.Equal(-1, snap.CyclingFlow.FlowDirection);
        Assert.Equal(CyclingTechniques.RavenousDraw, snap.CyclingFlow.DetectedPattern);
        Assert.Equal(CyclingTechniques.RavenousDraw, snap.ActiveCyclingTechnique);
        Assert.NotEqual(CyclingTechniques.RefiningFilter, snap.CyclingFlow.DetectedPattern);
        Assert.NotEqual(CyclingTechniques.RefiningFilter, snap.ActiveCyclingTechnique);
        Assert.True(snap.CyclingFlow.BreathBpm > 64f, $"Expected Ravenous BPM, got {snap.CyclingFlow.BreathBpm}");
    }
}
