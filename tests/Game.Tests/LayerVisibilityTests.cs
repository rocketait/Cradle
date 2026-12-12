using Game.Core.Spatial;
using Xunit;

namespace Game.Tests;

public sealed class LayerVisibilityTests
{
    [Fact]
    public void CaveViewer_DoesNotSeeSurfaceChestsOrGroundDrops()
    {
        const float terrainZ = 0f;
        const float caveZ = -1f;
        const float surfaceZ = 0f;

        Assert.True(LayerVisibility.IsViewerUnderground(caveZ, terrainZ));

        // Closed cutaway (normal underground): surface items hidden.
        Assert.False(
            LayerVisibility.IsObjectVisible(surfaceZ, terrainZ, caveZ, terrainZ, upperLayerVisibility: 0f));
        Assert.False(
            LayerVisibility.IsObjectVisible(surfaceZ, terrainZ, caveZ, terrainZ, upperLayerVisibility: 0.02f));
    }

    [Fact]
    public void SurfaceViewer_StillSeesSurfaceChests()
    {
        const float terrainZ = 0f;
        const float surfaceZ = 0f;

        Assert.False(LayerVisibility.IsViewerUnderground(surfaceZ, terrainZ));
        Assert.True(
            LayerVisibility.IsObjectVisible(surfaceZ, terrainZ, surfaceZ, terrainZ, upperLayerVisibility: 0f));
        Assert.True(
            LayerVisibility.IsObjectVisible(surfaceZ, terrainZ, surfaceZ, terrainZ, upperLayerVisibility: 1f));
    }

    [Fact]
    public void OutdoorValleyViewer_StillSeesHillsideFlushChests()
    {
        // Absolute Z differs, but the chest sits flush on its own hillside — not a roof story.
        const float valleyZ = 0f;
        const float valleyTerrain = 0f;
        const float hillChestZ = 1.85f;
        const float hillTerrain = 1.85f;

        Assert.True(
            LayerVisibility.IsObjectVisible(
                hillChestZ,
                hillTerrain,
                valleyZ,
                valleyTerrain,
                upperLayerVisibility: 0f));
        Assert.True(
            LayerVisibility.IsOutdoorSurfaceFlush(hillChestZ, hillTerrain, valleyZ, valleyTerrain));
    }

    [Fact]
    public void OutdoorViewer_HidesTrueElevatedStoriesWhenCutawayClosed()
    {
        const float viewerZ = 0f;
        const float terrainZ = 0f;
        const float secondStoryZ = 1f;

        Assert.False(
            LayerVisibility.IsObjectVisible(
                secondStoryZ,
                terrainZ,
                viewerZ,
                terrainZ,
                upperLayerVisibility: 0f));
        Assert.True(
            LayerVisibility.IsObjectVisible(
                secondStoryZ,
                terrainZ,
                viewerZ,
                terrainZ,
                upperLayerVisibility: 1f));
    }

    [Fact]
    public void OutdoorViewer_HidesSubterraneanCellarObjects()
    {
        const float viewerZ = 0f;
        const float terrainZ = 0f;
        const float cellarZ = -1f;

        Assert.False(
            LayerVisibility.IsObjectVisible(cellarZ, terrainZ, viewerZ, terrainZ, upperLayerVisibility: 1f));
    }

    [Fact]
    public void CaveViewer_StillSeesSameLayerCellarChests()
    {
        const float terrainZ = 0f;
        const float caveZ = -1f;

        Assert.True(
            LayerVisibility.IsObjectVisible(caveZ, terrainZ, caveZ, terrainZ, upperLayerVisibility: 0f));
    }

    [Fact]
    public void OutdoorSurfaceFlush_NeverTrueWhileUnderground()
    {
        const float terrainZ = 0f;
        const float caveZ = -1f;
        const float surfaceZ = 0f;

        Assert.False(
            LayerVisibility.IsOutdoorSurfaceFlush(surfaceZ, terrainZ, caveZ, terrainZ));
        Assert.True(
            LayerVisibility.IsOutdoorSurfaceFlush(surfaceZ, terrainZ, surfaceZ, terrainZ));
    }
}
