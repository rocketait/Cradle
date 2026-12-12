namespace Game.Core.Spatial;

/// <summary>
/// Shared elevation-layer visibility rules used by the WebClient (and tests) so subterranean
/// cellars stay hidden outdoors and surface world items (chests, ground drops, constructs)
/// do not see-through when the viewer is in a cave below.
/// </summary>
public static class LayerVisibility
{
    public const float SubterraneanEpsilon = 0.15f;
    public const float ElevatedAboveGroundEpsilon = 0.25f;
    public const float AboveViewerEpsilon = 0.30f;
    public const float UpperLayerVisibilityCutoff = 0.02f;
    public const float OutdoorSurfaceFlushEpsilon = 0.35f;

    public static bool IsViewerUnderground(float viewerZ, float viewerTerrainZ) =>
        viewerZ < viewerTerrainZ - SubterraneanEpsilon;

    /// <summary>
    /// Whether a world object at <paramref name="objectZ"/> should be drawn / hit-tested
    /// for a viewer at <paramref name="viewerZ"/>.
    /// </summary>
    /// <param name="upperLayerVisibility">
    /// 0 = roof/terrain cutaway fully closed (typical underground or indoors);
    /// 1 = upper stories fully shown.
    /// </param>
    public static bool IsObjectVisible(
        float objectZ,
        float objectTerrainZ,
        float viewerZ,
        float viewerTerrainZ,
        float upperLayerVisibility = 0f)
    {
        var underground = IsViewerUnderground(viewerZ, viewerTerrainZ);
        var subterranean = objectZ < objectTerrainZ - SubterraneanEpsilon;
        if (!underground && subterranean)
        {
            return false;
        }

        var elevatedAboveGround = objectZ > objectTerrainZ + ElevatedAboveGroundEpsilon;
        var aboveViewer =
            objectZ - viewerZ > AboveViewerEpsilon
            || (underground && objectZ >= viewerTerrainZ - 0.01f);

        if (aboveViewer
            && upperLayerVisibility <= UpperLayerVisibilityCutoff
            && (underground || elevatedAboveGround))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Outdoor objects flush with their local heightfield stay fully opaque even when their
    /// absolute Z sits above a valley viewer. Must never apply while the viewer is underground —
    /// that was the cave see-through bug for surface chests and ground drops.
    /// </summary>
    public static bool IsOutdoorSurfaceFlush(
        float objectZ,
        float objectTerrainZ,
        float viewerZ,
        float viewerTerrainZ) =>
        !IsViewerUnderground(viewerZ, viewerTerrainZ)
        && MathF.Abs(objectZ - objectTerrainZ) <= OutdoorSurfaceFlushEpsilon;
}
