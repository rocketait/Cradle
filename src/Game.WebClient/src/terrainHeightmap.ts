/**
 * Deterministic rolling-hills heightfield matching Game.Core.Spatial.TerrainHeightmap exactly.
 * Combines smooth multi-octave hills around the flat Sacred Valley clearing with admin-sculpted
 * TerrainVertex overrides stored in SQL, interpolated bilinearly across every 1x1 ground quad.
 */

function getZonePhase(zoneId: string | null | undefined): number {
    const trimmed = (zoneId ?? "").trim();
    if (!trimmed || trimmed.toLowerCase() === "startingvalley_center") {
        return 0;
    }

    let hash = 17;
    for (let i = 0; i < trimmed.length; i++) {
        hash = ((hash * 31) + trimmed.toLowerCase().charCodeAt(i)) | 0;
    }
    return (Math.abs(hash) % 628) / 100;
}

export function evaluateBaseTerrainZ(zoneId: string, x: number, y: number): number {
    const clearingCenterX = 3.5;
    const clearingCenterY = -3.5;
    const flatRadius = 10.5;
    const blendSpan = 7.0;

    const dist = Math.hypot(x - clearingCenterX, y - clearingCenterY);
    if (dist <= flatRadius) {
        return 0;
    }

    const t = Math.min(1, Math.max(0, (dist - flatRadius) / blendSpan));
    const blend = t * t * (3 - 2 * t);
    const zoneOffset = getZonePhase(zoneId);

    const h1 = Math.sin(x * 0.095 + 0.45 + zoneOffset) * Math.cos(y * 0.085 - 0.35 + zoneOffset * 0.5) * 1.45;
    const h2 = Math.sin((x + y) * 0.052 - 0.65 - zoneOffset * 0.7) * 0.90;
    const h3 = Math.cos(x * 0.145 - y * 0.115 + 1.15 + zoneOffset * 0.3) * 0.38;

    const raw = h1 + h2 + h3 + 0.30;
    return Math.round(raw * blend * 1000) / 1000;
}

export function getTerrainVertexZ(
    zoneId: string,
    vx: number,
    vy: number,
    overrides: ReadonlyMap<string, number>
): number {
    const override = overrides.get(`${vx},${vy}`);
    if (override !== undefined) {
        return override;
    }
    return evaluateBaseTerrainZ(zoneId, vx, vy);
}

export function sampleTerrainHeight(
    zoneId: string,
    worldX: number,
    worldY: number,
    overrides: ReadonlyMap<string, number>
): number {
    const x0 = Math.floor(worldX);
    const y0 = Math.floor(worldY);
    const fx = Math.min(1, Math.max(0, worldX - x0));
    const fy = Math.min(1, Math.max(0, worldY - y0));

    const z00 = getTerrainVertexZ(zoneId, x0, y0, overrides);
    const z10 = getTerrainVertexZ(zoneId, x0 + 1, y0, overrides);
    const z01 = getTerrainVertexZ(zoneId, x0, y0 + 1, overrides);
    const z11 = getTerrainVertexZ(zoneId, x0 + 1, y0 + 1, overrides);

    const zTop = z00 + (z10 - z00) * fx;
    const zBot = z01 + (z11 - z01) * fx;
    return zTop + (zBot - zTop) * fy;
}

/** Keep in sync with Game.Core WorldTileTypes.IsNaturalProp. */
const NATURAL_PROP_TYPES = new Set([
    "Tree",
    "Rock",
    "Boulder",
    "Bush",
    "Sapling",
    "Herb",
    "Flower",
    "Vine",
    "Thornvine",
    "GrainCrop",
    "AuraTree",
    "SacredAuraTree",
    "HitchPost",
    "Signpost",
    "FireBloom",
    "WaterLotus",
    "WindReed",
    "EarthMoss",
    "SwordBramble"
]);

function snapZ(z: number): number {
    return Math.round(Math.min(32, Math.max(-16, z)) * 4) / 4;
}

/**
 * Effective world Z for trees/rocks/plants on open terrain.
 * Matches Game.Core WorldTileTypes.ResolveGroundedPropZ — legacy flat-Z hill flora
 * grounds to the heightfield instead of being treated as subterranean (vanish-on-approach).
 */
export function resolveGroundedPropZ(tileType: string, storedZ: number, terrainZ: number): number {
    if (!NATURAL_PROP_TYPES.has(tileType)) {
        return snapZ(storedZ);
    }

    const z = snapZ(storedZ);
    if (Math.abs(z - terrainZ) <= 0.25) {
        return terrainZ;
    }

    // Legacy flat seeds (Z≈0 / 0.25) glue to hills AND basins (Z=0 over a valley is not a roof).
    const looksLikeLegacyFlatSeed = z >= -0.01 && z <= 0.26;
    if (looksLikeLegacyFlatSeed) {
        return terrainZ;
    }

    if (z < terrainZ - 0.15) {
        const deepCellar = z <= terrainZ - 1.0 && z < -0.2;
        if (!deepCellar) {
            return terrainZ;
        }
    }

    return z;
}

/** Matches Game.Core.Spatial.LayerVisibility thresholds. */
export const LAYER_VIS_SUBTERRANEAN_EPS = 0.15;
export const LAYER_VIS_ELEVATED_EPS = 0.25;
export const LAYER_VIS_ABOVE_VIEWER_EPS = 0.30;
export const LAYER_VIS_UPPER_CUTOFF = 0.02;
export const LAYER_VIS_OUTDOOR_FLUSH_EPS = 0.35;

export function isViewerUnderground(viewerZ: number, viewerTerrainZ: number): boolean {
    return viewerZ < viewerTerrainZ - LAYER_VIS_SUBTERRANEAN_EPS;
}

/**
 * Whether a world object (chest, ground drop, construct, entity) should be drawn / hit-tested.
 * Matches Game.Core.Spatial.LayerVisibility.IsObjectVisible — hides cellars outdoors and
 * surface items when the viewer is underground with roof/terrain cutaway closed.
 */
export function isWorldObjectVisible(
    objectZ: number,
    objectTerrainZ: number,
    viewerZ: number,
    viewerTerrainZ: number,
    upperLayerVisibility = 0
): boolean {
    const underground = isViewerUnderground(viewerZ, viewerTerrainZ);
    const subterranean = objectZ < objectTerrainZ - LAYER_VIS_SUBTERRANEAN_EPS;
    if (!underground && subterranean) {
        return false;
    }

    const elevatedAboveGround = objectZ > objectTerrainZ + LAYER_VIS_ELEVATED_EPS;
    const aboveViewer =
        objectZ - viewerZ > LAYER_VIS_ABOVE_VIEWER_EPS ||
        (underground && objectZ >= viewerTerrainZ - 0.01);

    if (
        aboveViewer &&
        upperLayerVisibility <= LAYER_VIS_UPPER_CUTOFF &&
        (underground || elevatedAboveGround)
    ) {
        return false;
    }

    return true;
}

/**
 * Outdoor flush-with-terrain props stay fully opaque for valley viewers.
 * Never true while underground (would see-through surface chests from caves).
 */
export function isOutdoorSurfaceFlush(
    objectZ: number,
    objectTerrainZ: number,
    viewerZ: number,
    viewerTerrainZ: number
): boolean {
    return (
        !isViewerUnderground(viewerZ, viewerTerrainZ) &&
        Math.abs(objectZ - objectTerrainZ) <= LAYER_VIS_OUTDOOR_FLUSH_EPS
    );
}
