import {
    CelebrationNotice,
    CoreOperationResult,
    DamageEventSnapshot,
    EquippedItemActionSnapshot,
    ForgedConstructSnapshot,
    PlayerCharacterDto,
    PlayerCoreSnapshot,
    PlayerTechniqueSummarySnapshot,
    RulerZoneSnapshot,
    StrikerEffectSnapshot,
    TerrainVertexSnapshot,
    VitalAuraCell,
    WorldContainerSnapshot,
    WorldEntityView,
    WorldFieldEffectSnapshot,
    WorldNpcMotionSnapshot,
    WorldNpcSnapshot,
    WorldStateSnapshot,
    WorldTileSnapshot
} from "./models.js";
import {
    getTerrainVertexZ,
    isOutdoorSurfaceFlush,
    isWorldObjectVisible,
    resolveGroundedPropZ,
    sampleTerrainHeight
} from "./terrainHeightmap.js";

/**
 * Spatial grid constants matching Game.Core.Spatial.ChunkCoord (16x16 units per chunk).
 */
const HOTBAR_SLOT_COUNT = 8;

type HotbarEntry =
    | { type: "technique"; technique: PlayerTechniqueSummarySnapshot }
    | { type: "item"; action: EquippedItemActionSnapshot };

export type UseEquippedActionCallback = (action: EquippedItemActionSnapshot) => Promise<{ success: boolean; message: string }>;

const PIXELS_PER_UNIT = 48;
const ELEVATION_PX = 24;
const WALL_HEIGHT_PX = 24;
const RAILING_HEIGHT_PX = 14;
const CHUNK_SIZE_UNITS = 16;
const INTERPOLATION_SPEED = 18;
const SNAP_DISTANCE_SQ = 64;
/** Soft reconcile blend toward server while predicting (per snapshot). Prefer solid over sticky prediction. */
const PREDICTION_CORRECT_BLEND = 0.55;
/** Hard snap if predicted pose drifts farther than this (units²). ~1.1 units — snappier than pre-collision. */
const PREDICTION_SNAP_DISTANCE_SQ = 1.21;
/** Matches server WorldMap.PlayerRadius for predicted collision. */
const PREDICT_PLAYER_RADIUS = 0.28;
/** Matches server WorldTileTypes wall/railing vertical extents. */
const PREDICT_WALL_HEIGHT = 1.0;
const PREDICT_RAILING_HEIGHT = 0.65;
const INPUT_SEND_MIN_INTERVAL_MS = 45;
/** Matches server Foundation / Copper BaseMoveSpeed for local prediction. */
const PREDICT_MOVE_SPEED_BY_STAGE: Record<string, number> = {
    Foundation: 4.125,
    Copper: 4.6875,
    Iron: 4.6875,
    Jade: 4.6875,
    Gold: 4.6875
};

const VISIBLE_STAGES = ["Foundation", "Copper", "Iron", "Jade"] as const;

const ASPECT_COLORS: Record<string, string> = {
    Pure: "56, 189, 248",   // sky / ice cyan
    Fire: "249, 115, 22",   // ember orange
    Water: "59, 130, 246",  // deep azure
    Wind: "45, 212, 191",   // pale teal-mint
    Earth: "217, 119, 6",   // warm ochre
    Life: "34, 197, 94",    // bright emerald
    Sword: "226, 232, 240", // steel silver
    Force: "168, 85, 247"   // deep violet
};

const CYCLING_LABELS: Record<string, string> = {
    Balanced: "Balanced Cycle",
    Wellspring: "Core Wellspring (+Regen)",
    PurificationWheel: "Purification Wheel (+Cap)",
    RavenousDraw: "Ravenous Draw (Fast Pull)",
    StillWater: "Still Water (-Strain)",
    AspectImprint: "Aspect Imprint (+Shift)",
    RefiningFilter: "Refining Filter (Purify)"
};

export interface WorldHudElements {
    hudBottomBar: HTMLElement;
    hudDebugDetails: HTMLElement;
    toggleHudInfoButton: HTMLButtonElement;
    characterName: HTMLElement;
    coreAspectBadge: HTMLElement;
    copperSightToggleButton: HTMLButtonElement;
    elevationBadge: HTMLElement;
    zoneLabel: HTMLElement;
    stagePips: HTMLElement;
    coreSwitcher: HTMLElement;
    healthText: HTMLElement;
    healthFill: HTMLElement;
    hungerText: HTMLElement;
    hungerFill: HTMLElement;
    thirstText: HTMLElement;
    thirstFill: HTMLElement;
    madraText: HTMLElement;
    madraFill: HTMLElement;
    madraSwingMark: HTMLElement;
    madraOverfillMark: HTMLElement;
    densityText: HTMLElement;
    densityFill: HTMLElement;
    heatText: HTMLElement;
    heatFill: HTMLElement;
    attunementRow: HTMLElement;
    attunementLabel: HTMLElement;
    attunementText: HTMLElement;
    attunementFill: HTMLElement;
    cyclingDesc: HTMLElement;
    goalText: HTMLElement;
    toggleGoalButton: HTMLButtonElement;
    goalEditor: HTMLElement;
    goalPrimarySelect: HTMLSelectElement;
    goalSecondarySelect: HTMLSelectElement;
    goalRatioSliderRow: HTMLElement;
    goalRatioSlider: HTMLInputElement;
    goalRatioPreview: HTMLElement;
    saveGoalButton: HTMLButtonElement;
    clearGoalButton: HTMLButtonElement;
    goalErrorText: HTMLElement;
    resonanceText: HTMLElement;
    swingText: HTMLElement;
    coordsLabel: HTMLElement;
    chunkLabel: HTMLElement;
    nearbyLabel: HTMLElement;
    fpsLabel: HTMLElement;
    joystickBase: HTMLElement;
    joystickKnob: HTMLElement;
    cycleButton: HTMLButtonElement;
    focusButton: HTMLButtonElement;
    breakthroughButton: HTMLButtonElement;
    techniqueHotbar: HTMLElement;
    enforcerBanner: HTMLElement;
    actionTimer: HTMLElement;
    actionTimerFill: HTMLElement;
    castToast: HTMLElement;
    buildToggleButton: HTMLButtonElement;
    buildBar: HTMLElement;
    buildZDownButton: HTMLButtonElement;
    buildZUpButton: HTMLButtonElement;
    buildZMatchButton: HTMLButtonElement;
    buildDoneButton: HTMLButtonElement;
    buildZLabel: HTMLElement;
    buildBrushPalette: HTMLElement;
    inspectCard: HTMLElement;
    inspectTitle: HTMLElement;
    inspectBadge: HTMLElement;
    inspectBody: HTMLElement;
    inspectCloseButton: HTMLButtonElement;
}

interface InspectedTarget {
    kind: "entity" | "npc" | "construct" | "ruler" | "container" | "tile";
    entityId?: string;
    npcId?: string;
    constructId?: string;
    rulerZoneId?: string;
    containerId?: string;
    tileX: number;
    tileY: number;
    focusZ: number;
}

const FRIENDLY_TILE_NAMES: Record<string, string> = {
    StoneFloor: "Stone Floor",
    WoodFloor: "Wood Floor",
    StoneWall: "Stone Wall",
    WoodWall: "Wood Wall",
    Railing: "Wooden Railing",
    StairsNorth: "Staircase (North ↑)",
    StairsSouth: "Staircase (South ↓)",
    StairsEast: "Staircase (East →)",
    StairsWest: "Staircase (West ←)",
    Tree: "Tree",
    Bush: "Bush",
    Sapling: "Sapling",
    Herb: "Herb",
    Flower: "Flower",
    Vine: "Vine",
    Thornvine: "Thornvine",
    Rock: "Rock",
    Boulder: "Boulder",
    HitchPost: "Hitch Post",
    Signpost: "Road Sign"
};

/** Corridor tip handoff — keep in sync with SacredValleyPathNetworkCatalog.Handoffs. */
interface CorridorHandoffDef {
    fromZoneId: string;
    triggerX: number;
    triggerY: number;
    toZoneId: string;
    arriveX: number;
    arriveY: number;
    outwardX: number;
    outwardY: number;
}

const CORRIDOR_HANDOFFS: CorridorHandoffDef[] = [
    // Wei ↔ Floor
    { fromZoneId: "SacredValley_Wei", triggerX: 0, triggerY: -80, toZoneId: "SacredValley_Floor", arriveX: 0, arriveY: 78, outwardX: 0, outwardY: -1 },
    { fromZoneId: "SacredValley_Floor", triggerX: 0, triggerY: 80, toZoneId: "SacredValley_Wei", arriveX: 0, arriveY: -78, outwardX: 0, outwardY: 1 },
    // Li ↔ Floor
    { fromZoneId: "SacredValley_Li", triggerX: 0, triggerY: -80, toZoneId: "SacredValley_Floor", arriveX: 0, arriveY: -78, outwardX: 0, outwardY: -1 },
    { fromZoneId: "SacredValley_Floor", triggerX: 0, triggerY: -80, toZoneId: "SacredValley_Li", arriveX: 0, arriveY: -78, outwardX: 0, outwardY: -1 },
    // Kazan ↔ Floor
    { fromZoneId: "SacredValley_Kazan", triggerX: 80, triggerY: 0, toZoneId: "SacredValley_Floor", arriveX: -78, arriveY: 0, outwardX: 1, outwardY: 0 },
    { fromZoneId: "SacredValley_Floor", triggerX: -80, triggerY: 0, toZoneId: "SacredValley_Kazan", arriveX: 78, arriveY: 0, outwardX: -1, outwardY: 0 },
    // Wei ↔ Festival
    { fromZoneId: "SacredValley_Wei", triggerX: 0, triggerY: 80, toZoneId: "SacredValley_SevenYearFestival", arriveX: 38, arriveY: 0, outwardX: 0, outwardY: 1 },
    { fromZoneId: "SacredValley_SevenYearFestival", triggerX: 40, triggerY: 0, toZoneId: "SacredValley_Wei", arriveX: 0, arriveY: 78, outwardX: 1, outwardY: 0 },
    // Festival ↔ Floor
    { fromZoneId: "SacredValley_SevenYearFestival", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Floor", arriveX: 38, arriveY: 38, outwardX: 0, outwardY: -1 },
    { fromZoneId: "SacredValley_Floor", triggerX: 40, triggerY: 40, toZoneId: "SacredValley_SevenYearFestival", arriveX: 0, arriveY: -38, outwardX: 1, outwardY: 1 },
    // Wei ↔ borders
    { fromZoneId: "SacredValley_Wei", triggerX: 80, triggerY: 0, toZoneId: "SacredValley_Border_Samara", arriveX: 0, arriveY: -38, outwardX: 1, outwardY: 0 },
    { fromZoneId: "SacredValley_Border_Samara", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Wei", arriveX: 78, arriveY: 0, outwardX: 0, outwardY: -1 },
    { fromZoneId: "SacredValley_Wei", triggerX: -80, triggerY: 0, toZoneId: "SacredValley_Border_Yoma", arriveX: 0, arriveY: -38, outwardX: -1, outwardY: 0 },
    { fromZoneId: "SacredValley_Border_Yoma", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Wei", arriveX: -78, arriveY: 0, outwardX: 0, outwardY: -1 },
    // Borders ↔ schools
    { fromZoneId: "SacredValley_Border_Samara", triggerX: 0, triggerY: 40, toZoneId: "SacredValley_HeavensGlory", arriveX: 0, arriveY: -38, outwardX: 0, outwardY: 1 },
    { fromZoneId: "SacredValley_HeavensGlory", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Border_Samara", arriveX: 0, arriveY: 38, outwardX: 0, outwardY: -1 },
    { fromZoneId: "SacredValley_Border_Yoma", triggerX: 0, triggerY: 40, toZoneId: "SacredValley_FallenLeaf", arriveX: 0, arriveY: -38, outwardX: 0, outwardY: 1 },
    { fromZoneId: "SacredValley_FallenLeaf", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Border_Yoma", arriveX: 0, arriveY: 38, outwardX: 0, outwardY: -1 },
    { fromZoneId: "SacredValley_Border_Greatfather", triggerX: 0, triggerY: 40, toZoneId: "SacredValley_HolyWind", arriveX: 0, arriveY: -38, outwardX: 0, outwardY: 1 },
    { fromZoneId: "SacredValley_HolyWind", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Border_Greatfather", arriveX: 0, arriveY: 38, outwardX: 0, outwardY: -1 },
    { fromZoneId: "SacredValley_Border_Venture", triggerX: 0, triggerY: 40, toZoneId: "SacredValley_GoldenSword", arriveX: 0, arriveY: -38, outwardX: 0, outwardY: 1 },
    { fromZoneId: "SacredValley_GoldenSword", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Border_Venture", arriveX: 0, arriveY: 38, outwardX: 0, outwardY: -1 },
    // Li / Kazan ↔ borders
    { fromZoneId: "SacredValley_Li", triggerX: 0, triggerY: 80, toZoneId: "SacredValley_Border_Greatfather", arriveX: 0, arriveY: -38, outwardX: 0, outwardY: 1 },
    { fromZoneId: "SacredValley_Border_Greatfather", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Li", arriveX: 0, arriveY: 78, outwardX: 0, outwardY: -1 },
    { fromZoneId: "SacredValley_Li", triggerX: -80, triggerY: 0, toZoneId: "SacredValley_Border_Venture", arriveX: 38, arriveY: 0, outwardX: -1, outwardY: 0 },
    { fromZoneId: "SacredValley_Border_Venture", triggerX: 40, triggerY: 0, toZoneId: "SacredValley_Li", arriveX: -78, arriveY: 0, outwardX: 1, outwardY: 0 },
    { fromZoneId: "SacredValley_Kazan", triggerX: 0, triggerY: 80, toZoneId: "SacredValley_Border_Venture", arriveX: 0, arriveY: -38, outwardX: 0, outwardY: 1 },
    { fromZoneId: "SacredValley_Border_Venture", triggerX: 0, triggerY: -40, toZoneId: "SacredValley_Kazan", arriveX: 0, arriveY: 78, outwardX: 0, outwardY: -1 }
];

function findReverseHandoff(forward: CorridorHandoffDef): CorridorHandoffDef | null {
    for (const h of CORRIDOR_HANDOFFS) {
        if (
            h.fromZoneId === forward.toZoneId &&
            h.toZoneId === forward.fromZoneId &&
            Math.abs(h.triggerX - forward.arriveX) <= 3 &&
            Math.abs(h.triggerY - forward.arriveY) <= 3
        ) {
            return h;
        }
    }
    return null;
}

function getSeamRemapScales(handoff: CorridorHandoffDef): { sx: number; sy: number } {
    const reverse = findReverseHandoff(handoff);
    if (!reverse) {
        return { sx: 1, sy: 1 };
    }
    const intoX = -reverse.outwardX;
    const intoY = -reverse.outwardY;
    if (handoff.outwardX !== 0) {
        return { sx: intoX === handoff.outwardX ? 1 : -1, sy: 1 };
    }
    return { sx: 1, sy: intoY === handoff.outwardY ? 1 : -1 };
}

/** Maps from-zone coords → destination (Trigger → Arrive) for soft zone handoff rebase. */
function remapFromToDest(handoff: CorridorHandoffDef, fromX: number, fromY: number): { x: number; y: number } {
    const { sx, sy } = getSeamRemapScales(handoff);
    return {
        x: handoff.arriveX + sx * (fromX - handoff.triggerX),
        y: handoff.arriveY + sy * (fromY - handoff.triggerY)
    };
}

function findHandoffForSoftTransfer(
    fromZoneId: string,
    toZoneId: string,
    fromX: number,
    fromY: number
): CorridorHandoffDef | null {
    let best: CorridorHandoffDef | null = null;
    let bestDistSq = 64 * 64;
    for (const h of CORRIDOR_HANDOFFS) {
        if (h.fromZoneId !== fromZoneId || h.toZoneId !== toZoneId) {
            continue;
        }
        const dx = fromX - h.triggerX;
        const dy = fromY - h.triggerY;
        const distSq = dx * dx + dy * dy;
        if (distSq > bestDistSq) {
            continue;
        }
        bestDistSq = distSq;
        best = h;
    }
    return best;
}

/** Keep in sync with SacredValleyPathNetworkCatalog.Signs (zoneId:x,y → destination text). */
const PATH_SIGN_LABELS: Record<string, string> = {
    "SacredValley_Wei:1,15": "← Wei Clan · Festival grounds & Valley Floor →",
    "SacredValley_Wei:12,1": "→ Samara Border · Heaven's Glory",
    "SacredValley_Wei:-12,1": "→ Yoma Border · Fallen Leaf",
    "SacredValley_Wei:1,-12": "→ Valley Floor crossroads",
    "SacredValley_Wei:1,-79": "Valley Floor road — keep walking",
    "SacredValley_Li:2,-15": "← Li Clan gate · Valley Floor & Holy Wind →",
    "SacredValley_Li:1,12": "→ Greatfather Border · Holy Wind Heights",
    "SacredValley_Li:-12,1": "→ Venture Border · Kazan mines",
    "SacredValley_Li:2,-79": "Valley Floor road — keep walking",
    "SacredValley_Kazan:1,12": "← Kazan adit · Venture Border & Valley Floor →",
    "SacredValley_Kazan:8,1": "→ Valley Floor · Golden Sword Peak",
    "SacredValley_Kazan:-3,2": "← Main adit · Heartstone & forge",
    "SacredValley_Kazan:79,1": "Valley Floor road — keep walking",
    "SacredValley_Floor:1,10": "→ Wei Clan Lands · Festival grounds",
    "SacredValley_Floor:1,-10": "→ Li Clan Lands · Dragon River",
    "SacredValley_Floor:-10,1": "→ Kazan Mines · Mount Venture",
    "SacredValley_Floor:10,1": "→ Samara / Yoma borders",
    "SacredValley_Floor:1,1": "Valley Floor Crossroads — Wei · Li · Kazan",
    "SacredValley_Floor:1,79": "Wei Clan road — keep walking",
    "SacredValley_Floor:1,-79": "Li Clan road — keep walking",
    "SacredValley_Floor:-79,1": "Kazan road — keep walking",
    "SacredValley_SevenYearFestival:8,1": "→ Wei Clan Lands",
    "SacredValley_SevenYearFestival:1,-14": "→ Valley Floor",
    "SacredValley_Border_Yoma:1,-8": "Yoma Border — Wei ↔ Fallen Leaf",
    "SacredValley_Border_Samara:1,-8": "Samara Border — Wei ↔ Heaven's Glory",
    "SacredValley_Border_Greatfather:1,8": "Greatfather Border — Li ↔ Holy Wind",
    "SacredValley_Border_Venture:1,8": "Venture Border — Kazan ↔ Golden Sword · Li link",
    "SacredValley_FallenLeaf:1,-8": "← Fallen Leaf · Yoma Border → Wei",
    "SacredValley_HeavensGlory:1,-8": "← Heaven's Glory · Samara Border → Wei",
    "SacredValley_HolyWind:1,-8": "← Holy Wind · Greatfather Border → Li",
    "SacredValley_GoldenSword:1,-8": "← Golden Sword · Venture Border → Kazan"
};

export type InputChangeCallback = (
    moveX: number,
    moveY: number,
    facingX?: number,
    facingY?: number
) => void;

/** Radians per second for keyboard A/D tank-turn. */
const KEYBOARD_TURN_RATE = 2.75;
export type CoreActionCallback = (action: "None" | "Cycle" | "Focus") => void;
export type BreakthroughCallback = () => void;
export type CastTechniqueCallback = (techniqueId: string) => Promise<CoreOperationResult>;
export type SelectCoreCallback = (coreId: string) => void;
export type TargetRatioCallback = (targetMix: Record<string, number> | null) => Promise<CoreOperationResult>;
export type SetWorldTileCallback = (tileX: number, tileY: number, z: number, tileType: string) => Promise<CoreOperationResult>;
export type BuildWorldTileCallback = (tileX: number, tileY: number, z: number, tileType: string) => Promise<{ success: boolean; message: string }>;
export type SculptTerrainCallback = (vertexX: number, vertexY: number, mode: string, targetZ: number) => Promise<CoreOperationResult>;
export type RepairStructureCallback = (tileX: number, tileY: number, z: number) => Promise<{ success: boolean; message: string }>;

/**
 * Authoritative multiplayer HTML5 2D Canvas renderer with client-side prediction
 * for the local player (instant move + camera), interpolation for others,
 * 3x3 spatial chunks, Copper Sight Vital Aura overlays, Sacred Arts Core bars,
 * keyboard controls, and mobile touch controls.
 */
export class WorldCanvasRenderer {
    private readonly canvas: HTMLCanvasElement;
    private readonly ctx: CanvasRenderingContext2D;
    private readonly hud: WorldHudElements;
    private readonly onInputChanged: InputChangeCallback;
    private readonly onCoreActionChanged: CoreActionCallback;
    private readonly onBreakthroughTriggered: BreakthroughCallback;
    private readonly onCastTechnique: CastTechniqueCallback;
    private readonly onSelectCore: SelectCoreCallback;
    private readonly onSetTargetRatio: TargetRatioCallback;
    private readonly onSetWorldTile: SetWorldTileCallback;
    private readonly onSculptTerrain: SculptTerrainCallback;
    private onBuildWorldTile: BuildWorldTileCallback | null = null;
    private onRepairStructure: RepairStructureCallback | null = null;

    private localCharacterId: string | null = null;
    private currentZoneId = "StartingValley_Center";
    private readonly entities = new Map<string, WorldEntityView>();
    private selfCore: PlayerCoreSnapshot | null = null;
    private auraCells: VitalAuraCell[] | null = null;
    private activeEffects: StrikerEffectSnapshot[] = [];
    private forgedConstructs: ForgedConstructSnapshot[] = [];
    private rulerZones: RulerZoneSnapshot[] = [];
    private worldFields: WorldFieldEffectSnapshot[] = [];
    private worldContainers: WorldContainerSnapshot[] = [];
    private npcs: WorldNpcSnapshot[] = [];
    private onTalkToNpc: ((npcId: string) => void) | null = null;
    private onOpenInventoryContainer: ((containerId: string) => void) | null = null;
    private onOpenCraftStation: ((station: { containerId: string; containerType: string; name: string }) => void) | null = null;
    private onPickupWorldItem: ((containerId: string) => Promise<void>) | null = null;
    private onToggleContainerFollow: ((containerId: string) => Promise<{ success: boolean; message: string }>) | null = null;
    private onUseEquippedAction: UseEquippedActionCallback | null = null;
    private hotbarEntries: HotbarEntry[] = [];
    private worldTiles: WorldTileSnapshot[] = [];
    /** Authoritative tile index — upsert in place; prune only when a full stream generation completes. */
    private readonly worldTileByKey = new Map<string, WorldTileSnapshot>();
    private readonly worldTileIndexByKey = new Map<string, number>();
    private tileSyncGeneration = 0;
    private readonly tileSyncSeenKeys = new Set<string>();
    private tileSyncActive = false;
    /** Last snapshot chunk used for outside-neighborhood tile pruning (NaN until first hot packet). */
    private lastAppliedChunkX = Number.NaN;
    private lastAppliedChunkY = Number.NaN;
    private damageEvents: DamageEventSnapshot[] = [];
    private readonly terrainOverrides = new Map<string, number>();
    private lastRenderedStage = "";
    private lastCoreIdsKey = "";
    private lastTechBarKey = "";
    private castToastTimer: number | null = null;
    private celebrationToastTimer: number | null = null;
    private celebrationQueue: CelebrationNotice[] = [];
    /** Client-side action cast bar (repair/dig/build/etc.) — driven by server snapshots, smoothed locally. */
    private activeActionTimer: { label: string; totalSeconds: number; endsAtMs: number } | null = null;

    private cameraX = 0;
    private cameraY = 0;
    private cameraZ = 0;
    private upperLayerVisibility = 1;
    private viewportWidth = 0;
    private viewportHeight = 0;

    // Admin / player in-world 3D map builder state
    private isAdminUser = false;
    private isBuildMode = false;
    private buildModeKind: "admin" | "player" | null = null;
    private buildBrushType = "StoneWall";
    private buildBrushZ = 0;
    private buildPointerId: number | null = null;
    private lastPaintedKey = "";
    private hoverTileX: number | null = null;
    private hoverTileY: number | null = null;

    // In-world Inspect selection (works for all players; shows full 3D stack & actions for admins)
    private inspectedTarget: InspectedTarget | null = null;
    private lastInspectRenderKey = "";

    private readonly pressedKeys = new Set<string>();
    private touchPointerId: number | null = null;
    private touchMoveX = 0;
    private touchMoveY = 0;

    private activeTouchAction: "None" | "Cycle" | "Focus" = "None";
    private lastSentCoreAction: "None" | "Cycle" | "Focus" = "None";

    private lastSentMoveX = 0;
    private lastSentMoveY = 0;
    private lastSentFacingX = 0;
    private lastSentFacingY = 1;
    private lastSentHasFacing = false;
    /** True while local input is driving predicted pose this frame. */
    private localPredicting = false;
    private lastInputSentAt = 0;
    /** Keyboard tank-controls facing (radians). Synced from local player when not turning. */
    private keyboardFacingAngle = Math.PI / 2;
    private keyboardFacingReady = false;

    private resizeObserver: ResizeObserver | null = null;
    private rafId: number | null = null;
    private lastFrameTime = 0;
    private animTime = 0;
    private fpsFrames = 0;
    private fpsWindowStart = 0;
    private latestServerTick = 0;
    private isMounted = false;
    private inputPaused = false;
    private hudInfoMinimized = false;
    private copperSightEnabled = false;

    constructor(
        canvas: HTMLCanvasElement,
        hud: WorldHudElements,
        onInputChanged: InputChangeCallback,
        onCoreActionChanged: CoreActionCallback,
        onBreakthroughTriggered: BreakthroughCallback,
        onCastTechnique: CastTechniqueCallback,
        onSelectCore: SelectCoreCallback,
        onSetTargetRatio: TargetRatioCallback,
        onSetWorldTile: SetWorldTileCallback,
        onSculptTerrain: SculptTerrainCallback
    ) {
        this.canvas = canvas;
        const context = canvas.getContext("2d");
        if (!context) {
            throw new Error("Unable to acquire 2D canvas rendering context.");
        }
        this.ctx = context;
        this.hud = hud;
        this.onInputChanged = onInputChanged;
        this.onCoreActionChanged = onCoreActionChanged;
        this.onBreakthroughTriggered = onBreakthroughTriggered;
        this.onCastTechnique = onCastTechnique;
        this.onSelectCore = onSelectCore;
        this.onSetTargetRatio = onSetTargetRatio;
        this.onSetWorldTile = onSetWorldTile;
        this.onSculptTerrain = onSculptTerrain;
    }

    public setRepairStructureHandler(handler: RepairStructureCallback): void {
        this.onRepairStructure = handler;
    }

    public setBuildWorldTileHandler(handler: BuildWorldTileCallback): void {
        this.onBuildWorldTile = handler;
    }

    public setAdminPermissions(isAdmin: boolean): void {
        this.isAdminUser = isAdmin;
        this.hud.buildToggleButton.classList.toggle("hidden", !isAdmin);
        if (!isAdmin && this.buildModeKind === "admin") {
            this.setBuildMode(false);
        }
    }

    public setTalkToNpcHandler(handler: (npcId: string) => void): void {
        this.onTalkToNpc = handler;
    }

    public setOpenInventoryHandler(handler: (containerId: string) => void): void {
        this.onOpenInventoryContainer = handler;
    }

    public setOpenCraftStationHandler(
        handler: (station: { containerId: string; containerType: string; name: string }) => void
    ): void {
        this.onOpenCraftStation = handler;
    }

    public setPickupWorldItemHandler(handler: (containerId: string) => Promise<void>): void {
        this.onPickupWorldItem = handler;
    }

    public setToggleContainerFollowHandler(
        handler: (containerId: string) => Promise<{ success: boolean; message: string }>
    ): void {
        this.onToggleContainerFollow = handler;
    }

    public setUseEquippedActionHandler(handler: UseEquippedActionCallback): void {
        this.onUseEquippedAction = handler;
    }

    public mount(character: PlayerCharacterDto): void {
        this.unmount();

        this.isMounted = true;
        this.localCharacterId = character.id;
        this.currentZoneId = character.zoneId || "StartingValley_Center";
        this.entities.clear();
        this.terrainOverrides.clear();
        this.auraCells = null;
        this.lastRenderedStage = "";

        const chunkX = Math.floor(character.x / CHUNK_SIZE_UNITS);
        const chunkY = Math.floor(character.y / CHUNK_SIZE_UNITS);

        const startZ = character.z ?? 0;
        this.entities.set(character.id, {
            id: character.id,
            name: character.name,
            stage: character.stage,
            zoneId: character.zoneId,
            renderX: character.x,
            renderY: character.y,
            renderZ: startZ,
            targetX: character.x,
            targetY: character.y,
            targetZ: startZ,
            facingX: 0,
            facingY: 1,
            chunkX,
            chunkY,
            activeAction: "None",
            isBurned: false,
            health: character.health ?? 100,
            maxHealth: character.maxHealth ?? 100,
            isLocal: true
        });

        const madraMax = character.madraMax || 100;
        const overchargeRatio = character.overchargeLimitRatio > 1 ? character.overchargeLimitRatio : 1.25;
        const underchargeRatio = character.underchargeLimitRatio > 0 ? character.underchargeLimitRatio : 0.25;
        const swingThreshold = character.coreSwingThreshold > 0 ? character.coreSwingThreshold : 0.5;
        const overFatigue = Math.min(1, Math.max(0, character.overchargeFatigue ?? 0));
        const underFatigue = Math.min(1, Math.max(0, character.underchargeFatigue ?? 0));

        const stageFloor = character.stage === "Copper" ? 100 : character.stage === "Iron" ? 200 : character.stage === "Jade" ? 300 : 0;
        const stageCeiling = stageFloor + 100;
        const alignedDensity = Math.min(stageCeiling, Math.max(stageFloor, character.coreDensity));
        const stageDensityPct = Math.min(100, Math.max(0, alignedDensity - stageFloor));

        this.selfCore = {
            coreAspect: character.coreAspect || "Pure",
            aspectSummary: character.coreAspect || "Pure",
            aspectPotency: 100,
            attunementAspect: character.attunementAspect ?? null,
            attunementProgress: character.attunementProgress ?? 0,
            madraCurrent: character.madraCurrent,
            madraMax,
            overfillMax: madraMax * overchargeRatio,
            negativeMadraFloor: -madraMax * underchargeRatio,
            coreSwingThreshold: swingThreshold,
            overchargeGrowthEfficiency: Math.round((1 - overFatigue) * (1 - overFatigue) * 100),
            underchargeGrowthEfficiency: Math.round((1 - underFatigue) * (1 - underFatigue) * 100),
            coreDensity: alignedDensity,
            coreDensityStagePercent: stageDensityPct,
            coreDensityTier: Number((0.6 + (alignedDensity / 100) * 0.65).toFixed(2)),
            madraRegenRate: character.madraRegenRate || 0.18,
            channelStrain: character.channelHeat,
            isBurned: false,
            canFocus: character.madraCurrent > 0 && alignedDensity < stageCeiling,
            canBreakthrough: character.stage === "Foundation" && alignedDensity >= 100,
            canCastStriker: character.madraCurrent - 18 >= -madraMax * underchargeRatio,
            canSplitCore: (character.stage === "Foundation" || character.stage === "Copper") && madraMax >= 60,
            coreSplitRetentionRatio: character.coreSplitRetentionRatio ?? 0.4,
            coreSwitchStrainCost: character.coreSwitchStrainCost ?? 14,
            strikerLabel: "Striker",
            activeAction: "None",
            activeCyclingTechnique: "Balanced",
            targetPurifyAspect: null,
            targetAspectRatioJson: null,
            targetAspectRatioSummary: null,
            auraResonanceStatus: "Neutral",
            perceivedAmbientAspect: null,
            perceivedAmbientSecondaryAspect: null,
            perceivedAmbientDensity: null,
            perceivedAmbientAmount: null,
            activeCoreId: character.activeCoreId ?? "",
            activeCoreName: "Primary Core",
            cores: []
        };
        this.lastCoreIdsKey = "";
        this.lastTechBarKey = "";
        this.hotbarEntries = [];
        this.activeEffects = [];
        this.forgedConstructs = [];
        this.rulerZones = [];
        this.worldFields = [];
        this.worldTiles = [];
        this.worldTileByKey.clear();
        this.worldTileIndexByKey.clear();
        this.tileSyncSeenKeys.clear();
        this.tileSyncActive = false;
        this.tileSyncGeneration = 0;
        this.lastAppliedChunkX = Number.NaN;
        this.lastAppliedChunkY = Number.NaN;
        this.damageEvents = [];
        this.worldContainers = [];

        this.cameraX = character.x;
        this.cameraY = character.y;
        this.cameraZ = character.z ?? 0;
        this.buildBrushZ = Math.round((character.z ?? 0) * 2) / 2;
        this.updateBuildZLabel();
        this.setBuildMode(false);

        this.renderStaticHud(character.name, character.zoneId, character.stage);
        this.updateDynamicHud();
        this.handleResize();

        window.addEventListener("resize", this.handleResize);
        window.addEventListener("keydown", this.handleKeyDown);
        window.addEventListener("keyup", this.handleKeyUp);
        window.addEventListener("blur", this.handleWindowBlur);

        this.hud.joystickBase.addEventListener("pointerdown", this.handleJoystickDown);
        window.addEventListener("pointermove", this.handleJoystickMove);
        window.addEventListener("pointerup", this.handleJoystickUp);
        window.addEventListener("pointercancel", this.handleJoystickUp);

        this.hud.cycleButton.addEventListener("pointerdown", this.handleCycleDown);
        this.hud.cycleButton.addEventListener("pointerup", this.handleActionRelease);
        this.hud.cycleButton.addEventListener("pointercancel", this.handleActionRelease);
        this.hud.cycleButton.addEventListener("pointerleave", this.handleActionRelease);

        this.hud.focusButton.addEventListener("pointerdown", this.handleFocusDown);
        this.hud.focusButton.addEventListener("pointerup", this.handleActionRelease);
        this.hud.focusButton.addEventListener("pointercancel", this.handleActionRelease);
        this.hud.focusButton.addEventListener("pointerleave", this.handleActionRelease);

        this.hud.breakthroughButton.addEventListener("click", this.handleBreakthroughClick);
        this.hud.copperSightToggleButton.addEventListener("click", this.handleToggleCopperSight);
        this.hud.toggleHudInfoButton.addEventListener("click", this.handleToggleHudInfo);
        this.hud.toggleGoalButton.addEventListener("click", this.handleToggleGoalEditor);

        this.hudInfoMinimized = localStorage.getItem("cradle_hud_info_minimized") === "1";
        this.applyHudMinimizedState();
        this.copperSightEnabled = localStorage.getItem("cradle_copper_sight_enabled") === "1";
        this.applyCopperSightButtonState();
        this.hud.goalPrimarySelect.addEventListener("change", this.handleGoalPreviewUpdate);
        this.hud.goalSecondarySelect.addEventListener("change", this.handleGoalPreviewUpdate);
        this.hud.goalRatioSlider.addEventListener("input", this.handleGoalPreviewUpdate);
        this.hud.saveGoalButton.addEventListener("click", this.handleSaveGoal);
        this.hud.clearGoalButton.addEventListener("click", this.handleClearGoal);

        this.hud.buildToggleButton.addEventListener("click", this.handleBuildToggle);
        this.hud.buildZDownButton.addEventListener("click", this.handleBuildZDown);
        this.hud.buildZUpButton.addEventListener("click", this.handleBuildZUp);
        this.hud.buildZMatchButton.addEventListener("click", this.handleBuildZMatch);
        this.hud.buildDoneButton.addEventListener("click", this.handleBuildDone);
        this.hud.buildBrushPalette.addEventListener("click", this.handleBrushPaletteClick);
        this.hud.inspectCloseButton.addEventListener("click", this.handleCloseInspect);
        this.canvas.addEventListener("pointerdown", this.handleCanvasPointerDown);
        this.canvas.addEventListener("pointermove", this.handleCanvasPointerMove);
        this.canvas.addEventListener("contextmenu", this.handleCanvasContextMenu);
        window.addEventListener("pointerup", this.handleCanvasPointerUp);
        window.addEventListener("pointercancel", this.handleCanvasPointerUp);
        this.clearInspectSelection();

        if (typeof ResizeObserver !== "undefined") {
            this.resizeObserver = new ResizeObserver(() => this.handleResize());
            this.resizeObserver.observe(this.canvas);
        }

        this.lastFrameTime = performance.now();
        this.fpsWindowStart = this.lastFrameTime;
        this.fpsFrames = 0;
        this.rafId = requestAnimationFrame(this.frameLoop);
    }

    public unmount(): void {
        if (this.rafId !== null) {
            cancelAnimationFrame(this.rafId);
            this.rafId = null;
        }

        if (this.isMounted) {
            if (this.lastSentMoveX !== 0 || this.lastSentMoveY !== 0 || this.lastSentHasFacing) {
                this.lastSentMoveX = 0;
                this.lastSentMoveY = 0;
                this.lastSentHasFacing = false;
                this.onInputChanged(0, 0);
            }
            if (this.lastSentCoreAction !== "None") {
                this.lastSentCoreAction = "None";
                this.onCoreActionChanged("None");
            }
        }

        window.removeEventListener("resize", this.handleResize);
        window.removeEventListener("keydown", this.handleKeyDown);
        window.removeEventListener("keyup", this.handleKeyUp);
        window.removeEventListener("blur", this.handleWindowBlur);

        this.hud.joystickBase.removeEventListener("pointerdown", this.handleJoystickDown);
        window.removeEventListener("pointermove", this.handleJoystickMove);
        window.removeEventListener("pointerup", this.handleJoystickUp);
        window.removeEventListener("pointercancel", this.handleJoystickUp);

        this.hud.cycleButton.removeEventListener("pointerdown", this.handleCycleDown);
        this.hud.cycleButton.removeEventListener("pointerup", this.handleActionRelease);
        this.hud.cycleButton.removeEventListener("pointercancel", this.handleActionRelease);
        this.hud.cycleButton.removeEventListener("pointerleave", this.handleActionRelease);

        this.hud.focusButton.removeEventListener("pointerdown", this.handleFocusDown);
        this.hud.focusButton.removeEventListener("pointerup", this.handleActionRelease);
        this.hud.focusButton.removeEventListener("pointercancel", this.handleActionRelease);
        this.hud.focusButton.removeEventListener("pointerleave", this.handleActionRelease);

        this.hud.breakthroughButton.removeEventListener("click", this.handleBreakthroughClick);
        this.hud.copperSightToggleButton.removeEventListener("click", this.handleToggleCopperSight);
        this.hud.toggleHudInfoButton.removeEventListener("click", this.handleToggleHudInfo);
        this.hud.toggleGoalButton.removeEventListener("click", this.handleToggleGoalEditor);
        this.hud.goalPrimarySelect.removeEventListener("change", this.handleGoalPreviewUpdate);
        this.hud.goalSecondarySelect.removeEventListener("change", this.handleGoalPreviewUpdate);
        this.hud.goalRatioSlider.removeEventListener("input", this.handleGoalPreviewUpdate);
        this.hud.saveGoalButton.removeEventListener("click", this.handleSaveGoal);
        this.hud.clearGoalButton.removeEventListener("click", this.handleClearGoal);
        this.hud.goalEditor.classList.add("hidden");

        this.hud.buildToggleButton.removeEventListener("click", this.handleBuildToggle);
        this.hud.buildZDownButton.removeEventListener("click", this.handleBuildZDown);
        this.hud.buildZUpButton.removeEventListener("click", this.handleBuildZUp);
        this.hud.buildZMatchButton.removeEventListener("click", this.handleBuildZMatch);
        this.hud.buildDoneButton.removeEventListener("click", this.handleBuildDone);
        this.hud.buildBrushPalette.removeEventListener("click", this.handleBrushPaletteClick);
        this.hud.inspectCloseButton.removeEventListener("click", this.handleCloseInspect);
        this.canvas.removeEventListener("pointerdown", this.handleCanvasPointerDown);
        this.canvas.removeEventListener("pointermove", this.handleCanvasPointerMove);
        this.canvas.removeEventListener("contextmenu", this.handleCanvasContextMenu);
        window.removeEventListener("pointerup", this.handleCanvasPointerUp);
        window.removeEventListener("pointercancel", this.handleCanvasPointerUp);
        this.clearInspectSelection();
        this.setBuildMode(false);

        if (this.resizeObserver) {
            this.resizeObserver.disconnect();
            this.resizeObserver = null;
        }

        this.pressedKeys.clear();
        this.activeTouchAction = "None";
        this.resetTouchStick();
        this.localPredicting = false;
        this.entities.clear();
        this.selfCore = null;
        this.activeActionTimer = null;
        this.hotbarEntries = [];
        this.auraCells = null;
        this.activeEffects = [];
        this.worldTiles = [];
        this.worldTileByKey.clear();
        this.worldTileIndexByKey.clear();
        this.tileSyncSeenKeys.clear();
        this.tileSyncActive = false;
        this.tileSyncGeneration = 0;
        this.lastAppliedChunkX = Number.NaN;
        this.lastAppliedChunkY = Number.NaN;
        this.damageEvents = [];
        this.worldContainers = [];
        this.terrainOverrides.clear();
        this.localCharacterId = null;
        this.isMounted = false;
    }

    public setServerTick(tick: number): void {
        this.latestServerTick = tick;
    }

    public setInputPaused(paused: boolean): void {
        this.inputPaused = paused;
        if (paused) {
            this.pressedKeys.clear();
            this.activeTouchAction = "None";
            this.resetTouchStick();
            this.emitCombinedInput(true);
            this.emitCombinedCoreAction();
        }
    }

    public applyWorldSnapshot(snapshot: WorldStateSnapshot): void {
        if (!this.isMounted) {
            return;
        }

        this.latestServerTick = snapshot.serverTick;
        this.localCharacterId = snapshot.selfCharacterId;
        const nextZoneId = snapshot.zoneId || this.currentZoneId;
        // Option 3 soft seam: rebase buffers on corridor tip handoffs (no wipe).
        // Hub / admin travel still hard-clears so overlapping local XY never shows the wrong village.
        if (nextZoneId !== this.currentZoneId) {
            const local = this.getLocalPlayer();
            const soft = local
                ? this.applySoftZoneSeamHandoff(this.currentZoneId, nextZoneId, local.renderX, local.renderY)
                : false;
            if (!soft) {
                this.replaceWorldTiles([]);
                this.terrainOverrides.clear();
                this.npcs = [];
                this.worldContainers = [];
                this.auraCells = [];
                this.worldFields = [];
                this.lastAppliedChunkX = Number.NaN;
                this.lastAppliedChunkY = Number.NaN;
            }
        }
        this.currentZoneId = nextZoneId;

        // Pure tile drips omit entities/HUD. Hot packets that also continue a drip still apply entities/NPCs.
        // Drips always ship empty entities; hot opens always include at least the local entity.
        const tileOnlyDrip =
            !!snapshot.tileStream &&
            (!Array.isArray(snapshot.entities) || snapshot.entities.length === 0);
        if (!tileOnlyDrip) {
            // null/omitted selfCore = unchanged (server skips identical fingerprints).
            if (snapshot.selfCore) {
                this.selfCore = snapshot.selfCore;
            }
            this.auraCells = snapshot.auraCells;
            this.activeEffects = snapshot.activeEffects ?? [];
            this.forgedConstructs = snapshot.forgedConstructs ?? [];
            this.rulerZones = snapshot.rulerZones ?? [];
            this.worldFields = snapshot.worldFields ?? [];
            this.damageEvents = snapshot.damageEvents ?? [];
            this.worldContainers = snapshot.worldContainers ?? [];
            // null/omitted npcs = unchanged. npcDelta + npcMotions = pose/vitals patches only.
            if (snapshot.npcDelta && Array.isArray(snapshot.npcMotions)) {
                this.applyNpcMotions(snapshot.npcMotions);
            } else if (Array.isArray(snapshot.npcs)) {
                this.npcs = snapshot.npcs;
            }
            // null/omitted terrainVertices = unchanged; [] clears sculpt overrides for this neighborhood.
            if (Array.isArray(snapshot.terrainVertices)) {
                this.syncTerrainOverrides(snapshot.terrainVertices);
            }

            // Drop tiles that left the 3x3 when the authoritative chunk moves (delta streams don't restream overlap).
            if (
                Number.isFinite(snapshot.chunkX) &&
                Number.isFinite(snapshot.chunkY) &&
                (snapshot.chunkX !== this.lastAppliedChunkX || snapshot.chunkY !== this.lastAppliedChunkY)
            ) {
                if (Number.isFinite(this.lastAppliedChunkX) && Number.isFinite(this.lastAppliedChunkY)) {
                    this.pruneTilesOutsideNeighborhood(snapshot.chunkX, snapshot.chunkY, 1);
                }
                this.lastAppliedChunkX = snapshot.chunkX;
                this.lastAppliedChunkY = snapshot.chunkY;
            }
        }

        this.applyWorldTilePayload(snapshot);

        if (tileOnlyDrip) {
            return;
        }

        const seenIds = new Set<string>();

        for (const incoming of snapshot.entities) {
            seenIds.add(incoming.characterId);
            const isLocal = incoming.characterId === snapshot.selfCharacterId;
            const existing = this.entities.get(incoming.characterId);
            const incomingZ = incoming.z ?? 0;

            if (existing) {
                existing.name = incoming.name;
                existing.stage = incoming.stage;
                existing.zoneId = incoming.zoneId;
                existing.activeAction = incoming.activeAction;
                existing.isBurned = incoming.isBurned;
                existing.activeEnforcerTarget = incoming.activeEnforcerTarget ?? null;
                existing.activeEnforcerAspect = incoming.activeEnforcerAspect ?? null;
                existing.health = incoming.health ?? existing.health;
                existing.maxHealth = incoming.maxHealth ?? existing.maxHealth;
                existing.isLocal = isLocal;

                if (isLocal) {
                    this.reconcileLocalPlayer(existing, incoming.x, incoming.y, incomingZ, incoming.chunkX, incoming.chunkY);
                    existing.facingX = incoming.facingX;
                    existing.facingY = incoming.facingY;
                    this.syncLocalKeyboardFacing(existing);
                } else {
                    const dx = incoming.x - existing.renderX;
                    const dy = incoming.y - existing.renderY;
                    if (dx * dx + dy * dy > SNAP_DISTANCE_SQ) {
                        existing.renderX = incoming.x;
                        existing.renderY = incoming.y;
                        existing.renderZ = incomingZ;
                    }
                    existing.targetX = incoming.x;
                    existing.targetY = incoming.y;
                    existing.targetZ = incomingZ;
                    existing.facingX = incoming.facingX;
                    existing.facingY = incoming.facingY;
                    existing.chunkX = incoming.chunkX;
                    existing.chunkY = incoming.chunkY;
                }
            } else {
                this.entities.set(incoming.characterId, {
                    id: incoming.characterId,
                    name: incoming.name,
                    stage: incoming.stage,
                    zoneId: incoming.zoneId,
                    renderX: incoming.x,
                    renderY: incoming.y,
                    renderZ: incomingZ,
                    targetX: incoming.x,
                    targetY: incoming.y,
                    targetZ: incomingZ,
                    facingX: incoming.facingX,
                    facingY: incoming.facingY,
                    chunkX: incoming.chunkX,
                    chunkY: incoming.chunkY,
                    activeAction: incoming.activeAction,
                    isBurned: incoming.isBurned,
                    activeEnforcerTarget: incoming.activeEnforcerTarget ?? null,
                    activeEnforcerAspect: incoming.activeEnforcerAspect ?? null,
                    health: incoming.health ?? 100,
                    maxHealth: incoming.maxHealth ?? 100,
                    isLocal
                });
                if (isLocal) {
                    this.syncLocalKeyboardFacing(this.entities.get(incoming.characterId)!);
                }
            }

            if (isLocal && incoming.stage !== this.lastRenderedStage) {
                this.renderStaticHud(incoming.name, incoming.zoneId, incoming.stage);
            }
        }

        for (const existingId of this.entities.keys()) {
            if (!seenIds.has(existingId)) {
                this.entities.delete(existingId);
            }
        }

        this.updateDynamicHud();
        if (this.inspectedTarget) {
            this.renderInspectCard(false);
        }
    }

    private readonly handleResize = (): void => {
        const rect = this.canvas.getBoundingClientRect();
        const dpr = window.devicePixelRatio || 1;

        this.viewportWidth = Math.max(1, Math.floor(rect.width));
        this.viewportHeight = Math.max(1, Math.floor(rect.height));

        this.canvas.width = Math.floor(this.viewportWidth * dpr);
        this.canvas.height = Math.floor(this.viewportHeight * dpr);
        this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    };

    private readonly handleKeyDown = (event: KeyboardEvent): void => {
        if (this.inputPaused) {
            return;
        }
        const target = event.target as HTMLElement | null;
        if (target && (target.tagName === "INPUT" || target.tagName === "TEXTAREA" || target.tagName === "SELECT")) {
            return;
        }

        if (event.key === "Escape" && this.inspectedTarget) {
            event.preventDefault();
            this.clearInspectSelection();
            return;
        }

        if (event.code === "Space") {
            event.preventDefault();
            if (!this.pressedKeys.has("space")) {
                this.pressedKeys.add("space");
                this.emitCombinedCoreAction();
            }
            return;
        }

        const key = event.key.toLowerCase();
        if (key === "f") {
            event.preventDefault();
            if (!this.pressedKeys.has("f")) {
                this.pressedKeys.add("f");
                this.emitCombinedCoreAction();
            }
            return;
        }

        if (key === "b" && this.selfCore?.canBreakthrough) {
            event.preventDefault();
            this.onBreakthroughTriggered();
            return;
        }

        if (key === "v" && !event.repeat && this.auraCells !== null) {
            event.preventDefault();
            this.toggleCopperSight();
            return;
        }

        // Number keys 1–8: bound Sacred Arts techniques first, then equipped weapon/tool abilities.
        if (/^[1-8]$/.test(key) && !event.repeat) {
            const slotIdx = Number.parseInt(key, 10) - 1;
            const entry = this.hotbarEntries[slotIdx];
            if (entry) {
                event.preventDefault();
                this.triggerHotbarEntry(entry);
                return;
            }
        }

        if (key === "q" && !event.repeat && this.selfCore && this.selfCore.cores.length > 1) {
            event.preventDefault();
            const cores = this.selfCore.cores;
            const idx = cores.findIndex((c) => c.isActive);
            const nextCore = cores[(idx + 1) % cores.length];
            if (nextCore) {
                this.onSelectCore(nextCore.coreId);
            }
            return;
        }

        if (this.isMovementKey(key)) {
            event.preventDefault();
            if (!this.pressedKeys.has(key)) {
                this.pressedKeys.add(key);
                this.emitCombinedInput(true);
            }
        }
    };

    private readonly handleKeyUp = (event: KeyboardEvent): void => {
        if (event.code === "Space") {
            if (this.pressedKeys.delete("space")) {
                this.emitCombinedCoreAction();
            }
            return;
        }

        const key = event.key.toLowerCase();
        if (key === "f") {
            if (this.pressedKeys.delete("f")) {
                this.emitCombinedCoreAction();
            }
            return;
        }

        if (this.pressedKeys.delete(key)) {
            this.emitCombinedInput(true);
        }
    };

    private readonly handleWindowBlur = (): void => {
        this.pressedKeys.clear();
        this.activeTouchAction = "None";
        this.resetTouchStick();
        this.emitCombinedInput(true);
        this.emitCombinedCoreAction();
    };

    private readonly handleCycleDown = (event: PointerEvent): void => {
        event.preventDefault();
        this.activeTouchAction = "Cycle";
        this.emitCombinedCoreAction();
    };

    private readonly handleFocusDown = (event: PointerEvent): void => {
        event.preventDefault();
        this.activeTouchAction = "Focus";
        this.emitCombinedCoreAction();
    };

    private readonly handleActionRelease = (): void => {
        if (this.activeTouchAction !== "None") {
            this.activeTouchAction = "None";
            this.emitCombinedCoreAction();
        }
    };

    private readonly handleBreakthroughClick = (): void => {
        if (this.selfCore?.canBreakthrough) {
            this.onBreakthroughTriggered();
        }
    };

    private readonly handleToggleCopperSight = (): void => {
        if (this.auraCells === null) {
            return;
        }
        this.toggleCopperSight();
    };

    private toggleCopperSight(): void {
        this.copperSightEnabled = !this.copperSightEnabled;
        localStorage.setItem("cradle_copper_sight_enabled", this.copperSightEnabled ? "1" : "0");
        this.applyCopperSightButtonState();
        this.updateDynamicHud();
        this.showCastToast(
            this.copperSightEnabled ? "Copper Sight active — Vital Aura revealed" : "Copper Sight closed",
            false
        );
    }

    private applyCopperSightButtonState(): void {
        const hasSight = this.auraCells !== null;
        this.hud.copperSightToggleButton.classList.toggle("hidden", !hasSight);
        this.hud.copperSightToggleButton.classList.toggle("btn-sight-active", this.copperSightEnabled);
        this.hud.copperSightToggleButton.setAttribute("aria-pressed", this.copperSightEnabled ? "true" : "false");
        this.hud.copperSightToggleButton.textContent = this.copperSightEnabled ? "Sight ✓" : "Sight (V)";
    }

    private readonly handleToggleHudInfo = (): void => {
        this.hudInfoMinimized = !this.hudInfoMinimized;
        localStorage.setItem("cradle_hud_info_minimized", this.hudInfoMinimized ? "1" : "0");
        this.applyHudMinimizedState();
    };

    private applyHudMinimizedState(): void {
        this.hud.hudDebugDetails.classList.toggle("hidden", this.hudInfoMinimized);
        this.hud.hudBottomBar.classList.toggle("minimized", this.hudInfoMinimized);
        this.hud.toggleHudInfoButton.textContent = this.hudInfoMinimized ? "Show Info" : "Hide Info";
    }

    private readonly handleToggleGoalEditor = (): void => {
        const willOpen = this.hud.goalEditor.classList.contains("hidden");
        this.hud.goalEditor.classList.toggle("hidden", !willOpen);
        this.hud.goalErrorText.classList.add("hidden");
        if (willOpen) {
            this.populateGoalEditorFromCore();
        }
    };

    private populateGoalEditorFromCore(): void {
        const json = this.selfCore?.targetAspectRatioJson;
        if (json) {
            try {
                const parsed = JSON.parse(json) as Record<string, number>;
                const entries = Object.entries(parsed).sort((a, b) => b[1] - a[1]);
                if (entries.length >= 1) {
                    this.hud.goalPrimarySelect.value = entries[0][0];
                    if (entries.length >= 2) {
                        this.hud.goalSecondarySelect.value = entries[1][0];
                        const pct = Math.min(95, Math.max(50, Math.round(entries[0][1] * 100 / 5) * 5));
                        this.hud.goalRatioSlider.value = pct.toString();
                    } else {
                        this.hud.goalSecondarySelect.value = "";
                    }
                }
            } catch {
                // Keep existing editor selections on parse failure.
            }
        } else if (this.selfCore) {
            this.hud.goalPrimarySelect.value = this.selfCore.coreAspect || "Fire";
            this.hud.goalSecondarySelect.value = "";
        }
        this.handleGoalPreviewUpdate();
    }

    private readonly handleGoalPreviewUpdate = (): void => {
        const primary = this.hud.goalPrimarySelect.value;
        const secondary = this.hud.goalSecondarySelect.value;
        const isMix = Boolean(secondary) && secondary !== primary;
        this.hud.goalRatioSliderRow.classList.toggle("hidden", !isMix);
        if (isMix) {
            const pct = Number.parseInt(this.hud.goalRatioSlider.value, 10) || 60;
            this.hud.goalRatioPreview.textContent = `${pct}% ${primary} / ${100 - pct}% ${secondary}`;
        }
    };

    private readonly handleSaveGoal = (): void => {
        const primary = this.hud.goalPrimarySelect.value;
        const secondary = this.hud.goalSecondarySelect.value;
        const mix: Record<string, number> = {};

        if (secondary && secondary !== primary) {
            const pct = Number.parseInt(this.hud.goalRatioSlider.value, 10) || 60;
            mix[primary] = pct / 100;
            mix[secondary] = (100 - pct) / 100;
        } else {
            mix[primary] = 1;
        }

        void this.onSetTargetRatio(mix).then((res) => {
            if (!res.success) {
                this.hud.goalErrorText.textContent = res.message;
                this.hud.goalErrorText.classList.remove("hidden");
            } else {
                this.hud.goalErrorText.classList.add("hidden");
                this.hud.goalEditor.classList.add("hidden");
            }
        });
    };

    private readonly handleClearGoal = (): void => {
        void this.onSetTargetRatio(null).then(() => {
            this.hud.goalErrorText.classList.add("hidden");
            this.hud.goalEditor.classList.add("hidden");
        });
    };

    private setBuildMode(enabled: boolean, kind: "admin" | "player" = "admin"): void {
        if (!enabled) {
            this.isBuildMode = false;
            this.buildModeKind = null;
        } else if (kind === "admin" && this.isAdminUser) {
            this.isBuildMode = true;
            this.buildModeKind = "admin";
        } else if (kind === "player") {
            this.isBuildMode = true;
            this.buildModeKind = "player";
        } else {
            this.isBuildMode = false;
            this.buildModeKind = null;
        }

        document.body.classList.toggle("build-mode-active", this.isBuildMode);
        document.body.classList.toggle("player-build-mode", this.buildModeKind === "player");
        this.hud.buildBar.classList.toggle("hidden", !this.isBuildMode);
        this.hud.buildToggleButton.classList.toggle("btn-build-active", this.buildModeKind === "admin");
        this.hud.buildToggleButton.textContent = this.buildModeKind === "admin" ? "Build ✓" : "Build";
        this.applyBuildPaletteForMode();

        if (!this.isBuildMode) {
            this.buildPointerId = null;
            this.lastPaintedKey = "";
            this.hoverTileX = null;
            this.hoverTileY = null;
        } else {
            const local = this.getLocalPlayer();
            if (local) {
                this.buildBrushZ = Math.round(local.targetZ * 2) / 2;
                this.updateBuildZLabel();
            }
            if (this.buildModeKind === "player" && !this.isPlayerBuildBrush(this.buildBrushType)) {
                this.selectBuildBrush("StoneWall");
            }
        }
    }

    private applyBuildPaletteForMode(): void {
        const playerOnly = this.buildModeKind === "player";
        this.hud.buildBrushPalette.querySelectorAll<HTMLButtonElement>(".build-brush-btn").forEach((btn) => {
            const allowed = btn.dataset.playerBuild === "1";
            btn.classList.toggle("hidden", playerOnly && !allowed);
        });
    }

    private isPlayerBuildBrush(tileType: string): boolean {
        return ["Inspect", "StoneWall", "WoodWall", "StoneFloor", "WoodFloor", "Railing",
            "StairsNorth", "StairsSouth", "StairsEast", "StairsWest", "HitchPost"].includes(tileType);
    }

    private selectBuildBrush(tileType: string): void {
        this.buildBrushType = tileType;
        this.hud.buildBrushPalette.querySelectorAll<HTMLButtonElement>(".build-brush-btn").forEach((btn) => {
            btn.classList.toggle("active", btn.dataset.tileType === tileType);
        });
    }

    private togglePlayerBuildMode(): void {
        if (this.buildModeKind === "player") {
            this.setBuildMode(false);
            this.showCastToast("Build mode closed.", false);
            return;
        }
        this.setBuildMode(true, "player");
        this.showCastToast("Build mode: stone needs Rough Stone, wood needs Cut Wood (in reach).", false);
    }

    private updateBuildZLabel(): void {
        const sign = this.buildBrushZ > 0 ? "+" : "";
        this.hud.buildZLabel.textContent = `${sign}${this.buildBrushZ.toFixed(2).replace(/0$/, "")}`;
    }

    private readonly handleBuildToggle = (): void => {
        if (this.buildModeKind === "admin") {
            this.setBuildMode(false);
        } else {
            this.setBuildMode(true, "admin");
        }
    };

    private readonly handleBuildDone = (): void => {
        this.setBuildMode(false);
    };

    private readonly handleBuildZDown = (): void => {
        this.buildBrushZ = Math.max(-8, Math.round((this.buildBrushZ - 0.5) * 4) / 4);
        this.updateBuildZLabel();
    };

    private readonly handleBuildZUp = (): void => {
        this.buildBrushZ = Math.min(16, Math.round((this.buildBrushZ + 0.5) * 4) / 4);
        this.updateBuildZLabel();
    };

    private readonly handleBuildZMatch = (): void => {
        const local = this.getLocalPlayer();
        if (local) {
            this.buildBrushZ = Math.round(local.targetZ * 4) / 4;
            this.updateBuildZLabel();
        }
    };

    private readonly handleBrushPaletteClick = (event: MouseEvent): void => {
        const btn = (event.target as HTMLElement | null)?.closest<HTMLButtonElement>("button[data-tile-type]");
        if (!btn || !btn.dataset.tileType) {
            return;
        }
        this.buildBrushType = btn.dataset.tileType;
        this.hud.buildBrushPalette.querySelectorAll<HTMLButtonElement>("button[data-tile-type]").forEach((b) => {
            b.classList.toggle("active", b === btn);
        });
    };

    private syncTerrainOverrides(vertices: TerrainVertexSnapshot[] | null | undefined): void {
        this.terrainOverrides.clear();
        if (!vertices) {
            return;
        }
        for (const v of vertices) {
            this.terrainOverrides.set(`${v.vertexX},${v.vertexY}`, v.z);
        }
    }

    /**
     * Keep-until-replace tile apply: never clear before the full generation arrives.
     * Slices upsert immediately; prune only when offset+count >= total (or bare full array).
     */
    private applyWorldTilePayload(snapshot: WorldStateSnapshot): void {
        const stream = snapshot.tileStream;
        const tiles = snapshot.worldTiles;
        if (!stream) {
            // null/omitted = unchanged; array without stream = dirty patch (upsert / Empty deletes).
            // Full neighborhood replace only happens via tileStream generations.
            if (Array.isArray(tiles) && tiles.length > 0) {
                this.applyWorldTilePatches(tiles);
            }
            return;
        }

        const isNewGeneration = stream.replace && stream.offset === 0;
        if (isNewGeneration) {
            this.tileSyncGeneration = stream.generation;
            this.tileSyncSeenKeys.clear();
            this.tileSyncActive = true;
        } else if (stream.offset === 0 && !stream.replace) {
            // Soft seam / delta: upsert only — keep remapped tip tiles; do not prune-to-seen.
            this.tileSyncGeneration = stream.generation;
            this.tileSyncActive = false;
            this.tileSyncSeenKeys.clear();
        } else if (this.tileSyncActive && stream.generation !== this.tileSyncGeneration) {
            // Stale drip from an aborted generation — ignore.
            return;
        }

        if (Array.isArray(tiles) && tiles.length > 0) {
            this.upsertWorldTiles(tiles, this.tileSyncActive);
        }

        const received = stream.offset + (Array.isArray(tiles) ? tiles.length : 0);
        if (this.tileSyncActive && stream.total >= 0 && received >= stream.total) {
            this.commitWorldTileGeneration();
        }
    }

    /**
     * Soft zone seam (Option 3): remap from-zone geometry into destination coords so the
     * camera/road stay continuous across the tip. Returns false when no tip handoff matches
     * (hub travel) — caller should hard-clear.
     */
    private applySoftZoneSeamHandoff(
        fromZoneId: string,
        toZoneId: string,
        fromX: number,
        fromY: number
    ): boolean {
        const handoff = findHandoffForSoftTransfer(fromZoneId, toZoneId, fromX, fromY);
        if (!handoff) {
            return false;
        }

        const remapPoint = (x: number, y: number) => remapFromToDest(handoff, x, y);

        const remappedTiles = this.worldTiles.map((tile) => {
            const p = remapPoint(tile.tileX + 0.5, tile.tileY + 0.5);
            return {
                ...tile,
                tileX: Math.floor(p.x),
                tileY: Math.floor(p.y)
            };
        });
        this.replaceWorldTiles(remappedTiles);

        const nextTerrain: Array<[string, number]> = [];
        for (const [key, z] of this.terrainOverrides) {
            const comma = key.indexOf(",");
            if (comma < 0) {
                continue;
            }
            const vx = Number(key.slice(0, comma));
            const vy = Number(key.slice(comma + 1));
            if (!Number.isFinite(vx) || !Number.isFinite(vy)) {
                continue;
            }
            const p = remapPoint(vx, vy);
            nextTerrain.push([`${Math.round(p.x)},${Math.round(p.y)}`, z]);
        }
        this.terrainOverrides.clear();
        for (const [key, z] of nextTerrain) {
            this.terrainOverrides.set(key, z);
        }

        for (const entity of this.entities.values()) {
            const render = remapPoint(entity.renderX, entity.renderY);
            const target = remapPoint(entity.targetX, entity.targetY);
            entity.renderX = render.x;
            entity.renderY = render.y;
            entity.targetX = target.x;
            entity.targetY = target.y;
            entity.chunkX = Math.floor(entity.renderX / CHUNK_SIZE_UNITS);
            entity.chunkY = Math.floor(entity.renderY / CHUNK_SIZE_UNITS);
            entity.zoneId = toZoneId;
        }

        this.npcs = this.npcs.map((n) => {
            const p = remapPoint(n.x, n.y);
            return {
                ...n,
                x: p.x,
                y: p.y,
                chunkX: Math.floor(p.x / CHUNK_SIZE_UNITS),
                chunkY: Math.floor(p.y / CHUNK_SIZE_UNITS)
            };
        });

        this.worldContainers = this.worldContainers.map((c) => {
            const p = remapPoint(c.x, c.y);
            return { ...c, x: p.x, y: p.y };
        });

        // Zone-scoped ambient (wrong aspect mix across seams) — clear; hot packets refill.
        this.auraCells = [];
        this.worldFields = [];
        this.activeEffects = [];
        this.forgedConstructs = [];
        this.rulerZones = [];
        this.damageEvents = [];
        this.tileSyncActive = false;
        this.tileSyncSeenKeys.clear();
        this.lastAppliedChunkX = Number.NaN;
        this.lastAppliedChunkY = Number.NaN;
        return true;
    }

    private static worldTileKey(tile: WorldTileSnapshot): string {
        return `${tile.tileX}|${tile.tileY}|${tile.z}`;
    }

    /** Hot NPC pose/vitals patches — merge onto the catalog from the last full replace. */
    private applyNpcMotions(motions: WorldNpcMotionSnapshot[]): void {
        if (motions.length === 0) {
            return;
        }

        const byId = new Map<string, number>();
        for (let i = 0; i < this.npcs.length; i++) {
            byId.set(this.npcs[i].npcId, i);
        }

        for (const motion of motions) {
            const index = byId.get(motion.npcId);
            if (index === undefined) {
                continue;
            }

            const prev = this.npcs[index];
            this.npcs[index] = {
                ...prev,
                x: motion.x,
                y: motion.y,
                z: motion.z,
                facingX: motion.facingX,
                facingY: motion.facingY,
                chunkX: motion.chunkX,
                chunkY: motion.chunkY,
                health: motion.health,
                currentDuty: motion.currentDuty,
                isHostile: motion.isHostile,
                canTalk: motion.canTalk,
                isAlive: motion.isAlive
            };
        }
    }

    /** Dirty server patches: upsert live tiles; Empty removes the cell without wiping the neighborhood. */
    private applyWorldTilePatches(tiles: WorldTileSnapshot[]): void {
        for (const tile of tiles) {
            const key = WorldCanvasRenderer.worldTileKey(tile);
            if (tile.tileType === "Empty") {
                this.removeWorldTileByKey(key);
                continue;
            }
            const existingIndex = this.worldTileIndexByKey.get(key);
            if (existingIndex !== undefined) {
                this.worldTiles[existingIndex] = tile;
            } else {
                this.worldTileIndexByKey.set(key, this.worldTiles.length);
                this.worldTiles.push(tile);
            }
            this.worldTileByKey.set(key, tile);
        }
    }

    /** Drop live tiles whose chunk left the perception neighborhood after a walk. */
    private pruneTilesOutsideNeighborhood(centerChunkX: number, centerChunkY: number, radius: number): void {
        const minChunkX = centerChunkX - radius;
        const maxChunkX = centerChunkX + radius;
        const minChunkY = centerChunkY - radius;
        const maxChunkY = centerChunkY + radius;
        const doomed: string[] = [];
        for (const tile of this.worldTiles) {
            const cx = Math.floor(tile.tileX / CHUNK_SIZE_UNITS);
            const cy = Math.floor(tile.tileY / CHUNK_SIZE_UNITS);
            if (cx < minChunkX || cx > maxChunkX || cy < minChunkY || cy > maxChunkY) {
                doomed.push(WorldCanvasRenderer.worldTileKey(tile));
            }
        }
        for (const key of doomed) {
            this.removeWorldTileByKey(key);
        }
    }

    private removeWorldTileByKey(key: string): void {
        const index = this.worldTileIndexByKey.get(key);
        if (index === undefined) {
            return;
        }
        const last = this.worldTiles.length - 1;
        if (index !== last) {
            const swapped = this.worldTiles[last];
            this.worldTiles[index] = swapped;
            this.worldTileIndexByKey.set(WorldCanvasRenderer.worldTileKey(swapped), index);
        }
        this.worldTiles.pop();
        this.worldTileIndexByKey.delete(key);
        this.worldTileByKey.delete(key);
        this.tileSyncSeenKeys.delete(key);
    }

    private upsertWorldTiles(tiles: WorldTileSnapshot[], trackSeen: boolean): void {
        // O(slice) updates — avoid rebuilding the full neighborhood array on every drip (Ping spike source).
        for (const tile of tiles) {
            const key = WorldCanvasRenderer.worldTileKey(tile);
            const existingIndex = this.worldTileIndexByKey.get(key);
            if (existingIndex !== undefined) {
                this.worldTiles[existingIndex] = tile;
            } else {
                this.worldTileIndexByKey.set(key, this.worldTiles.length);
                this.worldTiles.push(tile);
            }
            this.worldTileByKey.set(key, tile);
            if (trackSeen) {
                this.tileSyncSeenKeys.add(key);
            }
        }
    }

    private replaceWorldTiles(tiles: WorldTileSnapshot[]): void {
        this.worldTileByKey.clear();
        this.worldTileIndexByKey.clear();
        this.tileSyncSeenKeys.clear();
        this.tileSyncActive = false;
        this.worldTiles = [];
        for (const tile of tiles) {
            const key = WorldCanvasRenderer.worldTileKey(tile);
            this.worldTileIndexByKey.set(key, this.worldTiles.length);
            this.worldTiles.push(tile);
            this.worldTileByKey.set(key, tile);
        }
    }

    private commitWorldTileGeneration(): void {
        if (!this.tileSyncActive) {
            return;
        }
        const next: WorldTileSnapshot[] = [];
        const nextMap = new Map<string, WorldTileSnapshot>();
        const nextIndex = new Map<string, number>();
        for (const key of this.tileSyncSeenKeys) {
            const tile = this.worldTileByKey.get(key);
            if (!tile) {
                continue;
            }
            nextIndex.set(key, next.length);
            next.push(tile);
            nextMap.set(key, tile);
        }
        this.worldTiles = next;
        this.worldTileByKey.clear();
        this.worldTileIndexByKey.clear();
        for (const [key, tile] of nextMap) {
            this.worldTileByKey.set(key, tile);
            this.worldTileIndexByKey.set(key, nextIndex.get(key)!);
        }
        this.tileSyncSeenKeys.clear();
        this.tileSyncActive = false;
    }

    private getTerrainHeight(worldX: number, worldY: number): number {
        return sampleTerrainHeight(this.currentZoneId, worldX, worldY, this.terrainOverrides);
    }

    private getTerrainVertexHeight(vx: number, vy: number): number {
        return getTerrainVertexZ(this.currentZoneId, vx, vy, this.terrainOverrides);
    }

    /** Draw/sort/cull Z for natural props — grounds legacy Z=0 flora on hills. */
    private getNaturalPropWorldZ(tile: WorldTileSnapshot): number {
        const groundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
        return resolveGroundedPropZ(tile.tileType, tile.z, groundZ);
    }

    private getTileWorldZ(tile: WorldTileSnapshot): number {
        return this.isNaturalProp(tile.tileType) ? this.getNaturalPropWorldZ(tile) : tile.z;
    }

    private isTerrainSculptBrush(brushType: string): boolean {
        return (
            brushType === "TerrainRaise" ||
            brushType === "TerrainLower" ||
            brushType === "TerrainFlatten" ||
            brushType === "TerrainReset"
        );
    }

    private screenToTerrainVertex(clientX: number, clientY: number): { vertexX: number; vertexY: number } {
        const rect = this.canvas.getBoundingClientRect();
        const sx = clientX - rect.left;
        const sy = clientY - rect.top;
        const worldX = this.cameraX + (sx - this.viewportWidth * 0.5) / PIXELS_PER_UNIT;

        // 2-pass height refinement so clicking a sloped hill selects the exact terrain vertex under the cursor.
        let estZ = this.cameraZ;
        let worldY = this.cameraY + (sy - this.viewportHeight * 0.5) / PIXELS_PER_UNIT;
        for (let i = 0; i < 2; i++) {
            const adjustedSy = sy + (estZ - this.cameraZ) * ELEVATION_PX;
            worldY = this.cameraY + (adjustedSy - this.viewportHeight * 0.5) / PIXELS_PER_UNIT;
            estZ = this.getTerrainHeight(worldX, worldY);
        }

        return {
            vertexX: Math.round(worldX),
            vertexY: Math.round(worldY)
        };
    }

    private screenToWorldTile(clientX: number, clientY: number, targetZ: number): { tileX: number; tileY: number } {
        const rect = this.canvas.getBoundingClientRect();
        const sx = clientX - rect.left;
        const sy = clientY - rect.top;
        const worldX = this.cameraX + (sx - this.viewportWidth * 0.5) / PIXELS_PER_UNIT;
        const adjustedSy = sy + (targetZ - this.cameraZ) * ELEVATION_PX;
        const worldY = this.cameraY + (adjustedSy - this.viewportHeight * 0.5) / PIXELS_PER_UNIT;
        return {
            tileX: Math.floor(worldX),
            tileY: Math.floor(worldY)
        };
    }

    private paintTileAtPointer(clientX: number, clientY: number): void {
        if (this.isTerrainSculptBrush(this.buildBrushType)) {
            if (this.buildModeKind === "player") {
                this.showCastToast("Use Dig / Raise / Flatten on your shovel for terrain.", true);
                return;
            }
            const { vertexX, vertexY } = this.screenToTerrainVertex(clientX, clientY);
            this.hoverTileX = vertexX;
            this.hoverTileY = vertexY;
            const key = `terrain:${vertexX},${vertexY},${this.buildBrushType}`;
            if (key === this.lastPaintedKey) {
                return;
            }
            this.lastPaintedKey = key;
            const mode =
                this.buildBrushType === "TerrainRaise"
                    ? "Raise"
                    : this.buildBrushType === "TerrainLower"
                        ? "Lower"
                        : this.buildBrushType === "TerrainFlatten"
                            ? "Flatten"
                            : "Reset";
            void this.onSculptTerrain(vertexX, vertexY, mode, this.buildBrushZ).then((res) => {
                if (!res.success && res.message) {
                    this.showCastToast(res.message, true);
                }
            });
            return;
        }

        const { tileX, tileY } = this.screenToWorldTile(clientX, clientY, this.buildBrushZ);
        this.hoverTileX = tileX;
        this.hoverTileY = tileY;
        const key = `${tileX},${tileY},${this.buildBrushZ},${this.buildBrushType}`;
        if (key === this.lastPaintedKey) {
            return;
        }
        this.lastPaintedKey = key;

        if (this.buildModeKind === "player") {
            if (!this.isPlayerBuildBrush(this.buildBrushType) || this.buildBrushType === "Inspect") {
                return;
            }
            if (!this.onBuildWorldTile) {
                this.showCastToast("Build is not available.", true);
                return;
            }
            void this.onBuildWorldTile(tileX, tileY, this.buildBrushZ, this.buildBrushType).then((res) => {
                this.showCastToast(res.message, !res.success);
                if (res.success) {
                    this.beginActionTimerFromMessage(res.message, "Building…");
                }
            });
            return;
        }

        void this.onSetWorldTile(tileX, tileY, this.buildBrushZ, this.buildBrushType).then((res) => {
            if (!res.success && res.message) {
                this.showCastToast(res.message, true);
            }
        });
    }

    private readonly handleCanvasContextMenu = (event: MouseEvent): void => {
        event.preventDefault();
    };

    private readonly handleCloseInspect = (): void => {
        this.clearInspectSelection();
    };

    private clearInspectSelection(): void {
        this.inspectedTarget = null;
        this.lastInspectRenderKey = "";
        this.hud.inspectCard.classList.add("hidden");
        this.hud.inspectBody.innerHTML = "";
    }

    private readonly handleCanvasPointerDown = (event: PointerEvent): void => {
        if (this.inputPaused) {
            return;
        }

        // Right-click (desktop) ALWAYS inspects; left-click/tap inspects whenever outside Build Mode
        // OR when the Admin "Inspect" brush is selected!
        if (event.button === 2) {
            event.preventDefault();
            this.inspectAtClientPoint(event.clientX, event.clientY);
            return;
        }

        if (event.button !== 0 && event.pointerType === "mouse") {
            return;
        }

        if (!this.isBuildMode || this.buildBrushType === "Inspect") {
            event.preventDefault();
            this.inspectAtClientPoint(event.clientX, event.clientY);
            return;
        }

        event.preventDefault();
        this.buildPointerId = event.pointerId;
        this.lastPaintedKey = "";
        this.paintTileAtPointer(event.clientX, event.clientY);
    };

    private readonly handleCanvasPointerMove = (event: PointerEvent): void => {
        if (!this.isBuildMode || this.inputPaused) {
            return;
        }
        if (this.buildBrushType === "Inspect") {
            this.hoverTileX = null;
            this.hoverTileY = null;
            return;
        }
        if (this.isTerrainSculptBrush(this.buildBrushType)) {
            const { vertexX, vertexY } = this.screenToTerrainVertex(event.clientX, event.clientY);
            this.hoverTileX = vertexX;
            this.hoverTileY = vertexY;
        } else {
            const { tileX, tileY } = this.screenToWorldTile(event.clientX, event.clientY, this.buildBrushZ);
            this.hoverTileX = tileX;
            this.hoverTileY = tileY;
        }
        if (this.buildPointerId === event.pointerId) {
            event.preventDefault();
            this.paintTileAtPointer(event.clientX, event.clientY);
        }
    };

    private inspectAtClientPoint(clientX: number, clientY: number): void {
        const rect = this.canvas.getBoundingClientRect();
        const sx = clientX - rect.left;
        const sy = clientY - rect.top;
        const w = this.viewportWidth;
        const h = this.viewportHeight;
        const localPlayer = this.getLocalPlayer();
        const selfZ = localPlayer?.renderZ ?? 0;
        const selfTerrainZ = localPlayer ? this.getTerrainHeight(localPlayer.renderX, localPlayer.renderY) : 0;
        const isUnderground = selfZ < selfTerrainZ - 0.15;

        // 1. Check visible Player / Entity hits first (future NPCs & items slot in right here!)
        let bestEntity: WorldEntityView | null = null;
        let bestEntityDist = 26;
        for (const entity of this.entities.values()) {
            const eTerrainZ = this.getTerrainHeight(entity.renderX, entity.renderY);
            if (
                !entity.isLocal &&
                !isWorldObjectVisible(
                    entity.renderZ,
                    eTerrainZ,
                    selfZ,
                    selfTerrainZ,
                    this.upperLayerVisibility
                )
            ) {
                continue;
            }
            const ex = this.worldToScreenX(entity.renderX, w);
            const ey = this.worldToScreenY(entity.renderY, h, entity.renderZ);
            const d = Math.hypot(sx - ex, sy - ey);
            if (d <= bestEntityDist) {
                bestEntityDist = d;
                bestEntity = entity;
            }
        }

        if (bestEntity) {
            this.faceTowardWorldPoint(bestEntity.renderX, bestEntity.renderY);
            this.inspectedTarget = {
                kind: "entity",
                entityId: bestEntity.id,
                tileX: Math.floor(bestEntity.renderX),
                tileY: Math.floor(bestEntity.renderY),
                focusZ: bestEntity.renderZ
            };
            this.renderInspectCard(true);
            return;
        }

        // 1.25 NPCs (villagers, guards, vermin)
        let bestNpc: WorldNpcSnapshot | null = null;
        let bestNpcDist = 28;
        for (const npc of this.npcs) {
            if (!npc.isAlive) {
                continue;
            }
            const nTerrainZ = this.getTerrainHeight(npc.x, npc.y);
            if (!isWorldObjectVisible(npc.z, nTerrainZ, selfZ, selfTerrainZ, this.upperLayerVisibility)) {
                continue;
            }
            const nx = this.worldToScreenX(npc.x, w);
            const ny = this.worldToScreenY(npc.y, h, npc.z);
            const d = Math.hypot(sx - nx, sy - ny);
            if (d <= bestNpcDist) {
                bestNpcDist = d;
                bestNpc = npc;
            }
        }
        if (bestNpc) {
            this.faceTowardWorldPoint(bestNpc.x, bestNpc.y);
            this.inspectedTarget = {
                kind: "npc",
                npcId: bestNpc.npcId,
                tileX: Math.floor(bestNpc.x),
                tileY: Math.floor(bestNpc.y),
                focusZ: bestNpc.z
            };
            this.renderInspectCard(true);
            return;
        }

        // 1.5 Check World Storage Containers (Chests, Carts, Pack Animals, ground drops)
        for (const wc of this.worldContainers) {
            const wcZ = wc.z ?? 0;
            const wcGroundZ = this.getTerrainHeight(wc.x, wc.y);
            if (!isWorldObjectVisible(wcZ, wcGroundZ, selfZ, selfTerrainZ, this.upperLayerVisibility)) {
                continue;
            }
            const cx = this.worldToScreenX(wc.x, w);
            const cy = this.worldToScreenY(wc.y, h, wcZ);
            if (Math.hypot(sx - cx, sy - cy) <= 28) {
                this.faceTowardWorldPoint(wc.x, wc.y);
                this.inspectedTarget = {
                    kind: "container",
                    containerId: wc.containerId,
                    tileX: Math.floor(wc.x),
                    tileY: Math.floor(wc.y),
                    focusZ: wcZ
                };
                this.renderInspectCard(true);
                return;
            }
        }

        // 2. Check active Forged Constructs
        for (const c of this.forgedConstructs) {
            const cZ = c.z ?? 0;
            const cTerrainZ = this.getTerrainHeight(c.x, c.y);
            if (!isWorldObjectVisible(cZ, cTerrainZ, selfZ, selfTerrainZ, this.upperLayerVisibility)) {
                continue;
            }
            const cx = this.worldToScreenX(c.x, w);
            const cy = this.worldToScreenY(c.y, h, cZ);
            if (Math.hypot(sx - cx, sy - cy) <= Math.max(22, c.radius * PIXELS_PER_UNIT * 0.55)) {
                this.faceTowardWorldPoint(c.x, c.y);
                this.inspectedTarget = {
                    kind: "construct",
                    constructId: c.constructId,
                    tileX: Math.floor(c.x),
                    tileY: Math.floor(c.y),
                    focusZ: cZ
                };
                this.renderInspectCard(true);
                return;
            }
        }

        // 3. Check 3D World Tiles front-to-back (highest visible Z -> lowest Z) so tapping a 2nd-story floor
        //    or wall selects that exact elevated column cleanly!
        const s = PIXELS_PER_UNIT;
        const visibleTiles = this.worldTiles
            .filter((t) => {
                const worldZ = this.getTileWorldZ(t);
                const tileGroundZ = this.getTerrainHeight(t.tileX + 0.5, t.tileY + 0.5);
                const isSubterranean = worldZ < tileGroundZ - 0.15;
                if (!isUnderground && isSubterranean && !(this.isStairType(t.tileType) && worldZ + 1.0 >= tileGroundZ - 0.05)) {
                    return false;
                }
                const isElevatedAboveGround = worldZ > tileGroundZ + 0.25;
                const isAbove = worldZ - selfZ > 0.30 || (isUnderground && worldZ >= selfTerrainZ - 0.01);
                if (isAbove && this.upperLayerVisibility <= 0.02 && (isUnderground || isElevatedAboveGround)) {
                    return false;
                }
                return true;
            })
            .sort((a, b) => this.getTileWorldZ(b) - this.getTileWorldZ(a) || b.tileY - a.tileY);

        for (const tile of visibleTiles) {
            const worldZ = this.getTileWorldZ(tile);
            const tx = this.worldToScreenX(tile.tileX, w);
            const ty = this.worldToScreenY(tile.tileY, h, worldZ);
            const topPad = this.tileClickTopPad(tile.tileType);
            if (sx >= tx && sx <= tx + s && sy >= ty - topPad && sy <= ty + s) {
                this.faceTowardWorldPoint(tile.tileX + 0.5, tile.tileY + 0.5);
                this.inspectedTarget = {
                    kind: "tile",
                    tileX: tile.tileX,
                    tileY: tile.tileY,
                    // Keep stored SQL Z for erase/repair lookups; render uses grounded worldZ above.
                    focusZ: tile.z
                };
                this.renderInspectCard(true);
                return;
            }
        }

        // 4. Check active Ruler Domains
        for (const rz of this.rulerZones) {
            const rx = this.worldToScreenX(rz.centerX, w);
            const ry = this.worldToScreenY(rz.centerY, h, rz.centerZ ?? 0);
            if (Math.hypot(sx - rx, sy - ry) <= Math.max(26, rz.radius * PIXELS_PER_UNIT * 0.45)) {
                this.faceTowardWorldPoint(rz.centerX, rz.centerY);
                this.inspectedTarget = {
                    kind: "ruler",
                    rulerZoneId: rz.zoneEffectId,
                    tileX: Math.floor(rz.centerX),
                    tileY: Math.floor(rz.centerY),
                    focusZ: rz.centerZ ?? 0
                };
                this.renderInspectCard(true);
                return;
            }
        }

        // 5. Fallback: Inspect the open rolling terrain cell under the tap/cursor!
        const worldX = this.cameraX + (sx - w * 0.5) / PIXELS_PER_UNIT;
        let estZ = this.cameraZ;
        let worldY = this.cameraY + (sy - h * 0.5) / PIXELS_PER_UNIT;
        for (let i = 0; i < 2; i++) {
            const adjustedSy = sy + (estZ - this.cameraZ) * ELEVATION_PX;
            worldY = this.cameraY + (adjustedSy - h * 0.5) / PIXELS_PER_UNIT;
            estZ = this.getTerrainHeight(worldX, worldY);
        }
        const tileX = Math.floor(worldX);
        const tileY = Math.floor(worldY);
        const groundZ = this.getTerrainHeight(tileX + 0.5, tileY + 0.5);
        this.faceTowardWorldPoint(worldX, worldY);
        this.inspectedTarget = {
            kind: "tile",
            tileX,
            tileY,
            focusZ: groundZ
        };
        this.renderInspectCard(true);
    }

    /** Soft face-toward on world click/inspect so aim updates without forcing a move. */
    private faceTowardWorldPoint(worldX: number, worldY: number): void {
        if (this.inputPaused) {
            return;
        }

        const local = this.getLocalPlayer();
        if (!local) {
            return;
        }

        const dx = worldX - local.renderX;
        const dy = worldY - local.renderY;
        const len = Math.hypot(dx, dy);
        if (len < 0.08) {
            return;
        }

        const fx = dx / len;
        const fy = dy / len;
        this.keyboardFacingAngle = Math.atan2(fy, fx);
        this.keyboardFacingReady = true;
        local.facingX = fx;
        local.facingY = fy;

        const qfx = Math.round(fx * 20) / 20;
        const qfy = Math.round(fy * 20) / 20;
        const qx = this.lastSentMoveX;
        const qy = this.lastSentMoveY;
        this.lastSentFacingX = qfx;
        this.lastSentFacingY = qfy;
        this.lastSentHasFacing = true;
        this.lastInputSentAt = performance.now();
        this.onInputChanged(qx, qy, qfx, qfy);
    }

    private findAuraCellAt(worldX: number, worldY: number, worldZ: number): VitalAuraCell | null {
        if (!this.auraCells || this.auraCells.length === 0) {
            return null;
        }
        let best: VitalAuraCell | null = null;
        let bestScore = Number.POSITIVE_INFINITY;
        for (const cell of this.auraCells) {
            const half = cell.cellSize * 0.5 + 0.1;
            if (Math.abs(worldX - cell.centerX) <= half && Math.abs(worldY - cell.centerY) <= half) {
                const dz = Math.abs((cell.centerZ ?? 0) - worldZ);
                if (dz < bestScore && dz <= 1.2) {
                    bestScore = dz;
                    best = cell;
                }
            }
        }
        return best;
    }

    private renderInspectCard(force: boolean): void {
        const target = this.inspectedTarget;
        if (!target) {
            this.hud.inspectCard.classList.add("hidden");
            return;
        }

        const localPlayer = this.getLocalPlayer();
        const selfZ = localPlayer?.renderZ ?? 0;

        if (target.kind === "entity" && target.entityId) {
            const entity = this.entities.get(target.entityId);
            if (!entity) {
                this.clearInspectSelection();
                return;
            }
            target.tileX = Math.floor(entity.renderX);
            target.tileY = Math.floor(entity.renderY);
            target.focusZ = entity.renderZ;

            const dist = localPlayer
                ? Math.hypot(entity.renderX - localPlayer.renderX, entity.renderY - localPlayer.renderY)
                : 0;
            const key = `ent:${entity.id}:${entity.stage}:${entity.activeAction}:${entity.isBurned}:${entity.activeEnforcerTarget ?? ""}:${entity.targetX.toFixed(1)},${entity.targetY.toFixed(1)},${entity.targetZ.toFixed(1)}:${this.isAdminUser}`;
            if (!force && key === this.lastInspectRenderKey) {
                return;
            }
            this.lastInspectRenderKey = key;

            this.hud.inspectCard.classList.remove("hidden");
            this.hud.inspectTitle.textContent = entity.isLocal ? `${entity.name} (You)` : entity.name;
            this.hud.inspectBadge.textContent = entity.stage;
            this.hud.inspectBadge.className = "badge badge-ok";

            const activity = entity.isBurned
                ? "Channels Burned"
                : entity.activeAction === "Cycle"
                    ? "Cycling Vital Aura"
                    : entity.activeAction === "Focus"
                        ? "Focusing Core"
                        : "Exploring";

            const rows: [string, string][] = [
                ["Type", "Sacred Artist (Player)"],
                ["Health", `${Math.round(entity.health)} / ${Math.round(entity.maxHealth)}`],
                ["Activity", activity]
            ];
            if (entity.activeEnforcerTarget) {
                rows.push(["Enforcer", `${entity.activeEnforcerAspect ?? ""} ${entity.activeEnforcerTarget}`.trim()]);
            }
            if (!entity.isLocal) {
                rows.push(["Distance", `${dist.toFixed(1)} units`]);
            }
            if (this.isAdminUser) {
                rows.push(["Position", `(${entity.targetX.toFixed(2)}, ${entity.targetY.toFixed(2)}, Z:${entity.targetZ.toFixed(2)})`]);
                rows.push(["Chunk", `(${entity.chunkX}, ${entity.chunkY})`]);
                rows.push(["Character ID", entity.id.slice(0, 8)]);
            }

            this.hud.inspectBody.innerHTML = "";
            this.hud.inspectBody.appendChild(this.buildKvGrid(rows));
            return;
        }

        if (target.kind === "npc" && target.npcId) {
            const npc = this.npcs.find((n) => n.npcId === target.npcId);
            if (!npc || !npc.isAlive) {
                this.clearInspectSelection();
                return;
            }
            target.tileX = Math.floor(npc.x);
            target.tileY = Math.floor(npc.y);
            target.focusZ = npc.z;
            const dist = localPlayer
                ? Math.hypot(npc.x - localPlayer.renderX, npc.y - localPlayer.renderY)
                : 0;
            const key = `npc:${npc.npcId}:${npc.currentDuty}:${npc.health}:${npc.canTalk}:${npc.offersShop}`;
            if (!force && key === this.lastInspectRenderKey) {
                return;
            }
            this.lastInspectRenderKey = key;

            this.hud.inspectCard.classList.remove("hidden");
            this.hud.inspectTitle.textContent = npc.name;
            this.hud.inspectBadge.textContent = npc.role;
            this.hud.inspectBadge.className = npc.isHostile ? "badge badge-danger" : "badge badge-ok";

            const rows: [string, string][] = [
                ["Type", "NPC"],
                ["Duty", npc.currentDuty],
                ["Health", `${Math.round(npc.health)} / ${Math.round(npc.maxHealth)}`],
                ["Distance", `${dist.toFixed(1)} units`]
            ];
            if (npc.offersShop) {
                rows.push(["Trade", "Shop open"]);
            }

            this.hud.inspectBody.innerHTML = "";
            this.hud.inspectBody.appendChild(this.buildKvGrid(rows));

            if (npc.canTalk && this.onTalkToNpc) {
                const talkBtn = document.createElement("button");
                talkBtn.type = "button";
                talkBtn.className = "btn-primary btn-compact";
                talkBtn.textContent = npc.offersShop ? "Talk / Shop" : "Talk";
                talkBtn.style.marginTop = "0.55rem";
                talkBtn.addEventListener("click", () => this.onTalkToNpc!(npc.npcId));
                this.hud.inspectBody.appendChild(talkBtn);
            }
            return;
        }

        if (target.kind === "construct" && target.constructId) {
            const c = this.forgedConstructs.find((x) => x.constructId === target.constructId);
            if (!c) {
                this.clearInspectSelection();
                return;
            }
            const key = `con:${c.constructId}:${Math.round(c.remainingRatio * 20)}:${this.isAdminUser}`;
            if (!force && key === this.lastInspectRenderKey) {
                return;
            }
            this.lastInspectRenderKey = key;

            this.hud.inspectCard.classList.remove("hidden");
            this.hud.inspectTitle.textContent = c.name;
            this.hud.inspectBadge.textContent = `${c.aspect} Forger`;
            this.hud.inspectBadge.className = "badge badge-admin";

            const rows: [string, string][] = [
                ["Shape", c.shape],
                ["Stability", `${Math.round(c.remainingRatio * 100)}%`]
            ];
            if (this.isAdminUser) {
                rows.push(["Position", `(${c.x.toFixed(2)}, ${c.y.toFixed(2)}, Z:${(c.z ?? 0).toFixed(2)})`]);
            }
            this.hud.inspectBody.innerHTML = "";
            this.hud.inspectBody.appendChild(this.buildKvGrid(rows));
            return;
        }

        if (target.kind === "container" && target.containerId) {
            const wc = this.worldContainers.find((x) => x.containerId === target.containerId);
            if (!wc) {
                this.clearInspectSelection();
                return;
            }
            const dist = localPlayer ? Math.hypot(wc.x - localPlayer.renderX, wc.y - localPlayer.renderY) : 0;
            const inReach = dist <= 3.5 && Math.abs((wc.z ?? 0) - selfZ) <= 1.25;
            const key = `wc:${wc.containerId}:${wc.itemCount}:${wc.isFollowing}:${wc.x.toFixed(1)},${wc.y.toFixed(1)}:${inReach}`;
            if (!force && key === this.lastInspectRenderKey) {
                return;
            }
            this.lastInspectRenderKey = key;

            this.hud.inspectCard.classList.remove("hidden");
            const isGround = wc.containerType === "GroundItem";
            const qtySuffix = isGround && (wc.quantity ?? 0) > 1 ? ` ×${wc.quantity}` : "";
            this.hud.inspectTitle.textContent = `${wc.name}${qtySuffix}`;
            const livestockProfiles = new Set([
                "Chicken", "Sheep", "Goat", "Cow",
                "FireSheep", "LifeGoat", "WaterChicken", "EarthCow"
            ]);
            const isLivestock = wc.containerType === "PackAnimal" &&
                !!wc.haulerProfile &&
                livestockProfiles.has(wc.haulerProfile);
            const typeLabel = isGround
                ? "Placed Item"
                : wc.containerType === "WorldChest"
                    ? "Chest"
                    : isLivestock
                        ? "Livestock"
                        : wc.containerType === "PackAnimal"
                            ? "Pack Animal"
                            : wc.containerType === "Workbench"
                                ? "Workbench"
                                : wc.containerType === "Sawmill"
                                    ? "Sawmill"
                                    : wc.containerType === "Forge"
                                        ? "Forge"
                                        : "Cart";
            this.hud.inspectBadge.textContent = wc.isFollowing ? `${typeLabel} • Following` : typeLabel;
            this.hud.inspectBadge.className = inReach ? "badge badge-ok" : "badge badge-warn";

            const isHauler = wc.containerType === "Cart" || wc.containerType === "PackAnimal";
            const isCraftStation =
                wc.containerType === "Workbench" ||
                wc.containerType === "Sawmill" ||
                wc.containerType === "Forge";
            const rows: [string, string][] = isGround
                ? [
                      ["Quantity", `${wc.quantity ?? 1}`],
                      ...(wc.emittedAuraAspect ? [["Vital Aura", `Radiating ${wc.emittedAuraAspect} Aura`] as [string, string]] : []),
                      ["Reach", inReach ? `In reach (${dist.toFixed(1)}m)` : `Too far (${dist.toFixed(1)}m — move within 3.5m)`],
                      ["Elevation", `Z ${(wc.z ?? 0).toFixed(2)}`]
                  ]
                : [
                      ["Storage", `${wc.itemCount} / ${wc.maxSlots} slots used`],
                      ...(isHauler
                          ? [["Status", wc.isFollowing
                              ? (isLivestock ? "Led / following you" : "Pulling / following you")
                              : "Parked"] as [string, string]]
                          : []),
                      ...(isLivestock && wc.emittedAuraAspect
                          ? [["Vital Aura", `Radiating ${wc.emittedAuraAspect}`] as [string, string]]
                          : []),
                      ...(isLivestock
                          ? [["Lead", "Equip Lead Rope → Lead, or Bridle to practice Riding"] as [string, string]]
                          : []),
                      ...(isCraftStation
                          ? [["Use", inReach ? "Craft here, or Craft (R)" : "Move within 3.5m, then Craft"] as [string, string]]
                          : []),
                      ["Reach", inReach ? `In reach (${dist.toFixed(1)}m)` : `Too far (${dist.toFixed(1)}m — move within 3.5m)`],
                      ["Elevation", `Z ${(wc.z ?? 0).toFixed(2)}`]
                  ];
            if (this.isAdminUser) {
                rows.push(["Position", `(${wc.x.toFixed(2)}, ${wc.y.toFixed(2)}, Z:${(wc.z ?? 0).toFixed(2)})`]);
            }

            this.hud.inspectBody.innerHTML = "";
            this.hud.inspectBody.appendChild(this.buildKvGrid(rows));

            const actionBar = document.createElement("div");
            actionBar.className = "inspect-admin-bar";
            if (isGround) {
                const pickBtn = document.createElement("button");
                pickBtn.type = "button";
                pickBtn.className = "btn-primary btn-compact";
                pickBtn.textContent = "Pick Up";
                pickBtn.disabled = !inReach;
                pickBtn.addEventListener("click", () => {
                    if (this.onPickupWorldItem) {
                        void this.onPickupWorldItem(wc.containerId).then(() => {
                            this.clearInspectSelection();
                        });
                    }
                });
                actionBar.appendChild(pickBtn);
            }
            if (isCraftStation && this.onOpenCraftStation) {
                const craftBtn = document.createElement("button");
                craftBtn.type = "button";
                craftBtn.className = "btn-primary btn-compact";
                craftBtn.textContent = "Craft";
                craftBtn.disabled = !inReach;
                craftBtn.title = inReach
                    ? `Open craft recipes for this ${typeLabel.toLowerCase()}.`
                    : "Move within 3.5m to craft at this station.";
                craftBtn.addEventListener("click", () => {
                    this.onOpenCraftStation?.({
                        containerId: wc.containerId,
                        containerType: wc.containerType,
                        name: wc.name
                    });
                });
                actionBar.appendChild(craftBtn);
            }
            if (isHauler && this.onToggleContainerFollow) {
                const followBtn = document.createElement("button");
                followBtn.type = "button";
                followBtn.className = wc.isFollowing ? "btn-primary btn-compact" : "btn-secondary btn-compact";
                followBtn.textContent = wc.isFollowing ? "Stop Pulling (Park)" : "Pull Cart (Follow Me)";
                if (wc.containerType === "PackAnimal") {
                    followBtn.textContent = wc.isFollowing
                        ? "Stop Following (Park)"
                        : (isLivestock ? "Lead (needs Rope)" : "Hitch (Follow Me)");
                }
                // Hitch needs reach; parking is allowed while already following even if slightly farther.
                followBtn.disabled = !wc.isFollowing && !inReach;
                followBtn.title = followBtn.disabled
                    ? "Move within 3.5m to hitch this hauler."
                    : wc.isFollowing
                        ? "Park here so it stops trailing you."
                        : "Hitch so it follows you across open ground.";
                followBtn.addEventListener("click", () => {
                    void this.onToggleContainerFollow!(wc.containerId).then((res) => {
                        this.showCastToast(res.message, !res.success);
                        this.lastInspectRenderKey = "";
                        this.renderInspectCard(true);
                    });
                });
                actionBar.appendChild(followBtn);
            }
            const openBtn = document.createElement("button");
            openBtn.type = "button";
            openBtn.className = isCraftStation || isGround || isHauler ? "btn-secondary btn-compact" : "btn-primary btn-compact";
            openBtn.textContent = inReach ? "Open in Inventory" : "View in Inventory";
            openBtn.addEventListener("click", () => {
                this.onOpenInventoryContainer?.(wc.containerId);
            });
            actionBar.appendChild(openBtn);
            this.hud.inspectBody.appendChild(actionBar);
            return;
        }

        if (target.kind === "ruler" && target.rulerZoneId) {
            const rz = this.rulerZones.find((x) => x.zoneEffectId === target.rulerZoneId);
            if (!rz) {
                this.clearInspectSelection();
                return;
            }
            const key = `rul:${rz.zoneEffectId}:${Math.round(rz.progress * 20)}:${this.isAdminUser}`;
            if (!force && key === this.lastInspectRenderKey) {
                return;
            }
            this.lastInspectRenderKey = key;

            this.hud.inspectCard.classList.remove("hidden");
            this.hud.inspectTitle.textContent = rz.name;
            this.hud.inspectBadge.textContent = `${rz.aspect} Ruler`;
            this.hud.inspectBadge.className = "badge badge-admin";

            const rows: [string, string][] = [
                ["Domain Radius", `${rz.radius.toFixed(1)} units`],
                ["Progress", `${Math.round(rz.progress * 100)}%`]
            ];
            if (this.isAdminUser) {
                rows.push(["Center", `(${rz.centerX.toFixed(1)}, ${rz.centerY.toFixed(1)}, Z:${(rz.centerZ ?? 0).toFixed(2)})`]);
            }
            this.hud.inspectBody.innerHTML = "";
            this.hud.inspectBody.appendChild(this.buildKvGrid(rows));
            return;
        }

        // Tile & Terrain inspection
        const { tileX, tileY } = target;
        const stack = this.worldTiles
            .filter((t) => t.tileX === tileX && t.tileY === tileY)
            .sort((a, b) => b.z - a.z);

        const groundZ = this.getTerrainHeight(tileX + 0.5, tileY + 0.5);
        const z00 = this.getTerrainVertexHeight(tileX, tileY);
        const z10 = this.getTerrainVertexHeight(tileX + 1, tileY);
        const z01 = this.getTerrainVertexHeight(tileX, tileY + 1);
        const z11 = this.getTerrainVertexHeight(tileX + 1, tileY + 1);
        const dzdx = ((z10 - z00) + (z11 - z01)) * 0.5;
        const dzdy = ((z01 - z00) + (z11 - z10)) * 0.5;
        const slope = Math.hypot(dzdx, dzdy);
        const isSculpted =
            this.terrainOverrides.has(`${tileX},${tileY}`) ||
            this.terrainOverrides.has(`${tileX + 1},${tileY}`) ||
            this.terrainOverrides.has(`${tileX},${tileY + 1}`) ||
            this.terrainOverrides.has(`${tileX + 1},${tileY + 1}`);

        const primaryTile = stack.find((t) => Math.abs(t.z - target.focusZ) < 0.05) ?? stack[0] ?? null;
        const effectiveZ = primaryTile ? primaryTile.z : groundZ;
        target.focusZ = effectiveZ;

        const canSeeAura = this.copperSightEnabled || this.isAdminUser;
        const auraCell = canSeeAura ? this.findAuraCellAt(tileX + 0.5, tileY + 0.5, effectiveZ) : null;

        const key =
            `tile:${tileX},${tileY}:${this.isAdminUser}:${this.copperSightEnabled}:${Math.round(selfZ * 4)}:` +
            `${groundZ.toFixed(2)}:${isSculpted}:` +
            stack.map((t) => `${t.tileType}@${t.z.toFixed(2)}:${Math.round(t.health ?? 0)}`).join(",") +
            `:${auraCell ? `${auraCell.aspect}@${auraCell.density}@${Math.round(auraCell.amount)}` : "none"}`;
        if (!force && key === this.lastInspectRenderKey) {
            return;
        }
        this.lastInspectRenderKey = key;

        this.hud.inspectCard.classList.remove("hidden");

        const signKey = `${this.currentZoneId}:${tileX},${tileY}`;
        const signText =
            primaryTile?.tileType === "Signpost" ? (PATH_SIGN_LABELS[signKey] ?? null) : null;
        const friendlyTitle = signText
            ? signText
            : primaryTile
                ? (FRIENDLY_TILE_NAMES[primaryTile.tileType] ?? primaryTile.tileType)
                : slope > 0.82
                    ? "Steep Rocky Cliff"
                    : Math.abs(groundZ) > 0.35
                        ? (groundZ > 0 ? "Rolling Hill" : "Valley Basin")
                        : "Sacred Valley Ground";

        this.hud.inspectTitle.textContent = friendlyTitle;
        this.hud.inspectBadge.textContent = this.isAdminUser
            ? `(${tileX}, ${tileY})`
            : this.inspectKindLabel(primaryTile?.tileType);
        this.hud.inspectBadge.className = this.isAdminUser ? "badge badge-admin" : "badge badge-muted";

        this.hud.inspectBody.innerHTML = "";

        if (!this.isAdminUser) {
            const relZ = effectiveZ - selfZ;
            const relLabel = Math.abs(relZ) <= 0.25
                ? "Same elevation"
                : relZ > 0
                    ? `Higher (+${relZ.toFixed(1)})`
                    : `Lower (${relZ.toFixed(1)})`;

            const rows: [string, string][] = [
                ["Elevation", relLabel],
                ["Terrain", slope > 0.82 ? "Impassable Cliff" : "Walkable"]
            ];
            if (primaryTile && primaryTile.maxHealth) {
                rows.push(["Durability", `${Math.round(primaryTile.health ?? primaryTile.maxHealth)} / ${Math.round(primaryTile.maxHealth)}`]);
                rows.push(["Weakness", this.describeMaterialWeakness(primaryTile.tileType)]);
            } else {
                rows.push(["Weakness", "Earth (2.4x), Force (1.75x)"]);
            }
            const harvest = primaryTile ? this.describeHarvest(primaryTile.tileType) : null;
            if (harvest) {
                rows.push(["Yield", harvest]);
            }
            if (auraCell && this.copperSightEnabled) {
                const aspectLabel = auraCell.secondaryAspect
                    ? `${auraCell.aspect} + ${auraCell.secondaryAspect}`
                    : auraCell.aspect;
                rows.push(["Vital Aura", `${aspectLabel} (${auraCell.density.toFixed(1)}x • Amt ${Math.round(auraCell.amount)})`]);
            }
            this.hud.inspectBody.appendChild(this.buildKvGrid(rows));
            this.appendRepairButton(primaryTile);
            return;
        }

        // Full Admin Diagnostic View
        const chunkX = Math.floor(tileX / CHUNK_SIZE_UNITS);
        const chunkY = Math.floor(tileY / CHUNK_SIZE_UNITS);
        const adminRows: [string, string][] = [
            ["Tile / Chunk", `(${tileX}, ${tileY}) • Chunk (${chunkX}, ${chunkY})`],
            ["Ground Z", `${groundZ >= 0 ? "+" : ""}${groundZ.toFixed(2)} ${isSculpted ? "(Sculpted)" : "(Natural)"}`],
            ["Slope", `${slope.toFixed(2)} (${slope > 0.82 ? "Cliff / Blocked" : "Walkable"})`],
            ["Corners Z", `NW ${z00.toFixed(2)} · NE ${z10.toFixed(2)} · SW ${z01.toFixed(2)} · SE ${z11.toFixed(2)}`]
        ];
        if (auraCell) {
            const aspectLabel = auraCell.secondaryAspect
                ? `${auraCell.aspect}+${auraCell.secondaryAspect}`
                : auraCell.aspect;
            adminRows.push(["Vital Aura", `${aspectLabel} ${auraCell.density.toFixed(1)}x (Amt ${Math.round(auraCell.amount)}, Z:${(auraCell.centerZ ?? 0).toFixed(1)})`]);
        }
        this.hud.inspectBody.appendChild(this.buildKvGrid(adminRows));

        const stackHeading = document.createElement("div");
        stackHeading.className = "inspect-section-title";
        stackHeading.textContent = `3D Tile Stack (${stack.length})`;
        this.hud.inspectBody.appendChild(stackHeading);

        const list = document.createElement("div");
        list.className = "inspect-stack-list";

        if (stack.length === 0) {
            const empty = document.createElement("p");
            empty.className = "inspect-summary";
            empty.textContent = "No placed tiles in this column (open terrain).";
            list.appendChild(empty);
        } else {
            for (const tile of stack) {
                const row = document.createElement("div");
                row.className = "inspect-stack-row";

                const meta = document.createElement("div");
                meta.className = "inspect-stack-meta";
                const title = document.createElement("strong");
                const zSign = tile.z > 0 ? "+" : "";
                title.textContent = `${tile.tileType} @ Z ${zSign}${tile.z.toFixed(2)}`;
                const relGround = tile.z - groundZ;
                const hpTag = tile.maxHealth
                    ? ` • HP ${Math.round(tile.health ?? tile.maxHealth)}/${Math.round(tile.maxHealth)}`
                    : "";
                const sub = document.createElement("small");
                sub.textContent = (Math.abs(relGround) <= 0.15
                    ? "Flush on ground"
                    : relGround > 0
                        ? `Elevated +${relGround.toFixed(2)} above terrain`
                        : `Underground ${relGround.toFixed(2)} below terrain`) + hpTag;
                meta.appendChild(title);
                meta.appendChild(sub);

                const actions = document.createElement("div");
                actions.className = "inspect-stack-actions";

                const useZBtn = document.createElement("button");
                useZBtn.type = "button";
                useZBtn.className = "btn-secondary btn-compact";
                useZBtn.textContent = "Use Z";
                useZBtn.title = `Set Build Brush Z to ${zSign}${tile.z.toFixed(2)}`;
                useZBtn.addEventListener("click", () => {
                    this.buildBrushZ = Math.round(tile.z * 4) / 4;
                    this.updateBuildZLabel();
                    this.showCastToast(`Brush Z set to ${zSign}${this.buildBrushZ.toFixed(2)}`, false);
                });

                const eraseBtn = document.createElement("button");
                eraseBtn.type = "button";
                eraseBtn.className = "btn-danger btn-compact";
                eraseBtn.textContent = "Erase";
                eraseBtn.title = `Delete ${tile.tileType} at (${tile.tileX}, ${tile.tileY}, Z=${tile.z.toFixed(2)})`;
                eraseBtn.addEventListener("click", () => {
                    void this.onSetWorldTile(tile.tileX, tile.tileY, tile.z, "Empty").then((res) => {
                        this.showCastToast(res.message, !res.success);
                        this.renderInspectCard(true);
                    });
                });

                actions.appendChild(useZBtn);
                actions.appendChild(eraseBtn);
                row.appendChild(meta);
                row.appendChild(actions);
                list.appendChild(row);
            }
        }
        this.hud.inspectBody.appendChild(list);

        const adminBar = document.createElement("div");
        adminBar.className = "inspect-admin-bar";
        const useGroundBtn = document.createElement("button");
        useGroundBtn.type = "button";
        useGroundBtn.className = "btn-secondary btn-compact";
        const snappedGroundZ = Math.round(groundZ * 4) / 4;
        useGroundBtn.textContent = `Use Ground Z (${snappedGroundZ >= 0 ? "+" : ""}${snappedGroundZ.toFixed(2)})`;
        useGroundBtn.addEventListener("click", () => {
            this.buildBrushZ = snappedGroundZ;
            this.updateBuildZLabel();
            this.showCastToast(`Brush Z snapped to ground (${snappedGroundZ.toFixed(2)})`, false);
        });
        adminBar.appendChild(useGroundBtn);
        this.hud.inspectBody.appendChild(adminBar);
        this.appendRepairButton(primaryTile);
    }

    private buildKvGrid(rows: [string, string][]): HTMLElement {
        const grid = document.createElement("div");
        grid.className = "inspect-kv-grid";
        for (const [k, v] of rows) {
            const label = document.createElement("span");
            label.textContent = k;
            const value = document.createElement("strong");
            value.textContent = v;
            grid.appendChild(label);
            grid.appendChild(value);
        }
        return grid;
    }

    private drawInspectHighlight(ctx: CanvasRenderingContext2D, width: number, height: number): void {
        const target = this.inspectedTarget;
        if (!target) {
            return;
        }

        const pulse = 0.72 + Math.sin(this.animTime * 5) * 0.28;
        ctx.save();
        ctx.strokeStyle = `rgba(250, 204, 21, ${pulse.toFixed(2)})`;
        ctx.lineWidth = 2.5;

        if (target.kind === "entity" && target.entityId) {
            const entity = this.entities.get(target.entityId);
            if (entity) {
                const ex = this.worldToScreenX(entity.renderX, width);
                const ey = this.worldToScreenY(entity.renderY, height, entity.renderZ);
                ctx.beginPath();
                ctx.arc(ex, ey, 22, 0, Math.PI * 2);
                ctx.stroke();
            }
            ctx.restore();
            return;
        }

        const sx = this.worldToScreenX(target.tileX, width);
        const highlightTile = this.worldTiles.find(
            (t) => t.tileX === target.tileX && t.tileY === target.tileY && Math.abs(t.z - target.focusZ) < 0.05
        );
        const highlightZ = highlightTile ? this.getTileWorldZ(highlightTile) : target.focusZ;
        const sy = this.worldToScreenY(target.tileY, height, highlightZ);
        const s = PIXELS_PER_UNIT;
        ctx.fillStyle = "rgba(250, 204, 21, 0.14)";
        ctx.fillRect(sx, sy, s, s);
        ctx.strokeRect(sx + 1, sy + 1, s - 2, s - 2);
        ctx.restore();
    }

    private readonly handleCanvasPointerUp = (event: PointerEvent): void => {
        if (this.buildPointerId === event.pointerId) {
            this.buildPointerId = null;
            this.lastPaintedKey = "";
        }
    };

    private emitCombinedCoreAction(): void {
        if (!this.isMounted) {
            return;
        }

        let desired: "None" | "Cycle" | "Focus" = "None";
        if (this.activeTouchAction !== "None") {
            desired = this.activeTouchAction;
        } else if (this.pressedKeys.has("f")) {
            desired = "Focus";
        } else if (this.pressedKeys.has("space")) {
            desired = "Cycle";
        }

        if (desired === "Focus" && this.selfCore && !this.selfCore.canFocus) {
            desired = "None";
        }

        this.hud.cycleButton.classList.toggle("active", desired === "Cycle");
        this.hud.focusButton.classList.toggle("active", desired === "Focus");

        if (desired !== this.lastSentCoreAction) {
            this.lastSentCoreAction = desired;
            this.onCoreActionChanged(desired);
        }
    }

    private readonly handleJoystickDown = (event: PointerEvent): void => {
        event.preventDefault();
        this.touchPointerId = event.pointerId;
        this.hud.joystickBase.setPointerCapture?.(event.pointerId);
        this.updateTouchStickFromPointer(event.clientX, event.clientY, true);
    };

    private readonly handleJoystickMove = (event: PointerEvent): void => {
        if (this.touchPointerId !== event.pointerId) {
            return;
        }
        event.preventDefault();
        this.updateTouchStickFromPointer(event.clientX, event.clientY, false);
    };

    private readonly handleJoystickUp = (event: PointerEvent): void => {
        if (this.touchPointerId !== event.pointerId) {
            return;
        }
        this.resetTouchStick();
        this.emitCombinedInput(true);
    };

    private updateTouchStickFromPointer(clientX: number, clientY: number, forceSend: boolean): void {
        const rect = this.hud.joystickBase.getBoundingClientRect();
        const centerX = rect.left + rect.width * 0.5;
        const centerY = rect.top + rect.height * 0.5;
        const maxRadius = rect.width * 0.36;

        const rawDx = clientX - centerX;
        const rawDy = clientY - centerY;
        const distance = Math.hypot(rawDx, rawDy);

        const clampedDistance = Math.min(distance, maxRadius);
        const angle = Math.atan2(rawDy, rawDx);

        const knobX = distance > 0 ? Math.cos(angle) * clampedDistance : 0;
        const knobY = distance > 0 ? Math.sin(angle) * clampedDistance : 0;

        this.hud.joystickKnob.style.transform = `translate(${knobX.toFixed(1)}px, ${knobY.toFixed(1)}px)`;

        const normalized = maxRadius > 0 ? clampedDistance / maxRadius : 0;
        if (normalized < 0.14) {
            this.touchMoveX = 0;
            this.touchMoveY = 0;
        } else {
            this.touchMoveX = Math.cos(angle) * normalized;
            this.touchMoveY = Math.sin(angle) * normalized;
        }

        this.emitCombinedInput(forceSend);
    }

    private resetTouchStick(): void {
        this.touchPointerId = null;
        this.touchMoveX = 0;
        this.touchMoveY = 0;
        this.hud.joystickKnob.style.transform = "translate(0px, 0px)";
    }

    /**
     * Shared keyboard/joystick axes for network sends and local prediction.
     * Facing is only set for tank-keyboard mode (touch aims by move direction server-side).
     */
    private computeLocalInputAxes(): {
        moveX: number;
        moveY: number;
        facingX?: number;
        facingY?: number;
        keyboardActive: boolean;
    } {
        const turnLeft = this.pressedKeys.has("a") || this.pressedKeys.has("arrowleft");
        const turnRight = this.pressedKeys.has("d") || this.pressedKeys.has("arrowright");
        const forward =
            (this.pressedKeys.has("w") || this.pressedKeys.has("arrowup") ? 1 : 0) -
            (this.pressedKeys.has("s") || this.pressedKeys.has("arrowdown") ? 1 : 0);
        const keyboardActive = turnLeft || turnRight || forward !== 0;

        let moveX = 0;
        let moveY = 0;
        let facingX: number | undefined;
        let facingY: number | undefined;

        if (keyboardActive) {
            this.ensureKeyboardFacing();
            const fx = Math.cos(this.keyboardFacingAngle);
            const fy = Math.sin(this.keyboardFacingAngle);
            facingX = fx;
            facingY = fy;
            if (forward !== 0) {
                moveX = fx * forward;
                moveY = fy * forward;
            }
        } else {
            moveX = this.touchMoveX;
            moveY = this.touchMoveY;
        }

        if (moveX !== 0 || moveY !== 0) {
            const len = Math.hypot(moveX, moveY);
            moveX /= len;
            moveY /= len;
        }

        return { moveX, moveY, facingX, facingY, keyboardActive };
    }

    private emitCombinedInput(force: boolean): void {
        if (!this.isMounted) {
            return;
        }

        const { moveX, moveY, facingX, facingY, keyboardActive } = this.computeLocalInputAxes();
        if (keyboardActive && facingX !== undefined && facingY !== undefined) {
            const local = this.getLocalPlayer();
            if (local) {
                local.facingX = facingX;
                local.facingY = facingY;
            }
        }

        const qx = Math.round(moveX * 20) / 20;
        const qy = Math.round(moveY * 20) / 20;
        const qfx =
            facingX !== undefined ? Math.round(facingX * 20) / 20 : this.lastSentFacingX;
        const qfy =
            facingY !== undefined ? Math.round(facingY * 20) / 20 : this.lastSentFacingY;
        const hasFacing = facingX !== undefined && facingY !== undefined;

        const changed =
            qx !== this.lastSentMoveX ||
            qy !== this.lastSentMoveY ||
            hasFacing !== this.lastSentHasFacing ||
            (hasFacing && (qfx !== this.lastSentFacingX || qfy !== this.lastSentFacingY));
        if (!changed) {
            return;
        }

        const now = performance.now();
        const isStopping = qx === 0 && qy === 0 && !hasFacing;
        if (!force && !isStopping && now - this.lastInputSentAt < INPUT_SEND_MIN_INTERVAL_MS) {
            return;
        }

        this.lastSentMoveX = qx;
        this.lastSentMoveY = qy;
        this.lastSentFacingX = qfx;
        this.lastSentFacingY = qfy;
        this.lastSentHasFacing = hasFacing;
        this.lastInputSentAt = now;
        this.onInputChanged(qx, qy, hasFacing ? qfx : undefined, hasFacing ? qfy : undefined);
    }

    private resolveLocalPredictSpeed(local: WorldEntityView): number {
        const base = PREDICT_MOVE_SPEED_BY_STAGE[local.stage] ?? PREDICT_MOVE_SPEED_BY_STAGE.Foundation;
        const action = (local.activeAction || "None").toLowerCase();
        // Server applies 0.45x while Cycle/Focus (and similar) occupy ActiveAction.
        const actionMult = action !== "none" && action.length > 0 ? 0.45 : 1;
        return base * actionMult;
    }

    /** Matches server WorldTileTypes.BlocksMovement for known client tiles. */
    private tileBlocksMovement(tileType: string): boolean {
        return (
            tileType === "StoneWall" ||
            tileType === "WoodWall" ||
            tileType === "Railing" ||
            tileType === "Tree" ||
            tileType === "Rock" ||
            tileType === "Boulder" ||
            tileType === "Thornvine" ||
            tileType === "AuraTree" ||
            tileType === "SacredAuraTree"
        );
    }

    /**
     * Approximate server WorldMap.IsBlockedByWallAt against tiles we already have locally.
     * Unknown/unstreamed cells are treated as open (server will correct).
     */
    private isPredictedMoveBlockedAt(worldX: number, worldY: number, standingZ: number): boolean {
        const r = PREDICT_PLAYER_RADIUS;
        const rSq = r * r;
        const minTx = Math.floor(worldX - r);
        const maxTx = Math.floor(worldX + r);
        const minTy = Math.floor(worldY - r);
        const maxTy = Math.floor(worldY + r);

        for (const tile of this.worldTiles) {
            if (
                tile.tileX < minTx ||
                tile.tileX > maxTx ||
                tile.tileY < minTy ||
                tile.tileY > maxTy ||
                tile.tileType === "Empty" ||
                !this.tileBlocksMovement(tile.tileType)
            ) {
                continue;
            }

            const closestX = Math.max(tile.tileX, Math.min(worldX, tile.tileX + 1));
            const closestY = Math.max(tile.tileY, Math.min(worldY, tile.tileY + 1));
            const dx = worldX - closestX;
            const dy = worldY - closestY;
            if (dx * dx + dy * dy >= rSq) {
                continue;
            }

            const blockerHeight =
                tile.tileType === "Railing" ? PREDICT_RAILING_HEIGHT : PREDICT_WALL_HEIGHT;
            const blockerZ = this.getTileWorldZ(tile);
            if (standingZ >= blockerZ - 0.18 && standingZ < blockerZ + blockerHeight - 0.12) {
                return true;
            }
        }

        return false;
    }

    /**
     * Server-style axis slide: try X then Y independently so diagonals glide along walls
     * instead of sticking or tunneling.
     */
    private resolvePredictedMovement(
        currentX: number,
        currentY: number,
        currentZ: number,
        targetX: number,
        targetY: number
    ): { x: number; y: number; z: number; moved: boolean } {
        let x = currentX;
        let y = currentY;
        let z = currentZ;

        if (Math.abs(targetX - x) > 1e-5 && !this.isPredictedMoveBlockedAt(targetX, y, z)) {
            x = targetX;
        }

        if (Math.abs(targetY - y) > 1e-5 && !this.isPredictedMoveBlockedAt(x, targetY, z)) {
            y = targetY;
        }

        return { x, y, z, moved: x !== currentX || y !== currentY };
    }

    /** Advance local pose immediately from input; camera follows on the same frame. */
    private predictLocalMovement(dt: number): void {
        this.localPredicting = false;
        if (!this.isMounted || this.inputPaused || dt <= 0) {
            return;
        }

        const local = this.getLocalPlayer();
        if (!local) {
            return;
        }

        const { moveX, moveY, facingX, facingY, keyboardActive } = this.computeLocalInputAxes();
        if (keyboardActive && facingX !== undefined && facingY !== undefined) {
            local.facingX = facingX;
            local.facingY = facingY;
        }

        if (moveX === 0 && moveY === 0) {
            return;
        }

        const speed = this.resolveLocalPredictSpeed(local);
        const desiredX = local.renderX + moveX * speed * dt;
        const desiredY = local.renderY + moveY * speed * dt;
        const resolved = this.resolvePredictedMovement(
            local.renderX,
            local.renderY,
            local.renderZ,
            desiredX,
            desiredY
        );

        // Fully blocked by a known wall/prop — stay put; don't claim prediction credit that fights reconcile.
        if (!resolved.moved) {
            local.targetX = local.renderX;
            local.targetY = local.renderY;
            local.targetZ = local.renderZ;
            return;
        }

        this.localPredicting = true;
        local.renderX = resolved.x;
        local.renderY = resolved.y;
        local.renderZ = resolved.z;
        local.targetX = local.renderX;
        local.targetY = local.renderY;
        local.targetZ = local.renderZ;
        local.chunkX = Math.floor(local.renderX / CHUNK_SIZE_UNITS);
        local.chunkY = Math.floor(local.renderY / CHUNK_SIZE_UNITS);
    }

    /**
     * Server is still authority: prefer solid snaps over sticky prediction when we diverge
     * (typical when prediction missed a blocker the server honored).
     */
    private reconcileLocalPlayer(
        local: WorldEntityView,
        serverX: number,
        serverY: number,
        serverZ: number,
        chunkX: number,
        chunkY: number
    ): void {
        const dx = serverX - local.renderX;
        const dy = serverY - local.renderY;
        const errSq = dx * dx + dy * dy;

        local.chunkX = chunkX;
        local.chunkY = chunkY;

        // If the predicted cell is blocked by a tile we know about, snap immediately — don't soft-walk through.
        if (this.isPredictedMoveBlockedAt(local.renderX, local.renderY, local.renderZ)) {
            local.renderX = serverX;
            local.renderY = serverY;
            local.renderZ = serverZ;
            local.targetX = serverX;
            local.targetY = serverY;
            local.targetZ = serverZ;
            return;
        }

        if (errSq > PREDICTION_SNAP_DISTANCE_SQ) {
            local.renderX = serverX;
            local.renderY = serverY;
            local.renderZ = serverZ;
            local.targetX = serverX;
            local.targetY = serverY;
            local.targetZ = serverZ;
            return;
        }

        if (this.localPredicting || this.lastSentMoveX !== 0 || this.lastSentMoveY !== 0) {
            local.renderX += dx * PREDICTION_CORRECT_BLEND;
            local.renderY += dy * PREDICTION_CORRECT_BLEND;
            local.renderZ += (serverZ - local.renderZ) * PREDICTION_CORRECT_BLEND;
            // After soft correct, if we landed inside a blocker, accept server pose.
            if (this.isPredictedMoveBlockedAt(local.renderX, local.renderY, local.renderZ)) {
                local.renderX = serverX;
                local.renderY = serverY;
                local.renderZ = serverZ;
            }
            local.targetX = local.renderX;
            local.targetY = local.renderY;
            local.targetZ = local.renderZ;
            return;
        }

        // Standing still — normal interpolate toward the last authoritative pose.
        local.targetX = serverX;
        local.targetY = serverY;
        local.targetZ = serverZ;
        if (errSq > SNAP_DISTANCE_SQ) {
            local.renderX = serverX;
            local.renderY = serverY;
            local.renderZ = serverZ;
        }
    }

    private ensureKeyboardFacing(): void {
        if (this.keyboardFacingReady) {
            return;
        }

        const local = this.getLocalPlayer();
        if (local) {
            this.keyboardFacingAngle = Math.atan2(local.facingY, local.facingX);
            this.keyboardFacingReady = true;
        }
    }

    /** Keep tank-control facing aligned with the server unless the player is mid A/D turn. */
    private syncLocalKeyboardFacing(local: WorldEntityView): void {
        const turning =
            this.pressedKeys.has("a") ||
            this.pressedKeys.has("d") ||
            this.pressedKeys.has("arrowleft") ||
            this.pressedKeys.has("arrowright");
        if (turning) {
            const fx = Math.cos(this.keyboardFacingAngle);
            const fy = Math.sin(this.keyboardFacingAngle);
            local.facingX = fx;
            local.facingY = fy;
            return;
        }

        this.keyboardFacingAngle = Math.atan2(local.facingY, local.facingX);
        this.keyboardFacingReady = true;
    }

    private stepKeyboardTurning(dt: number): void {
        if (this.inputPaused) {
            return;
        }

        const turnLeft = this.pressedKeys.has("a") || this.pressedKeys.has("arrowleft");
        const turnRight = this.pressedKeys.has("d") || this.pressedKeys.has("arrowright");
        if (!turnLeft && !turnRight) {
            return;
        }

        this.ensureKeyboardFacing();
        const dir = (turnRight ? 1 : 0) - (turnLeft ? 1 : 0);
        if (dir === 0) {
            return;
        }

        this.keyboardFacingAngle += dir * KEYBOARD_TURN_RATE * dt;
        // Keep angle bounded for numeric stability.
        if (this.keyboardFacingAngle > Math.PI || this.keyboardFacingAngle < -Math.PI) {
            this.keyboardFacingAngle = Math.atan2(
                Math.sin(this.keyboardFacingAngle),
                Math.cos(this.keyboardFacingAngle)
            );
        }

        this.emitCombinedInput(false);
    }

    private isMovementKey(key: string): boolean {
        return (
            key === "w" ||
            key === "a" ||
            key === "s" ||
            key === "d" ||
            key === "arrowup" ||
            key === "arrowdown" ||
            key === "arrowleft" ||
            key === "arrowright"
        );
    }

    private readonly frameLoop = (now: number): void => {
        const dt = Math.min(0.05, Math.max(0, (now - this.lastFrameTime) / 1000));
        this.lastFrameTime = now;
        this.animTime += dt;

        this.stepKeyboardTurning(dt);
        this.predictLocalMovement(dt);
        this.interpolateEntities(dt);
        this.drawFrame();
        this.renderActionTimer();
        this.updateFps(now);

        this.rafId = requestAnimationFrame(this.frameLoop);
    };

    private interpolateEntities(dt: number): void {
        const lerpAlpha = 1 - Math.exp(-INTERPOLATION_SPEED * dt);

        for (const entity of this.entities.values()) {
            // Local predicted pose is already advanced this frame — don't lerp it back to a stale target.
            if (entity.isLocal && this.localPredicting) {
                continue;
            }
            entity.renderX += (entity.targetX - entity.renderX) * lerpAlpha;
            entity.renderY += (entity.targetY - entity.renderY) * lerpAlpha;
            entity.renderZ += (entity.targetZ - entity.renderZ) * lerpAlpha;
        }

        const localPlayer = this.getLocalPlayer();
        if (localPlayer) {
            // Stick camera tightly while predicting so motion feels 1:1 with the stick/keys.
            const camRate = this.localPredicting ? 28 : 12;
            const camAlpha = 1 - Math.exp(-camRate * dt);
            this.cameraX += (localPlayer.renderX - this.cameraX) * camAlpha;
            this.cameraY += (localPlayer.renderY - this.cameraY) * camAlpha;
            this.cameraZ += (localPlayer.renderZ - this.cameraZ) * camAlpha;

            const underCover = this.hasOverheadCover(localPlayer);
            const targetUpperVis = underCover ? 0 : 1;
            const fadeAlpha = 1 - Math.exp(-14 * dt);
            this.upperLayerVisibility += (targetUpperVis - this.upperLayerVisibility) * fadeAlpha;
            if (Math.abs(this.upperLayerVisibility - targetUpperVis) < 0.01) {
                this.upperLayerVisibility = targetUpperVis;
            }
        }
    }

    private hasOverheadCover(player: WorldEntityView): boolean {
        const localTerrainZ = this.getTerrainHeight(player.renderX, player.renderY);
        if (player.renderZ < localTerrainZ - 0.15) {
            return true;
        }

        const ptx = Math.floor(player.renderX);
        const pty = Math.floor(player.renderY);
        // Also check 1.25 tiles ahead in the player's facing direction so approaching a doorway
        // or overhang opens up the interior smoothly BEFORE crossing the threshold!
        const lookTx = Math.floor(player.renderX + player.facingX * 1.25);
        const lookTy = Math.floor(player.renderY + player.facingY * 1.25);
        const minCoverZ = player.renderZ + 0.35;
        let directCover = false;
        let neighborCoverMask = 0;

        for (const tile of this.worldTiles) {
            if (tile.z <= minCoverZ) {
                continue;
            }
            const tileGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
            // Ground-level paving/walls sitting ON a hill are not overhead roofs!
            if (tile.z <= tileGroundZ + 0.25) {
                continue;
            }
            const dx = tile.tileX - ptx;
            const dy = tile.tileY - pty;
            if ((dx === 0 && dy === 0) || (tile.tileX === lookTx && tile.tileY === lookTy)) {
                directCover = true;
                break;
            }
            if (dx === 1 && dy === 0) neighborCoverMask |= 1;
            else if (dx === -1 && dy === 0) neighborCoverMask |= 2;
            else if (dx === 0 && dy === 1) neighborCoverMask |= 4;
            else if (dx === 0 && dy === -1) neighborCoverMask |= 8;
        }

        if (directCover) {
            return true;
        }

        // Also treat open indoor stairwells surrounded on 2+ sides by an upper floor as indoors.
        let neighborCount = 0;
        for (let bit = 1; bit <= 8; bit <<= 1) {
            if ((neighborCoverMask & bit) !== 0) neighborCount++;
        }
        return neighborCount >= 2;
    }

    /**
     * Smoothly fades overhanging upper-level tiles near the player and ahead of their facing direction
     * so doorways, wall edges, and walkable ground right in front of you stay crystal clear.
     */
    private computeUpperTileFadeMultiplier(tile: WorldTileSnapshot, localPlayer: WorldEntityView | null): number {
        if (!localPlayer) {
            return 1;
        }
        const tx = tile.tileX + 0.5;
        const ty = tile.tileY + 0.5;
        const distSelf = Math.hypot(tx - localPlayer.renderX, ty - localPlayer.renderY);
        const focusX = localPlayer.renderX + localPlayer.facingX * 1.35;
        const focusY = localPlayer.renderY + localPlayer.facingY * 1.35;
        const distFocus = Math.hypot(tx - focusX, ty - focusY);
        const d = Math.min(distSelf, distFocus);

        if (d <= 1.35) {
            return 0.14;
        }
        if (d < 3.4) {
            const t = (d - 1.35) / (3.4 - 1.35);
            return 0.14 + t * 0.86;
        }
        return 1;
    }

    private getLocalPlayer(): WorldEntityView | null {
        return this.localCharacterId ? this.entities.get(this.localCharacterId) ?? null : null;
    }

    private drawFrame(): void {
        const ctx = this.ctx;
        const w = this.viewportWidth;
        const h = this.viewportHeight;
        const localPlayer = this.getLocalPlayer();
        const selfZ = localPlayer?.renderZ ?? 0;
        const selfTerrainZ = localPlayer ? this.getTerrainHeight(localPlayer.renderX, localPlayer.renderY) : 0;
        const selfLayerZ = Math.round(selfZ * 4) / 4;
        const isUnderground = selfZ < selfTerrainZ - 0.15;

        ctx.fillStyle = isUnderground ? "#07090e" : "#0b1117";
        ctx.fillRect(0, 0, w, h);

        // 0. Draw the continuous 2.5D rolling-hills terrain mesh FIRST when outdoors/above ground,
        //    so players in valley dips (Z < 0) and on hilltops (Z > 0) always stand cleanly on top of it,
        //    while subterranean cellars remain occluded behind solid earth!
        if (!isUnderground) {
            const groundShade = selfZ - selfTerrainZ > 0.35
                ? Math.min(0.32, (selfZ - selfTerrainZ) * 0.16)
                : 0;
            this.drawRollingTerrainMesh(ctx, w, h, groundShade);
            this.drawOriginMarker(ctx, w, h);
        }

        // 1. Collect all discrete Z elevation bands (always including ground Z = 0).
        const layerSet = new Set<number>([0]);
        const buildingColumnSet = new Set<string>();
        for (const tile of this.worldTiles) {
            const worldZ = this.getTileWorldZ(tile);
            const tz = Math.round(worldZ * 4) / 4;
            layerSet.add(tz);
            buildingColumnSet.add(`${tile.tileX},${tile.tileY}`);
            if (this.isStairType(tile.tileType)) {
                const tileGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
                if (tz < tileGroundZ - 0.15 && tz + 1.0 >= tileGroundZ - 0.05) {
                    layerSet.add(Math.round(tileGroundZ * 4) / 4);
                }
            }
        }
        for (const entity of this.entities.values()) {
            layerSet.add(Math.round(entity.renderZ * 4) / 4);
        }
        for (const c of this.forgedConstructs) {
            layerSet.add(Math.round((c.z ?? 0) * 4) / 4);
        }
        for (const wc of this.worldContainers) {
            layerSet.add(Math.round((wc.z ?? 0) * 4) / 4);
        }
        for (const rz of this.rulerZones) {
            layerSet.add(Math.round((rz.centerZ ?? 0) * 4) / 4);
        }
        for (const field of this.worldFields) {
            layerSet.add(Math.round((field.z ?? 0) * 4) / 4);
        }
        for (const fx of this.activeEffects) {
            layerSet.add(Math.round((fx.originZ ?? 0) * 4) / 4);
        }
        if (this.copperSightEnabled && this.auraCells) {
            for (const cell of this.auraCells) {
                layerSet.add(Math.round((cell.centerZ ?? 0) * 4) / 4);
            }
        }
        const sortedLayers = Array.from(layerSet).sort((a, b) => a - b);

        // 2. Render elevation layers back-to-front (lowest Z -> highest Z) with solid ground occlusion,
        //    depth shading for lower exposed levels, and upper-story roof cutaway.
        for (const layerZ of sortedLayers) {
            const dz = layerZ - selfZ;
            const isAbove = dz > 0.30 || (isUnderground && layerZ >= selfTerrainZ - 0.01);
            const isBelow = dz < -0.30;

            const isEditingThisUpperLayer =
                this.isBuildMode && Math.abs(Math.round(this.buildBrushZ * 4) / 4 - layerZ) <= 0.01;
            const upperStoryAlpha = isAbove
                ? Math.max(this.upperLayerVisibility, isEditingThisUpperLayer ? 0.32 : 0)
                : 1.0;
            const shadeAlpha = isBelow ? Math.min(0.55, Math.abs(dz) * 0.30) : 0;

            // Collect tiles belonging to this elevation band (plus stairwell openings into surface when outdoors!)
            const floorTiles: WorldTileSnapshot[] = [];
            const stairTiles: WorldTileSnapshot[] = [];
            const verticalTiles: WorldTileSnapshot[] = [];
            const naturalTiles: WorldTileSnapshot[] = [];
            const deckOccupied = new Set<string>();
            const wallOccupied = new Set<string>();

            const hideCutawayUpperStories = isAbove && this.upperLayerVisibility <= 0.02 && !isEditingThisUpperLayer;
            for (const tile of this.worldTiles) {
                const worldZ = this.getTileWorldZ(tile);
                const tz = Math.round(worldZ * 4) / 4;
                const tileGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
                const isSubterraneanTile = tz < tileGroundZ - 0.15;
                const isElevatedAboveGround = tz > tileGroundZ + 0.25;
                const surfaceLayerZ = Math.round(tileGroundZ * 4) / 4;

                const isSurfaceStairOpening =
                    !isUnderground &&
                    Math.abs(layerZ - surfaceLayerZ) <= 0.01 &&
                    isSubterraneanTile &&
                    tz + 1.0 >= tileGroundZ - 0.05 &&
                    this.isStairType(tile.tileType);

                if (isSurfaceStairOpening) {
                    stairTiles.push(tile);
                    continue;
                }

                // Hide underground cellar tiles whenever viewer is above the local terrain surface.
                // Grounded natural props (incl. legacy Z=0 hill flora) use worldZ above and are not cellars.
                if (!isUnderground && isSubterraneanTile && Math.abs(tz - selfLayerZ) > 0.01) {
                    continue;
                }

                if (Math.abs(tz - layerZ) > 0.01) {
                    continue;
                }

                // Only cut away tiles that are true upper stories elevated above the ground (or surface when underground).
                // Ground-level structures / hillside flora stay solid — never vanish when approaching a slope.
                if (hideCutawayUpperStories && (isUnderground || isElevatedAboveGround)) {
                    const outdoorFlushNatural =
                        !isUnderground &&
                        this.isNaturalProp(tile.tileType) &&
                        Math.abs(worldZ - tileGroundZ) <= 0.35;
                    if (!outdoorFlushNatural) {
                        continue;
                    }
                }

                if (tile.tileType === "StoneWall" || tile.tileType === "WoodWall") {
                    verticalTiles.push(tile);
                    wallOccupied.add(`${tile.tileX},${tile.tileY}`);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                } else if (tile.tileType === "Railing") {
                    floorTiles.push(tile);
                    verticalTiles.push(tile);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                } else if (this.isStairType(tile.tileType)) {
                    stairTiles.push(tile);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                } else if (this.isNaturalProp(tile.tileType)) {
                    naturalTiles.push(tile);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                } else {
                    floorTiles.push(tile);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                }
            }

            ctx.save();

            // Sort tiles deterministically North-to-South, West-to-East so seams never flicker or overlap unevenly.
            floorTiles.sort((a, b) => a.tileY - b.tileY || a.tileX - b.tileX);
            stairTiles.sort((a, b) => a.tileY - b.tileY || a.tileX - b.tileX);

            // Pass A0: Elevated platform drop-shadows ONLY for floors genuinely hovering above the local terrain!
            // A StoneFloor resting flush on a flat Z=+2 hill has heightAboveGround ~0 and casts NO floating shadow.
            if (floorTiles.length > 0) {
                ctx.save();
                ctx.fillStyle = "rgba(2, 6, 14, 0.34)";
                for (const tile of floorTiles) {
                    const tileGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
                    const heightAboveGround = tile.z - tileGroundZ;
                    if (heightAboveGround <= 0.15) {
                        continue;
                    }
                    const sx = this.worldToScreenX(tile.tileX, w);
                    const sy = this.worldToScreenY(tile.tileY, h, tile.z);
                    if (sx + PIXELS_PER_UNIT < -16 || sx > w + 16 || sy + PIXELS_PER_UNIT < -40 || sy > h + 40) {
                        continue;
                    }
                    const shadowDrop = Math.min(ELEVATION_PX, heightAboveGround * ELEVATION_PX) * 0.55 + 4;
                    ctx.globalAlpha = isAbove ? upperStoryAlpha : 1.0;
                    ctx.fillRect(sx + 5, sy + shadowDrop, PIXELS_PER_UNIT, PIXELS_PER_UNIT);
                }
                ctx.restore();
            }

            // Pass A1: Flat, flush floor surfaces (slab edge thickness ONLY when exposed edge is raised above terrain!)
            const hasWallInRange = (x: number, y: number, dx: number, dy: number): boolean =>
                wallOccupied.has(`${x + dx},${y + dy}`) ||
                wallOccupied.has(`${x + dx * 2},${y + dy * 2}`) ||
                wallOccupied.has(`${x + dx * 3},${y + dy * 3}`);

            for (const tile of floorTiles) {
                const tileGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
                const southGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 1.05);
                const isUpperStoryTile = isAbove && (isUnderground || tile.z > tileGroundZ + 0.25);
                const hasSouthNeighbor = deckOccupied.has(`${tile.tileX},${tile.tileY + 1}`);
                const showSlabEdge = !hasSouthNeighbor && (tile.z - southGroundZ > 0.15);
                const isHorizontalDoor =
                    !wallOccupied.has(`${tile.tileX},${tile.tileY - 1}`) &&
                    !wallOccupied.has(`${tile.tileX},${tile.tileY + 1}`) &&
                    hasWallInRange(tile.tileX, tile.tileY, -1, 0) &&
                    hasWallInRange(tile.tileX, tile.tileY, 1, 0);
                const isVerticalDoor =
                    !wallOccupied.has(`${tile.tileX - 1},${tile.tileY}`) &&
                    !wallOccupied.has(`${tile.tileX + 1},${tile.tileY}`) &&
                    hasWallInRange(tile.tileX, tile.tileY, 0, -1) &&
                    hasWallInRange(tile.tileX, tile.tileY, 0, 1);
                const isDoorwayThreshold =
                    (tile.tileType === "StoneFloor" || tile.tileType === "WoodFloor") &&
                    (isHorizontalDoor || isVerticalDoor);
                ctx.globalAlpha = isUpperStoryTile ? upperStoryAlpha : 1.0;
                this.drawFlatFloorTile(
                    ctx,
                    w,
                    h,
                    tile,
                    shadeAlpha,
                    isUpperStoryTile,
                    localPlayer,
                    showSlabEdge,
                    isDoorwayThreshold);
            }

            // Pass A2: Directional stair ramps (drawn cleanly over floor seams)
            for (const tile of stairTiles) {
                const tileGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
                const isUpperStoryTile = isAbove && (isUnderground || tile.z > tileGroundZ + 0.25);
                ctx.globalAlpha = isUpperStoryTile ? upperStoryAlpha : 1.0;
                this.drawStairTile(ctx, w, h, tile, shadeAlpha, isUpperStoryTile, localPlayer, !isUnderground, tileGroundZ);
            }

            // Pass A3: 3D Vital Aura clouds at this elevation (only when Copper Sight is toggled ON!)
            ctx.globalAlpha = isAbove ? upperStoryAlpha : 1.0;
            if (this.copperSightEnabled && this.auraCells && this.auraCells.length > 0) {
                const layerAuras = this.auraCells.filter((cell) => {
                    const cz = Math.round((cell.centerZ ?? 0) * 4) / 4;
                    if (Math.abs(cz - layerZ) > 0.01) {
                        return false;
                    }
                    const groundAtCell = this.getTerrainHeight(cell.centerX, cell.centerY);
                    if (!isUnderground && cz < groundAtCell - 0.55) {
                        return false;
                    }
                    return true;
                });
                if (layerAuras.length > 0) {
                    this.drawVitalAura(ctx, w, h, layerAuras, isAbove, localPlayer, buildingColumnSet);
                }
            }

            const layerRulers = this.rulerZones.filter((rz) => Math.abs(Math.round((rz.centerZ ?? 0) * 4) / 4 - layerZ) <= 0.01);
            if (layerRulers.length > 0) {
                this.drawRulerZones(ctx, w, h, layerRulers);
            }

            const layerFields = this.worldFields.filter((f) => Math.abs(Math.round((f.z ?? 0) * 4) / 4 - layerZ) <= 0.01);
            if (layerFields.length > 0) {
                this.drawWorldFields(ctx, w, h, layerFields);
            }

            // Pass B: Y-sorted 2.5D vertical walls, railings, forged constructs, and player entities.
            // Ground-level structures & outdoor entities on rolling hills render at full visibility.
            type SortableDraw = { sortY: number; sortX: number; draw: () => void };
            const drawables: SortableDraw[] = [];

            for (const tile of verticalTiles) {
                const tileGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
                const isUpperStoryTile = isAbove && (isUnderground || tile.z > tileGroundZ + 0.25);
                const hasSouthWall = wallOccupied.has(`${tile.tileX},${tile.tileY + 1}`);
                drawables.push({
                    sortY: tile.tileY + 0.95,
                    sortX: tile.tileX,
                    draw: () => {
                        ctx.save();
                        ctx.globalAlpha = isUpperStoryTile ? upperStoryAlpha : 1.0;
                        this.drawVerticalTile(ctx, w, h, tile, shadeAlpha, isUpperStoryTile, localPlayer, !hasSouthWall);
                        ctx.restore();
                    }
                });
            }

            for (const tile of naturalTiles) {
                const propZ = this.getNaturalPropWorldZ(tile);
                const tileGroundZ = this.getTerrainHeight(tile.tileX + 0.5, tile.tileY + 0.5);
                const isUpperStoryTile = isAbove && (isUnderground || propZ > tileGroundZ + 0.25);
                drawables.push({
                    sortY: tile.tileY + 0.72,
                    sortX: tile.tileX + 0.5,
                    draw: () => {
                        ctx.save();
                        ctx.globalAlpha = isUpperStoryTile ? upperStoryAlpha : 1.0;
                        this.drawNaturalProp(ctx, w, h, tile, shadeAlpha, isUpperStoryTile, localPlayer, propZ);
                        ctx.restore();
                    }
                });
            }

            for (const c of this.forgedConstructs) {
                if (Math.abs(Math.round((c.z ?? 0) * 4) / 4 - layerZ) <= 0.01) {
                    const cZ = c.z ?? 0;
                    const cTerrainZ = this.getTerrainHeight(c.x, c.y);
                    if (!isWorldObjectVisible(cZ, cTerrainZ, selfZ, selfTerrainZ, upperStoryAlpha)) {
                        continue;
                    }
                    const isOutdoorHill = isOutdoorSurfaceFlush(cZ, cTerrainZ, selfZ, selfTerrainZ);
                    drawables.push({
                        sortY: c.y,
                        sortX: c.x,
                        draw: () => {
                            ctx.save();
                            ctx.globalAlpha = (isOutdoorHill || !isAbove) ? 1.0 : upperStoryAlpha;
                            this.drawForgedConstructs(ctx, w, h, [c]);
                            ctx.restore();
                        }
                    });
                }
            }

            for (const wc of this.worldContainers) {
                if (Math.abs(Math.round((wc.z ?? 0) * 4) / 4 - layerZ) <= 0.01) {
                    const wcZ = wc.z ?? 0;
                    const wcGroundZ = this.getTerrainHeight(wc.x, wc.y);
                    // Same cutaway as tiles: hide surface chests/drops while in a cave below.
                    if (!isWorldObjectVisible(wcZ, wcGroundZ, selfZ, selfTerrainZ, upperStoryAlpha)) {
                        continue;
                    }
                    const isOutdoorHill = isOutdoorSurfaceFlush(wcZ, wcGroundZ, selfZ, selfTerrainZ);
                    drawables.push({
                        sortY: wc.y + 0.01,
                        sortX: wc.x,
                        draw: () => {
                            ctx.save();
                            ctx.globalAlpha = (isOutdoorHill || !isAbove) ? 1.0 : upperStoryAlpha;
                            this.drawWorldContainer(ctx, w, h, wc, localPlayer);
                            ctx.restore();
                        }
                    });
                }
            }

            for (const entity of this.entities.values()) {
                if (Math.abs(Math.round(entity.renderZ * 4) / 4 - layerZ) <= 0.01) {
                    const eTerrainZ = this.getTerrainHeight(entity.renderX, entity.renderY);
                    if (
                        !entity.isLocal &&
                        !isWorldObjectVisible(
                            entity.renderZ,
                            eTerrainZ,
                            selfZ,
                            selfTerrainZ,
                            upperStoryAlpha
                        )
                    ) {
                        continue;
                    }
                    const isOutdoorHill = isOutdoorSurfaceFlush(
                        entity.renderZ,
                        eTerrainZ,
                        selfZ,
                        selfTerrainZ
                    );
                    drawables.push({
                        sortY: entity.renderY + 0.02,
                        sortX: entity.renderX,
                        draw: () => {
                            ctx.save();
                            ctx.globalAlpha = (isOutdoorHill || entity.isLocal || !isAbove) ? 1.0 : upperStoryAlpha;
                            this.drawEntity(ctx, w, h, entity, selfZ, isOutdoorHill);
                            ctx.restore();
                        }
                    });
                }
            }

            for (const npc of this.npcs) {
                if (!npc.isAlive || Math.abs(Math.round(npc.z * 4) / 4 - layerZ) > 0.01) {
                    continue;
                }
                const nTerrainZ = this.getTerrainHeight(npc.x, npc.y);
                if (!isWorldObjectVisible(npc.z, nTerrainZ, selfZ, selfTerrainZ, upperStoryAlpha)) {
                    continue;
                }
                const isOutdoorHill = isOutdoorSurfaceFlush(npc.z, nTerrainZ, selfZ, selfTerrainZ);
                drawables.push({
                    sortY: npc.y + 0.015,
                    sortX: npc.x,
                    draw: () => {
                        ctx.save();
                        ctx.globalAlpha = (isOutdoorHill || !isAbove) ? 1.0 : upperStoryAlpha;
                        this.drawNpc(ctx, w, h, npc);
                        ctx.restore();
                    }
                });
            }

            drawables.sort((a, b) => a.sortY - b.sortY || a.sortX - b.sortX);
            for (const item of drawables) {
                item.draw();
            }

            // Pass C: Striker effects at this Z
            const layerEffects = this.activeEffects.filter((fx) => Math.abs(Math.round((fx.originZ ?? 0) * 4) / 4 - layerZ) <= 0.01);
            if (layerEffects.length > 0) {
                ctx.save();
                ctx.globalAlpha = 1;
                this.drawStrikerEffects(ctx, w, h, layerEffects);
                ctx.restore();
            }

            ctx.restore();
        }

        // 3. Floating combat & destruction damage numbers
        if (this.damageEvents.length > 0) {
            this.drawDamageEvents(ctx, w, h);
        }

        // 4. Inspected target selection outline (players & admins)
        if (this.inspectedTarget) {
            this.drawInspectHighlight(ctx, w, h);
        }

        // 4. Admin Build Mode live tile highlight preview at brush Z
        if (this.isBuildMode && this.buildBrushType !== "Inspect" && this.hoverTileX !== null && this.hoverTileY !== null) {
            this.drawBuildPreview(ctx, w, h, this.hoverTileX, this.hoverTileY, this.buildBrushZ);
        }

        // 5. Timed action cast bar over the local character (phone-friendly, always in view)
        this.drawWorldActionTimer(ctx, w, h);

        this.drawCornerWatermark(ctx, w, h);
    }

    private isStairType(tileType: string): boolean {
        return (
            tileType === "StairsNorth" ||
            tileType === "StairsSouth" ||
            tileType === "StairsEast" ||
            tileType === "StairsWest"
        );
    }

    private isNaturalProp(tileType: string): boolean {
        return (
            tileType === "Tree" ||
            tileType === "Rock" ||
            tileType === "Boulder" ||
            tileType === "Bush" ||
            tileType === "Sapling" ||
            tileType === "Herb" ||
            tileType === "Flower" ||
            tileType === "Vine" ||
            tileType === "Thornvine" ||
            tileType === "GrainCrop" ||
            tileType === "AuraTree" ||
            tileType === "SacredAuraTree" ||
            tileType === "HitchPost" ||
            tileType === "Signpost" ||
            tileType === "FireBloom" ||
            tileType === "WaterLotus" ||
            tileType === "WindReed" ||
            tileType === "EarthMoss" ||
            tileType === "SwordBramble"
        );
    }

    private tileClickTopPad(tileType: string): number {
        if (tileType === "StoneWall" || tileType === "WoodWall") {
            return WALL_HEIGHT_PX;
        }
        if (tileType === "Tree" || tileType === "Thornvine" ||
            tileType === "AuraTree" || tileType === "SacredAuraTree") {
            return 22;
        }
        if (tileType === "Boulder") {
            return 10;
        }
        return 0;
    }

    private inspectKindLabel(tileType: string | undefined): string {
        if (!tileType) {
            return "Terrain";
        }
        if (
            tileType === "Tree" ||
            tileType === "Bush" ||
            tileType === "Sapling" ||
            tileType === "Herb" ||
            tileType === "Flower" ||
            tileType === "Vine" ||
            tileType === "Thornvine" ||
            tileType === "GrainCrop" ||
            tileType === "AuraTree" ||
            tileType === "SacredAuraTree" ||
            tileType === "FireBloom" ||
            tileType === "WaterLotus" ||
            tileType === "WindReed" ||
            tileType === "EarthMoss" ||
            tileType === "SwordBramble"
        ) {
            return "Flora";
        }
        if (tileType === "Rock" || tileType === "Boulder") {
            return "Stone";
        }
        return "Structure";
    }

    private describeHarvest(tileType: string): string | null {
        switch (tileType) {
            case "Tree":
                return "Cut Wood when broken (axe preferred)";
            case "Sapling":
                return "Young timber + chance of Tree Seed";
            case "AuraTree":
                return "Vital Aura tree — Cut Wood + Life presence; axe preferred";
            case "SacredAuraTree":
                return "Sacred aura flora — denser Life Madra; axe preferred";
            case "FireBloom":
                return "Fire-aspected bloom — radiates Fire Vital Aura";
            case "WaterLotus":
                return "Water lotus — radiates Water Vital Aura";
            case "WindReed":
                return "Wind reeds — radiate Wind Vital Aura";
            case "EarthMoss":
                return "Earth moss — radiates Earth Vital Aura";
            case "SwordBramble":
                return "Sword bramble — radiates Sword Vital Aura";
            case "HitchPost":
                return "Hitch livestock here with a Lead Rope";
            case "Signpost":
                return "Road sign — destinations marked for travelers";
            case "GrainCrop":
                return "Reap Grain Sheaf with sickle/scythe";
            case "Bush":
                return "Plant Fiber when broken";
            case "Herb":
                return "Herb Leaf + Plant Fiber (sickle harvest)";
            case "Flower":
                return "Plant Fiber + Flower Seed when broken";
            case "Vine":
                return "Plant Fiber when broken";
            case "Thornvine":
                return "Hostile thorns; drops Thornvine Seed + fiber";
            case "Rock":
                return "Rough Stone when broken";
            case "Boulder":
                return "A large pile of Rough Stone when broken";
            case "StoneWall":
            case "StoneFloor":
                return "Rough Stone when broken";
            case "WoodWall":
            case "WoodFloor":
            case "Railing":
            case "StairsNorth":
            case "StairsSouth":
            case "StairsEast":
            case "StairsWest":
                return "Cut Wood when broken";
            default:
                return null;
        }
    }

    private repairMaterialName(tileType: string): string | null {
        switch (tileType) {
            case "StoneWall":
            case "StoneFloor":
                return "Rough Stone";
            case "WoodWall":
            case "WoodFloor":
            case "Railing":
            case "StairsNorth":
            case "StairsSouth":
            case "StairsEast":
            case "StairsWest":
                return "Cut Wood";
            default:
                return null;
        }
    }

    private appendRepairButton(tile: WorldTileSnapshot | null): void {
        if (!tile || !this.onRepairStructure) {
            return;
        }
        const material = this.repairMaterialName(tile.tileType);
        if (!material || !tile.maxHealth || (tile.health ?? tile.maxHealth) >= tile.maxHealth - 0.5) {
            return;
        }
        const bar = document.createElement("div");
        bar.className = "inspect-admin-bar";
        const btn = document.createElement("button");
        btn.type = "button";
        btn.className = "btn-primary btn-compact";
        const hasHammer = (this.selfCore?.equippedActions ?? []).some((a) => a.kind === "Repair");
        btn.textContent = hasHammer ? `Repair with ${material}` : `Equip hammer to repair`;
        btn.disabled = !hasHammer;
        btn.title = hasHammer
            ? `Spend one ${material} from your bags. Hold still with your Iron Hammer equipped (~2s).`
            : "Equip an Iron Hammer on your Paper Doll, then repair with matching materials.";
        btn.addEventListener("click", () => {
            if (!hasHammer) {
                return;
            }
            void this.onRepairStructure!(tile.tileX, tile.tileY, tile.z).then((res) => {
                this.showCastToast(res.message, !res.success);
                if (res.success) {
                    this.beginActionTimerFromMessage(res.message, "Repairing…");
                }
            });
        });
        bar.appendChild(btn);
        this.hud.inspectBody.appendChild(bar);
    }

    private worldToScreenX(worldX: number, width: number): number {
        return width * 0.5 + (worldX - this.cameraX) * PIXELS_PER_UNIT;
    }

    private worldToScreenY(worldY: number, height: number, worldZ = 0): number {
        return height * 0.5 + (worldY - this.cameraY) * PIXELS_PER_UNIT - (worldZ - this.cameraZ) * ELEVATION_PX;
    }

    private drawFlatFloorTile(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        tile: WorldTileSnapshot,
        shadeAlpha: number,
        isAbove: boolean,
        localPlayer: WorldEntityView | null,
        showExposedSouthEdge: boolean,
        isDoorwayThreshold = false
    ): void {
        const sx = Math.floor(this.worldToScreenX(tile.tileX, width));
        const sy = Math.floor(this.worldToScreenY(tile.tileY, height, tile.z));
        const s = PIXELS_PER_UNIT;

        if (sx + s < -16 || sx > width + 16 || sy + s < -40 || sy > height + 40) {
            return;
        }

        ctx.save();
        if (isAbove) {
            ctx.globalAlpha *= this.computeUpperTileFadeMultiplier(tile, localPlayer);
        }

        const isWood = tile.tileType === "WoodFloor" || tile.tileType === "Railing";
        if (isWood) {
            ctx.fillStyle = "#4d3524";
            ctx.fillRect(sx, sy, s + 1, s + 1);
            // Smooth horizontal wood plank seams (continuous across adjacent tiles!)
            ctx.strokeStyle = "rgba(24, 14, 8, 0.35)";
            ctx.lineWidth = 1;
            for (let p = 1; p <= 3; p++) {
                const py = sy + Math.round((s * p) / 4) + 0.5;
                ctx.beginPath();
                ctx.moveTo(sx, py);
                ctx.lineTo(sx + s + 1, py);
                ctx.stroke();
            }
            // Subtle staggered plank end-joint
            const jointX = sx + ((tile.tileX + tile.tileY) % 2 === 0 ? 16 : 32) + 0.5;
            ctx.beginPath();
            ctx.moveTo(jointX, sy);
            ctx.lineTo(jointX, sy + Math.round(s / 4));
            ctx.moveTo(sx + s - 14 + 0.5, sy + Math.round(s / 2));
            ctx.lineTo(sx + s - 14 + 0.5, sy + Math.round((s * 3) / 4));
            ctx.stroke();
        } else {
            // Smooth, flat slate stone paving (subtle tile grid, zero false 3D bumps!)
            ctx.fillStyle = "#263140";
            ctx.fillRect(sx, sy, s + 1, s + 1);
            ctx.strokeStyle = "rgba(15, 23, 42, 0.38)";
            ctx.lineWidth = 1;
            ctx.strokeRect(sx + 0.5, sy + 0.5, s, s);
            ctx.strokeStyle = "rgba(148, 163, 184, 0.08)";
            ctx.beginPath();
            ctx.moveTo(sx + 1, sy + 1.5);
            ctx.lineTo(sx + s - 1, sy + 1.5);
            ctx.stroke();
        }

        // Subtle warm threshold highlight on open wall doorways so entrances stand out cleanly
        if (isDoorwayThreshold && !isAbove) {
            ctx.fillStyle = "rgba(250, 204, 21, 0.10)";
            ctx.fillRect(sx + 2, sy + 2, s - 3, s - 3);
            ctx.strokeStyle = "rgba(250, 204, 21, 0.28)";
            ctx.lineWidth = 1;
            ctx.strokeRect(sx + 2.5, sy + 2.5, s - 4, s - 4);
        }

        // Only draw slab front thickness on an exposed south edge that is actually raised above the terrain below!
        if (showExposedSouthEdge) {
            ctx.fillStyle = isWood ? "#332114" : "#18202c";
            ctx.fillRect(sx, sy + s, s + 1, 7);
            ctx.strokeStyle = "rgba(10, 14, 22, 0.55)";
            ctx.lineWidth = 1;
            ctx.beginPath();
            ctx.moveTo(sx, sy + s + 6.5);
            ctx.lineTo(sx + s + 1, sy + s + 6.5);
            ctx.stroke();
        }

        if (shadeAlpha > 0) {
            ctx.fillStyle = `rgba(5, 10, 18, ${shadeAlpha.toFixed(2)})`;
            ctx.fillRect(sx, sy, s + 1, s + (showExposedSouthEdge ? 7 : 1));
        }

        this.drawTileDamageOverlay(ctx, sx, sy, s, tile);

        ctx.restore();
    }

    private drawStairTile(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        tile: WorldTileSnapshot,
        shadeAlpha: number,
        isAbove: boolean,
        localPlayer: WorldEntityView | null,
        clipToGroundOpening: boolean,
        tileGroundZ = 0
    ): void {
        const sx = Math.floor(this.worldToScreenX(tile.tileX, width));
        const sy = Math.floor(this.worldToScreenY(tile.tileY, height, tile.z));
        const s = PIXELS_PER_UNIT;

        if (sx + s < -16 || sx > width + 16 || sy + s < -40 || sy > height + 40) {
            return;
        }

        ctx.save();
        if (isAbove) {
            ctx.globalAlpha *= this.computeUpperTileFadeMultiplier(tile, localPlayer);
        }

        // When viewing stairs descending below the local solid terrain surface from above,
        // clip strictly at the south lip of the opening (pitY + s) so the ground/block
        // to the south realistically obscures the lower sunken steps!
        if (clipToGroundOpening && tile.z < tileGroundZ - 0.05) {
            const pitY = Math.floor(this.worldToScreenY(tile.tileY, height, tileGroundZ));
            const clipTop = Math.min(pitY, sy - ELEVATION_PX);
            const clipBottom = pitY + s + 1;

            // Dark recessed stairwell pit backing inside the ground opening
            ctx.fillStyle = "#06080d";
            ctx.fillRect(sx, pitY, s + 1, s + 1);

            ctx.beginPath();
            ctx.rect(sx, clipTop, s + 1, Math.max(0, clipBottom - clipTop));
            ctx.clip();

            // Subtle exposed earth/stone wall along the north inner face of the ground cutout
            ctx.fillStyle = "#161d28";
            ctx.fillRect(sx, pitY, s + 1, Math.min(s, Math.round(Math.abs(tileGroundZ - tile.z) * ELEVATION_PX)));

            this.drawStairRampTile(ctx, sx, sy, s, tile.tileType);

            // Crisp shadow rim along the south edge where the ground overhangs the descending steps
            const lipGrad = ctx.createLinearGradient(0, pitY + s - 8, 0, pitY + s + 1);
            lipGrad.addColorStop(0, "rgba(2, 6, 14, 0)");
            lipGrad.addColorStop(1, "rgba(2, 6, 14, 0.72)");
            ctx.fillStyle = lipGrad;
            ctx.fillRect(sx, pitY + s - 8, s + 1, 9);

            ctx.strokeStyle = "rgba(15, 23, 42, 0.75)";
            ctx.lineWidth = 1;
            ctx.strokeRect(sx + 0.5, pitY + 0.5, s, s);
        } else {
            this.drawStairRampTile(ctx, sx, sy, s, tile.tileType);
        }

        if (shadeAlpha > 0) {
            ctx.fillStyle = `rgba(5, 10, 18, ${shadeAlpha.toFixed(2)})`;
            ctx.fillRect(sx, sy - ELEVATION_PX, s + 1, s + ELEVATION_PX + 2);
        }

        ctx.restore();
    }

    private drawStairRampTile(
        ctx: CanvasRenderingContext2D,
        sx: number,
        sy: number,
        s: number,
        stairType: string
    ): void {
        const steps = 6;
        for (let i = 0; i < steps; i++) {
            const frac = i / steps;
            const lift = frac * ELEVATION_PX;
            const lum = Math.round(62 + frac * 54);
            const r = Math.round(lum * 1.15);
            const g = Math.round(lum * 0.92);
            const b = Math.round(lum * 0.72);
            ctx.fillStyle = `rgb(${r}, ${g}, ${b})`;
            ctx.strokeStyle = "rgba(15, 23, 42, 0.55)";
            ctx.lineWidth = 1;

            if (stairType === "StairsNorth") {
                const stepH = s / steps;
                const y = sy + s - (i + 1) * stepH - lift;
                ctx.fillRect(sx + 2, y, s - 4, stepH + 4);
                ctx.strokeRect(sx + 2, y, s - 4, stepH + 4);
            } else if (stairType === "StairsSouth") {
                const stepH = s / steps;
                const y = sy + i * stepH - lift;
                ctx.fillRect(sx + 2, y, s - 4, stepH + 4);
                ctx.strokeRect(sx + 2, y, s - 4, stepH + 4);
            } else if (stairType === "StairsEast") {
                const stepW = s / steps;
                const x = sx + i * stepW;
                const y = sy - lift;
                ctx.fillRect(x, y + 2, stepW + 1, s - 4);
                ctx.strokeRect(x, y + 2, stepW + 1, s - 4);
            } else {
                const stepW = s / steps;
                const x = sx + s - (i + 1) * stepW;
                const y = sy - lift;
                ctx.fillRect(x, y + 2, stepW + 1, s - 4);
                ctx.strokeRect(x, y + 2, stepW + 1, s - 4);
            }
        }

        ctx.fillStyle = "rgba(250, 204, 21, 0.85)";
        ctx.font = '700 13px "Segoe UI", system-ui, sans-serif';
        ctx.textAlign = "center";
        ctx.textBaseline = "middle";
        const arrow = stairType === "StairsNorth" ? "↑" : stairType === "StairsSouth" ? "↓" : stairType === "StairsEast" ? "→" : "←";
        ctx.fillText(arrow, sx + s * 0.5, sy + s * 0.5 - ELEVATION_PX * 0.5);
    }

    private drawNaturalProp(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        tile: WorldTileSnapshot,
        shadeAlpha: number,
        isAbove: boolean,
        localPlayer: WorldEntityView | null,
        drawZ?: number
    ): void {
        const propZ = drawZ ?? this.getNaturalPropWorldZ(tile);
        const sx = Math.floor(this.worldToScreenX(tile.tileX, width));
        const sy = Math.floor(this.worldToScreenY(tile.tileY, height, propZ));
        const s = PIXELS_PER_UNIT;
        if (sx + s < -20 || sx > width + 20 || sy + s < -64 || sy > height + 20) {
            return;
        }

        ctx.save();
        if (isAbove) {
            ctx.globalAlpha *= this.computeUpperTileFadeMultiplier(tile, localPlayer);
        }

        const cx = sx + s * 0.5;
        const baseY = sy + s * 0.72;
        const wobble = ((tile.tileX * 13 + tile.tileY * 7) % 5) - 2;

        ctx.fillStyle = "rgba(2, 6, 14, 0.28)";
        ctx.beginPath();
        ctx.ellipse(cx + 3, baseY + 4, s * 0.28, s * 0.1, 0, 0, Math.PI * 2);
        ctx.fill();

        if (tile.tileType === "Tree") {
            ctx.fillStyle = "#5c3a22";
            ctx.fillRect(cx - 4 + wobble * 0.3, sy + s * 0.42, 8, s * 0.34);
            ctx.fillStyle = "#3f6212";
            ctx.beginPath();
            ctx.arc(cx + wobble, sy + s * 0.28, s * 0.34, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#4d7c0f";
            ctx.beginPath();
            ctx.arc(cx - 8 + wobble, sy + s * 0.34, s * 0.2, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#84cc16";
            ctx.beginPath();
            ctx.arc(cx + 6, sy + s * 0.2, s * 0.14, 0, Math.PI * 2);
            ctx.fill();
        } else if (tile.tileType === "Sapling") {
            ctx.fillStyle = "#6b4423";
            ctx.fillRect(cx - 2, sy + s * 0.5, 4, s * 0.28);
            ctx.fillStyle = "#65a30d";
            ctx.beginPath();
            ctx.arc(cx + wobble * 0.4, sy + s * 0.42, s * 0.16, 0, Math.PI * 2);
            ctx.fill();
        } else if (tile.tileType === "Bush") {
            ctx.fillStyle = "#3f6212";
            ctx.beginPath();
            ctx.arc(cx - 8, sy + s * 0.58, s * 0.16, 0, Math.PI * 2);
            ctx.arc(cx + 7, sy + s * 0.6, s * 0.15, 0, Math.PI * 2);
            ctx.arc(cx, sy + s * 0.5, s * 0.2, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#65a30d";
            ctx.beginPath();
            ctx.arc(cx - 2, sy + s * 0.48, s * 0.1, 0, Math.PI * 2);
            ctx.fill();
        } else if (tile.tileType === "Herb") {
            ctx.fillStyle = "#4d7c0f";
            ctx.beginPath();
            ctx.ellipse(cx - 4, sy + s * 0.62, s * 0.1, s * 0.16, -0.3, 0, Math.PI * 2);
            ctx.ellipse(cx + 5, sy + s * 0.64, s * 0.09, s * 0.14, 0.35, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#a3e635";
            ctx.beginPath();
            ctx.arc(cx, sy + s * 0.52, 3, 0, Math.PI * 2);
            ctx.fill();
        } else if (tile.tileType === "Flower") {
            ctx.fillStyle = "#3f6212";
            ctx.fillRect(cx - 1, sy + s * 0.52, 2, s * 0.22);
            ctx.fillStyle = "#e879f9";
            for (const [ox, oy] of [[-5, -2], [5, -2], [0, -7], [0, 3]] as const) {
                ctx.beginPath();
                ctx.arc(cx + ox, sy + s * 0.48 + oy, 4, 0, Math.PI * 2);
                ctx.fill();
            }
            ctx.fillStyle = "#fde047";
            ctx.beginPath();
            ctx.arc(cx, sy + s * 0.48, 3, 0, Math.PI * 2);
            ctx.fill();
        } else if (tile.tileType === "Vine") {
            ctx.strokeStyle = "#15803d";
            ctx.lineWidth = 3;
            ctx.beginPath();
            ctx.moveTo(sx + 10, sy + s * 0.78);
            ctx.quadraticCurveTo(cx - 6, sy + s * 0.4, sx + s - 12, sy + s * 0.2);
            ctx.stroke();
            ctx.fillStyle = "#4ade80";
            ctx.beginPath();
            ctx.ellipse(cx + 4, sy + s * 0.36, 6, 4, 0.5, 0, Math.PI * 2);
            ctx.fill();
        } else if (tile.tileType === "Thornvine") {
            ctx.strokeStyle = "#7f1d1d";
            ctx.lineWidth = 3;
            ctx.beginPath();
            ctx.moveTo(sx + 12, sy + s * 0.8);
            ctx.quadraticCurveTo(cx + 8, sy + s * 0.35, sx + s - 10, sy + s * 0.18);
            ctx.stroke();
            ctx.fillStyle = "#b91c1c";
            for (const [ox, oy] of [[-6, 8], [4, -4], [10, 12]] as const) {
                ctx.beginPath();
                ctx.moveTo(cx + ox, sy + s * 0.5 + oy);
                ctx.lineTo(cx + ox + 5, sy + s * 0.5 + oy - 8);
                ctx.lineTo(cx + ox + 2, sy + s * 0.5 + oy);
                ctx.closePath();
                ctx.fill();
            }
        } else if (tile.tileType === "GrainCrop") {
            ctx.fillStyle = "#a16207";
            for (const ox of [-10, -3, 4, 11] as const) {
                ctx.fillRect(cx + ox, sy + s * 0.42, 2, s * 0.34);
            }
            ctx.fillStyle = "#eab308";
            for (const ox of [-10, -3, 4, 11] as const) {
                ctx.beginPath();
                ctx.ellipse(cx + ox + 1, sy + s * 0.4, 4, 6, 0, 0, Math.PI * 2);
                ctx.fill();
            }
        } else if (tile.tileType === "HitchPost") {
            ctx.fillStyle = "#78350f";
            ctx.fillRect(cx - 3, sy + s * 0.28, 6, s * 0.48);
            ctx.fillStyle = "#a16207";
            ctx.fillRect(cx - 10, sy + s * 0.34, 20, 4);
            ctx.fillStyle = "#92400e";
            ctx.beginPath();
            ctx.arc(cx, sy + s * 0.26, 5, 0, Math.PI * 2);
            ctx.fill();
        } else if (tile.tileType === "Signpost") {
            // Wooden post + board (destination text via PATH_SIGN_LABELS on inspect).
            ctx.fillStyle = "#5b3a1a";
            ctx.fillRect(cx - 3, sy + s * 0.22, 6, s * 0.55);
            ctx.fillStyle = "#d6b27a";
            ctx.fillRect(cx - 16, sy + s * 0.18, 32, 16);
            ctx.strokeStyle = "#78350f";
            ctx.lineWidth = 1.5;
            ctx.strokeRect(cx - 16, sy + s * 0.18, 32, 16);
            ctx.fillStyle = "#3f2a14";
            ctx.fillRect(cx - 12, sy + s * 0.22, 24, 2);
            ctx.fillRect(cx - 10, sy + s * 0.27, 20, 2);
        } else if (tile.tileType === "AuraTree" || tile.tileType === "SacredAuraTree") {
            const sacred = tile.tileType === "SacredAuraTree";
            ctx.fillStyle = sacred ? "#365314" : "#3f6212";
            ctx.fillRect(cx - 5 + wobble * 0.3, sy + s * 0.4, 10, s * 0.36);
            ctx.fillStyle = sacred ? "#a3e635" : "#4ade80";
            ctx.beginPath();
            ctx.arc(cx + wobble, sy + s * 0.26, s * (sacred ? 0.38 : 0.34), 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = sacred ? "rgba(190, 242, 100, 0.55)" : "rgba(74, 222, 128, 0.4)";
            ctx.beginPath();
            ctx.arc(cx + wobble, sy + s * 0.22, s * (sacred ? 0.46 : 0.4), 0, Math.PI * 2);
            ctx.fill();
            if (sacred) {
                ctx.fillStyle = "#fef08a";
                ctx.beginPath();
                ctx.arc(cx + 2, sy + s * 0.16, 4, 0, Math.PI * 2);
                ctx.fill();
            }
        } else if (
            tile.tileType === "FireBloom" ||
            tile.tileType === "WaterLotus" ||
            tile.tileType === "WindReed" ||
            tile.tileType === "EarthMoss" ||
            tile.tileType === "SwordBramble"
        ) {
            const palette: Record<string, [string, string]> = {
                FireBloom: ["#9a3412", "#fb923c"],
                WaterLotus: ["#0e7490", "#67e8f9"],
                WindReed: ["#64748b", "#e2e8f0"],
                EarthMoss: ["#713f12", "#a3e635"],
                SwordBramble: ["#334155", "#f8fafc"]
            };
            const [stem, bloom] = palette[tile.tileType] ?? ["#365314", "#86efac"];
            ctx.fillStyle = stem;
            ctx.fillRect(cx - 2, sy + s * 0.5, 4, s * 0.28);
            ctx.fillStyle = bloom;
            ctx.beginPath();
            ctx.ellipse(cx + wobble * 0.5, sy + s * 0.42, 9, 7, 0, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = `${bloom}99`;
            ctx.beginPath();
            ctx.arc(cx, sy + s * 0.38, 11, 0, Math.PI * 2);
            ctx.fill();
        } else if (tile.tileType === "Boulder") {
            ctx.fillStyle = "#44403c";
            ctx.beginPath();
            ctx.moveTo(sx + 6, sy + s * 0.78);
            ctx.lineTo(sx + 14, sy + s * 0.28);
            ctx.lineTo(sx + s * 0.62, sy + s * 0.16);
            ctx.lineTo(sx + s - 6, sy + s * 0.46);
            ctx.lineTo(sx + s - 8, sy + s * 0.8);
            ctx.closePath();
            ctx.fill();
            ctx.fillStyle = "rgba(255, 255, 255, 0.16)";
            ctx.beginPath();
            ctx.ellipse(cx - 4, sy + s * 0.34, 8, 5, -0.4, 0, Math.PI * 2);
            ctx.fill();
        } else {
            ctx.fillStyle = "#78716c";
            ctx.beginPath();
            ctx.moveTo(sx + 12, sy + s * 0.74);
            ctx.lineTo(sx + 18, sy + s * 0.46);
            ctx.lineTo(sx + s * 0.58, sy + s * 0.4);
            ctx.lineTo(sx + s - 14, sy + s * 0.58);
            ctx.lineTo(sx + s - 16, sy + s * 0.76);
            ctx.closePath();
            ctx.fill();
            ctx.fillStyle = "#a8a29e";
            ctx.beginPath();
            ctx.arc(cx + 8 + wobble, sy + s * 0.62, 7, 0, Math.PI * 2);
            ctx.fill();
        }

        if (shadeAlpha > 0) {
            ctx.fillStyle = `rgba(5, 10, 18, ${shadeAlpha.toFixed(2)})`;
            ctx.fillRect(sx, sy - 8, s, s + 8);
        }

        this.drawTileDamageOverlay(
            ctx,
            sx,
            tile.tileType === "Tree" || tile.tileType === "AuraTree" || tile.tileType === "SacredAuraTree"
                ? sy + 4
                : sy + s * 0.35,
            s,
            tile);
        ctx.restore();
    }

    private drawVerticalTile(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        tile: WorldTileSnapshot,
        shadeAlpha: number,
        isAbove: boolean,
        localPlayer: WorldEntityView | null,
        showSouthWallFace: boolean
    ): void {
        const sx = Math.floor(this.worldToScreenX(tile.tileX, width));
        const sy = Math.floor(this.worldToScreenY(tile.tileY, height, tile.z));
        const s = PIXELS_PER_UNIT;

        if (sx + s < -16 || sx > width + 16 || sy + s < -48 || sy - WALL_HEIGHT_PX > height + 16) {
            return;
        }

        ctx.save();
        if (isAbove) {
            ctx.globalAlpha *= this.computeUpperTileFadeMultiplier(tile, localPlayer);
        }

        if (tile.tileType === "Railing") {
            // Wood floor base is already drawn flush in Pass A1 — only draw slim posts + top rail!
            ctx.fillStyle = "#8c6244";
            ctx.fillRect(sx + 4, sy + s * 0.45 - RAILING_HEIGHT_PX, 5, RAILING_HEIGHT_PX + 6);
            ctx.fillRect(sx + s - 9, sy + s * 0.45 - RAILING_HEIGHT_PX, 5, RAILING_HEIGHT_PX + 6);
            ctx.fillStyle = "#b08463";
            ctx.fillRect(sx, sy + s * 0.45 - RAILING_HEIGHT_PX, s + 1, 5);
            ctx.strokeStyle = "rgba(15, 23, 42, 0.55)";
            ctx.lineWidth = 1;
            ctx.strokeRect(sx + 0.5, sy + s * 0.45 - RAILING_HEIGHT_PX + 0.5, s, 4);
        } else {
            const isWood = tile.tileType === "WoodWall";
            const topY = sy - WALL_HEIGHT_PX;

            // Extruded south-facing vertical wall face (only visible when no wall directly south occludes it!)
            if (showSouthWallFace) {
                // Soft cast shadow just south of the wall base
                ctx.fillStyle = "rgba(2, 6, 14, 0.30)";
                ctx.fillRect(sx, sy + s, s + 1, 7);

                ctx.fillStyle = isWood ? "#5c3d28" : "#3a4656";
                ctx.fillRect(sx, sy + s - WALL_HEIGHT_PX, s + 1, WALL_HEIGHT_PX + 1);
                ctx.strokeStyle = "rgba(10, 15, 24, 0.50)";
                ctx.lineWidth = 1;
                ctx.strokeRect(sx + 0.5, sy + s - WALL_HEIGHT_PX + 0.5, s, WALL_HEIGHT_PX);

                // Brick / plank details on the vertical face
                ctx.strokeStyle = isWood ? "rgba(32, 18, 8, 0.42)" : "rgba(15, 23, 42, 0.42)";
                ctx.beginPath();
                if (isWood) {
                    for (let px = 12; px < s; px += 12) {
                        ctx.moveTo(sx + px, sy + s - WALL_HEIGHT_PX);
                        ctx.lineTo(sx + px, sy + s);
                    }
                } else {
                    const midY = sy + s - WALL_HEIGHT_PX * 0.5;
                    ctx.moveTo(sx, midY);
                    ctx.lineTo(sx + s, midY);
                    ctx.moveTo(sx + s * 0.5, sy + s - WALL_HEIGHT_PX);
                    ctx.lineTo(sx + s * 0.5, midY);
                    ctx.moveTo(sx + s * 0.25, midY);
                    ctx.lineTo(sx + s * 0.25, sy + s);
                    ctx.moveTo(sx + s * 0.75, midY);
                    ctx.lineTo(sx + s * 0.75, sy + s);
                }
                ctx.stroke();
            }

            // Lighter beveled top cap shifted upward by WALL_HEIGHT_PX
            ctx.fillStyle = isWood ? "#8a5f42" : "#64748b";
            ctx.fillRect(sx, topY, s + 1, s + 1);
            ctx.fillStyle = "rgba(255, 255, 255, 0.08)";
            ctx.fillRect(sx + 1, topY + 1, s - 1, 3);
            ctx.strokeStyle = isWood ? "rgba(42, 24, 12, 0.35)" : "rgba(15, 23, 42, 0.35)";
            ctx.strokeRect(sx + 0.5, topY + 0.5, s, s);
        }

        if (shadeAlpha > 0) {
            ctx.fillStyle = `rgba(5, 10, 18, ${shadeAlpha.toFixed(2)})`;
            ctx.fillRect(sx, sy - WALL_HEIGHT_PX, s + 1, s + WALL_HEIGHT_PX + 1);
        }

        this.drawTileDamageOverlay(ctx, sx, tile.tileType === "Railing" ? sy : sy - WALL_HEIGHT_PX, s, tile);

        ctx.restore();
    }

    private describeMaterialWeakness(tileType: string): string {
        if (tileType === "StoneWall" || tileType === "StoneFloor" || tileType === "Rock" || tileType === "Boulder") {
            return "Earth (1.85x), Force (1.65x)";
        }
        return "Fire (2.2x), Sword (1.45x)";
    }

    private drawTileDamageOverlay(
        ctx: CanvasRenderingContext2D,
        sx: number,
        sy: number,
        s: number,
        tile: WorldTileSnapshot
    ): void {
        if (!tile.maxHealth || tile.health === undefined || tile.health >= tile.maxHealth - 0.1) {
            return;
        }
        const ratio = Math.max(0, Math.min(1, tile.health / tile.maxHealth));
        const damageFrac = 1 - ratio;

        // Draw crisp fracture crack lines proportional to structural damage
        ctx.strokeStyle = `rgba(15, 23, 42, ${(0.45 + damageFrac * 0.45).toFixed(2)})`;
        ctx.lineWidth = 1.6;
        ctx.beginPath();
        ctx.moveTo(sx + s * 0.22, sy + s * 0.20);
        ctx.lineTo(sx + s * 0.48, sy + s * 0.44);
        ctx.lineTo(sx + s * 0.36, sy + s * 0.72);
        if (damageFrac > 0.35) {
            ctx.moveTo(sx + s * 0.48, sy + s * 0.44);
            ctx.lineTo(sx + s * 0.78, sy + s * 0.62);
        }
        if (damageFrac > 0.65) {
            ctx.moveTo(sx + s * 0.68, sy + s * 0.18);
            ctx.lineTo(sx + s * 0.48, sy + s * 0.44);
        }
        ctx.stroke();

        // Compact structural durability bar at the top edge of the damaged tile
        const barW = s - 8;
        const barH = 4;
        const bx = sx + 4;
        const by = sy + 4;
        ctx.fillStyle = "rgba(2, 6, 14, 0.78)";
        ctx.fillRect(bx - 1, by - 1, barW + 2, barH + 2);
        ctx.fillStyle = ratio > 0.5 ? "#f59e0b" : "#ef4444";
        ctx.fillRect(bx, by, Math.max(1, barW * ratio), barH);
    }

    private drawDamageEvents(ctx: CanvasRenderingContext2D, width: number, height: number): void {
        ctx.save();
        ctx.textAlign = "center";
        ctx.textBaseline = "middle";

        for (const ev of this.damageEvents) {
            const sx = this.worldToScreenX(ev.x, width);
            const sy = this.worldToScreenY(ev.y, height, ev.z) - ev.progress * 36;
            const alpha = Math.max(0, 1 - ev.progress * ev.progress);
            const rgb = ASPECT_COLORS[ev.aspect] ?? "248, 250, 252";
            const isLevelUp = (ev.targetKind ?? "").toLowerCase() === "levelup";
            const isCritTag = ev.tag === "WEAK!" || ev.tag === "BROKEN!" || ev.tag === "CRATER!" || ev.tag === "KO!";

            ctx.globalAlpha = alpha;
            let label: string;
            if (isLevelUp) {
                const skill = (ev.tag || "").trim();
                const lvl = Math.round(ev.amount);
                label = skill && skill !== "+lvl"
                    ? (lvl > 0 ? `+lvl ${skill} ${lvl}` : `+lvl ${skill}`)
                    : (lvl > 0 ? `+lvl ${lvl}` : "+lvl");
            } else {
                label = ev.tag ? `-${Math.round(ev.amount)} ${ev.tag}` : `-${Math.round(ev.amount)}`;
            }
            ctx.font = isLevelUp || isCritTag
                ? '800 13px "Segoe UI", system-ui, sans-serif'
                : '700 12px "Segoe UI", system-ui, sans-serif';
            ctx.strokeStyle = "rgba(2, 6, 14, 0.9)";
            ctx.lineWidth = 3;
            ctx.strokeText(label, sx, sy);
            ctx.fillStyle = isLevelUp
                ? "#86efac"
                : isCritTag
                    ? "#fde047"
                    : `rgb(${rgb})`;
            ctx.fillText(label, sx, sy);
        }

        ctx.restore();
    }

    private drawBuildPreview(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        tileX: number,
        tileY: number,
        brushZ: number
    ): void {
        if (this.isTerrainSculptBrush(this.buildBrushType)) {
            const centerZ = this.getTerrainVertexHeight(tileX, tileY);
            const cx = this.worldToScreenX(tileX, width);
            const cy = this.worldToScreenY(tileY, height, centerZ);
            const isLowerOrReset = this.buildBrushType === "TerrainLower" || this.buildBrushType === "TerrainReset";
            const stroke = isLowerOrReset ? "rgba(251, 146, 60, 0.95)" : "rgba(74, 222, 128, 0.95)";
            const fill = isLowerOrReset ? "rgba(251, 146, 60, 0.22)" : "rgba(74, 222, 128, 0.22)";

            const nZ = this.getTerrainVertexHeight(tileX, tileY - 1);
            const sZ = this.getTerrainVertexHeight(tileX, tileY + 1);
            const wZ = this.getTerrainVertexHeight(tileX - 1, tileY);
            const eZ = this.getTerrainVertexHeight(tileX + 1, tileY);

            const nPt = [this.worldToScreenX(tileX, width), this.worldToScreenY(tileY - 1, height, nZ)];
            const sPt = [this.worldToScreenX(tileX, width), this.worldToScreenY(tileY + 1, height, sZ)];
            const wPt = [this.worldToScreenX(tileX - 1, width), this.worldToScreenY(tileY, height, wZ)];
            const ePt = [this.worldToScreenX(tileX + 1, width), this.worldToScreenY(tileY, height, eZ)];

            ctx.save();
            ctx.fillStyle = fill;
            ctx.strokeStyle = stroke;
            ctx.lineWidth = 2;
            ctx.beginPath();
            ctx.moveTo(nPt[0], nPt[1]);
            ctx.lineTo(ePt[0], ePt[1]);
            ctx.lineTo(sPt[0], sPt[1]);
            ctx.lineTo(wPt[0], wPt[1]);
            ctx.closePath();
            ctx.fill();
            ctx.stroke();

            ctx.fillStyle = stroke;
            ctx.beginPath();
            ctx.arc(cx, cy, 4.5, 0, Math.PI * 2);
            ctx.fill();

            const tag =
                this.buildBrushType === "TerrainRaise"
                    ? `Hill + (${tileX},${tileY}) Z:${centerZ.toFixed(2)}`
                    : this.buildBrushType === "TerrainLower"
                        ? `Hill − (${tileX},${tileY}) Z:${centerZ.toFixed(2)}`
                        : this.buildBrushType === "TerrainFlatten"
                            ? `Flatten → Z:${brushZ.toFixed(2)}`
                            : `Reset Hill (${tileX},${tileY})`;
            ctx.font = '700 10px "Segoe UI", system-ui, sans-serif';
            ctx.textAlign = "center";
            ctx.textBaseline = "bottom";
            ctx.fillStyle = isLowerOrReset ? "#fed7aa" : "#bbf7d0";
            ctx.fillText(tag, cx, cy - 10);
            ctx.restore();
            return;
        }

        const sx = this.worldToScreenX(tileX, width);
        const sy = this.worldToScreenY(tileY, height, brushZ);
        const s = PIXELS_PER_UNIT;
        const isErase = this.buildBrushType === "Empty";
        const isFlora =
            this.buildBrushType === "Tree" ||
            this.buildBrushType === "Bush" ||
            this.buildBrushType === "Sapling" ||
            this.buildBrushType === "Herb" ||
            this.buildBrushType === "Flower" ||
            this.buildBrushType === "Vine" ||
            this.buildBrushType === "Thornvine";
        const isStoneProp = this.buildBrushType === "Rock" || this.buildBrushType === "Boulder";
        const brushName = FRIENDLY_TILE_NAMES[this.buildBrushType] ?? this.buildBrushType;

        ctx.save();
        ctx.fillStyle = isErase
            ? "rgba(239, 68, 68, 0.22)"
            : isFlora
                ? "rgba(74, 222, 128, 0.22)"
                : isStoneProp
                    ? "rgba(168, 162, 158, 0.28)"
                    : "rgba(56, 189, 248, 0.22)";
        ctx.strokeStyle = isErase
            ? "rgba(248, 113, 113, 0.95)"
            : isFlora
                ? "rgba(74, 222, 128, 0.95)"
                : isStoneProp
                    ? "rgba(214, 211, 209, 0.95)"
                    : "rgba(125, 211, 252, 0.95)";
        ctx.lineWidth = 2;
        ctx.setLineDash([5, 4]);
        ctx.fillRect(sx, sy, s, s);
        ctx.strokeRect(sx + 1, sy + 1, s - 2, s - 2);

        ctx.setLineDash([]);
        ctx.font = '700 10px "Segoe UI", system-ui, sans-serif';
        ctx.textAlign = "center";
        ctx.textBaseline = "bottom";
        ctx.fillStyle = isErase ? "#fecaca" : isFlora ? "#bbf7d0" : isStoneProp ? "#e7e5e4" : "#bae6fd";
        ctx.fillText(`${brushName} (${tileX},${tileY}) Z:${brushZ.toFixed(1)}`, sx + s * 0.5, sy - 4);
        ctx.restore();
    }

    private drawVitalAura(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        cells: VitalAuraCell[],
        isAbove = false,
        localPlayer: WorldEntityView | null = null,
        buildingColumns?: ReadonlySet<string>
    ): void {
        const pulse = 0.92 + Math.sin(this.animTime * 2.2) * 0.08;
        const baseLayerAlpha = ctx.globalAlpha;
        ctx.save();

        for (const cell of cells) {
            const cellZ = cell.centerZ ?? 0;
            const terrainAtCell = this.getTerrainHeight(cell.centerX, cell.centerY);
            const inBuilding = buildingColumns?.has(`${Math.floor(cell.centerX)},${Math.floor(cell.centerY)}`) ?? false;
            const renderZ = !inBuilding && Math.abs(cellZ - terrainAtCell) <= 0.65 ? terrainAtCell : cellZ;
            const sx = this.worldToScreenX(cell.centerX, width);
            const sy = this.worldToScreenY(cell.centerY, height, renderZ);
            const amountFactor = Math.min(1, Math.sqrt(Math.max(0, cell.amount) / 600));
            const densityFactor = Math.min(1, cell.density / 2.2);
            const radiusPx = cell.cellSize * PIXELS_PER_UNIT * (0.42 + 0.44 * amountFactor) * pulse;

            if (sx + radiusPx < 0 || sx - radiusPx > width || sy + radiusPx < 0 || sy - radiusPx > height) {
                continue;
            }

            let cellFade = 1;
            if (isAbove && inBuilding && localPlayer) {
                const distSelf = Math.hypot(cell.centerX - localPlayer.renderX, cell.centerY - localPlayer.renderY);
                const focusX = localPlayer.renderX + localPlayer.facingX * 1.35;
                const focusY = localPlayer.renderY + localPlayer.facingY * 1.35;
                const d = Math.min(distSelf, Math.hypot(cell.centerX - focusX, cell.centerY - focusY));
                cellFade = d <= 1.35 ? 0.14 : d < 3.4 ? 0.14 + ((d - 1.35) / 2.05) * 0.86 : 1;
            }
            ctx.globalAlpha = (!inBuilding && Math.abs(cellZ - terrainAtCell) <= 0.65)
                ? 1
                : baseLayerAlpha * cellFade;

            const rgb = ASPECT_COLORS[cell.aspect] ?? ASPECT_COLORS.Pure;
            const alpha = Math.min(0.56, (0.14 + densityFactor * 0.38) * (0.35 + 0.65 * amountFactor));

            const grad = ctx.createRadialGradient(sx, sy, 2, sx, sy, radiusPx);
            grad.addColorStop(0, `rgba(${rgb}, ${alpha.toFixed(3)})`);
            grad.addColorStop(0.6, `rgba(${rgb}, ${(alpha * 0.42).toFixed(3)})`);
            grad.addColorStop(1, `rgba(${rgb}, 0)`);

            ctx.fillStyle = grad;
            ctx.beginPath();
            ctx.arc(sx, sy, radiusPx, 0, Math.PI * 2);
            ctx.fill();

            // Label visible aura cells so Copper Sight players can read aspect(s), elevation, density, and amount.
            if (cell.amount >= 20 && cell.density >= 0.25) {
                const aspectTitle = cell.secondaryAspect
                    ? `${cell.aspect}+${cell.secondaryAspect}`
                    : cell.aspect;
                const zTag = Math.abs(cellZ) >= 0.5
                    ? ` [Z${cellZ > 0 ? "+" : ""}${Math.round(cellZ)}]`
                    : "";
                ctx.fillStyle = `rgba(${rgb}, 0.92)`;
                ctx.font = '600 11px "Segoe UI", system-ui, sans-serif';
                ctx.textAlign = "center";
                ctx.textBaseline = "middle";
                ctx.fillText(`${aspectTitle} ${cell.density.toFixed(1)}x${zTag}`, sx, sy - 6);

                ctx.fillStyle = "rgba(230, 237, 243, 0.78)";
                ctx.font = '500 10px "Segoe UI", system-ui, sans-serif';
                ctx.fillText(`Amt ${Math.round(cell.amount)}`, sx, sy + 7);
            }
        }

        ctx.restore();
    }

    /**
     * Renders the continuous 2.5D rolling-hills terrain mesh back-to-front (North -> South) with
     * directional NW sunlight shading, steep cliff rock-face cues, subtle 0.5-unit topographic
     * contour lines, terrain-following grid lines, and chunk labels.
     */
    private drawRollingTerrainMesh(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        globalShadeAlpha: number
    ): void {
        const halfUnitsX = width / (2 * PIXELS_PER_UNIT) + 2;
        const halfUnitsY = height / (2 * PIXELS_PER_UNIT) + 4;

        const minX = Math.floor(this.cameraX - halfUnitsX);
        const maxX = Math.ceil(this.cameraX + halfUnitsX);
        const minY = Math.floor(this.cameraY - halfUnitsY);
        const maxY = Math.ceil(this.cameraY + halfUnitsY);

        const cols = maxX - minX + 2;
        const rows = maxY - minY + 2;
        const zGrid = new Float32Array(cols * rows);
        const syGrid = new Float32Array(cols * rows);
        const sxCol = new Float32Array(cols);

        for (let ix = 0; ix < cols; ix++) {
            sxCol[ix] = this.worldToScreenX(minX + ix, width);
        }
        for (let iy = 0; iy < rows; iy++) {
            const wy = minY + iy;
            const rowOffset = iy * cols;
            for (let ix = 0; ix < cols; ix++) {
                const wx = minX + ix;
                const vz = this.getTerrainVertexHeight(wx, wy);
                zGrid[rowOffset + ix] = vz;
                syGrid[rowOffset + ix] = this.worldToScreenY(wy, height, vz);
            }
        }

        ctx.save();
        // Draw each 1x1 ground quad North-to-South so nearer ridges cleanly overlap valleys behind them.
        for (let iy = 0; iy < rows - 1; iy++) {
            const r0 = iy * cols;
            const r1 = (iy + 1) * cols;

            for (let ix = 0; ix < cols - 1; ix++) {
                const z00 = zGrid[r0 + ix];
                const z10 = zGrid[r0 + ix + 1];
                const z01 = zGrid[r1 + ix];
                const z11 = zGrid[r1 + ix + 1];

                const x0 = sxCol[ix];
                const x1 = sxCol[ix + 1];
                const y00 = syGrid[r0 + ix];
                const y10 = syGrid[r0 + ix + 1];
                const y01 = syGrid[r1 + ix];
                const y11 = syGrid[r1 + ix + 1];

                const minSy = Math.min(y00, y10, y01, y11);
                const maxSy = Math.max(y00, y10, y01, y11);
                if (maxSy < -4 || minSy > height + 4 || x1 < -4 || x0 > width + 4) {
                    continue;
                }

                const avgZ = (z00 + z10 + z01 + z11) * 0.25;
                const dzdx = ((z10 - z00) + (z11 - z01)) * 0.5;
                const dzdy = ((z01 - z00) + (z11 - z10)) * 0.5;
                const slope = Math.hypot(dzdx, dzdy);

                // Directional lighting from upper-left NW sky: sunlit slopes brighten, opposite slopes deepen.
                const light = Math.max(-1, Math.min(1, (-dzdx * 0.72 - dzdy * 0.68) * 1.45));
                const elevLift = Math.max(-0.6, Math.min(1.6, avgZ));

                let r: number;
                let g: number;
                let b: number;
                if (slope > 0.82) {
                    // Steep impassable cliff crag (rocky slate cue)
                    const rock = 56 + light * 22 + elevLift * 6;
                    r = Math.round(Math.max(24, Math.min(125, rock * 0.96)));
                    g = Math.round(Math.max(28, Math.min(130, rock * 1.02)));
                    b = Math.round(Math.max(36, Math.min(145, rock * 1.12)));
                } else {
                    // Sacred Valley twilight meadow -> sunlit highland sage ridges -> mossy valley basins
                    r = Math.round(Math.max(8, Math.min(92, 16 + elevLift * 9 + light * 22 + (avgZ > 1.3 ? (avgZ - 1.3) * 14 : 0))));
                    g = Math.round(Math.max(14, Math.min(118, 28 + elevLift * 14 + light * 30)));
                    b = Math.round(Math.max(18, Math.min(104, 34 + elevLift * 7 + light * 16 + (avgZ < -0.2 ? 6 : 0))));
                }

                ctx.fillStyle = `rgb(${r}, ${g}, ${b})`;
                ctx.beginPath();
                ctx.moveTo(x0, y00);
                ctx.lineTo(x1 + 0.6, y10);
                ctx.lineTo(x1 + 0.6, y11 + 0.6);
                ctx.lineTo(x0, y01 + 0.6);
                ctx.closePath();
                ctx.fill();

                // Subtle topographic contour lines every 0.5 Z so hill shape reads clearly at a glance!
                const minZ = Math.min(z00, z10, z01, z11);
                const maxZ = Math.max(z00, z10, z01, z11);
                if (maxZ - minZ > 0.02) {
                    const firstLevel = Math.ceil(minZ * 2) * 0.5;
                    for (let lvl = firstLevel; lvl <= maxZ; lvl += 0.5) {
                        if (Math.abs(lvl) < 0.01) {
                            continue;
                        }
                        const pts: [number, number][] = [];
                        const addEdge = (za: number, zb: number, xa: number, ya: number, xb: number, yb: number) => {
                            if ((za <= lvl && zb > lvl) || (zb <= lvl && za > lvl)) {
                                const t = (lvl - za) / (zb - za);
                                pts.push([xa + (xb - xa) * t, ya + (yb - ya) * t]);
                            }
                        };
                        addEdge(z00, z10, x0, y00, x1, y10);
                        addEdge(z10, z11, x1, y10, x1, y11);
                        addEdge(z11, z01, x1, y11, x0, y01);
                        addEdge(z01, z00, x0, y01, x0, y00);
                        if (pts.length >= 2) {
                            const isMajor = Math.abs(lvl - Math.round(lvl)) < 0.01;
                            ctx.strokeStyle = isMajor
                                ? "rgba(186, 230, 253, 0.18)"
                                : "rgba(148, 163, 184, 0.09)";
                            ctx.lineWidth = isMajor ? 1.2 : 0.85;
                            ctx.beginPath();
                            ctx.moveTo(pts[0][0], pts[0][1]);
                            ctx.lineTo(pts[1][0], pts[1][1]);
                            ctx.stroke();
                        }
                    }
                }
            }
        }

        // Terrain-following subtle 1-unit grid mesh
        ctx.strokeStyle = "rgba(148, 175, 195, 0.075)";
        ctx.lineWidth = 1;
        ctx.beginPath();
        for (let iy = 0; iy < rows; iy++) {
            const rowOffset = iy * cols;
            ctx.moveTo(sxCol[0], syGrid[rowOffset]);
            for (let ix = 1; ix < cols; ix++) {
                ctx.lineTo(sxCol[ix], syGrid[rowOffset + ix]);
            }
        }
        for (let ix = 0; ix < cols; ix++) {
            ctx.moveTo(sxCol[ix], syGrid[ix]);
            for (let iy = 1; iy < rows; iy++) {
                ctx.lineTo(sxCol[ix], syGrid[iy * cols + ix]);
            }
        }
        ctx.stroke();

        // Chunk boundaries & labels draped onto the rolling hills
        const localPlayer = this.getLocalPlayer();
        const playerChunkX = localPlayer ? localPlayer.chunkX : 0;
        const playerChunkY = localPlayer ? localPlayer.chunkY : 0;
        const minChunkX = Math.floor(minX / CHUNK_SIZE_UNITS);
        const maxChunkX = Math.floor(maxX / CHUNK_SIZE_UNITS);
        const minChunkY = Math.floor(minY / CHUNK_SIZE_UNITS);
        const maxChunkY = Math.floor(maxY / CHUNK_SIZE_UNITS);

        ctx.strokeStyle = "rgba(56, 189, 248, 0.22)";
        ctx.lineWidth = 1.4;
        ctx.beginPath();
        for (let cx = minChunkX; cx <= maxChunkX + 1; cx++) {
            const wx = cx * CHUNK_SIZE_UNITS;
            const ix = wx - minX;
            if (ix < 0 || ix >= cols) continue;
            ctx.moveTo(sxCol[ix], syGrid[ix]);
            for (let iy = 1; iy < rows; iy++) {
                ctx.lineTo(sxCol[ix], syGrid[iy * cols + ix]);
            }
        }
        for (let cy = minChunkY; cy <= maxChunkY + 1; cy++) {
            const wy = cy * CHUNK_SIZE_UNITS;
            const iy = wy - minY;
            if (iy < 0 || iy >= rows) continue;
            const rowOffset = iy * cols;
            ctx.moveTo(sxCol[0], syGrid[rowOffset]);
            for (let ix = 1; ix < cols; ix++) {
                ctx.lineTo(sxCol[ix], syGrid[rowOffset + ix]);
            }
        }
        ctx.stroke();

        for (let cy = minChunkY; cy <= maxChunkY; cy++) {
            for (let cx = minChunkX; cx <= maxChunkX; cx++) {
                const wx = cx * CHUNK_SIZE_UNITS;
                const wy = cy * CHUNK_SIZE_UNITS;
                const cornerZ = this.getTerrainVertexHeight(wx, wy);
                const left = this.worldToScreenX(wx, width);
                const top = this.worldToScreenY(wy, height, cornerZ);
                const isCurrentChunk = cx === playerChunkX && cy === playerChunkY;

                ctx.fillStyle = isCurrentChunk
                    ? "rgba(56, 189, 248, 0.50)"
                    : "rgba(148, 163, 184, 0.28)";
                ctx.font = '600 12px "Segoe UI", system-ui, sans-serif';
                ctx.textAlign = "left";
                ctx.textBaseline = "top";
                ctx.fillText(`Chunk (${cx}, ${cy})`, left + 10, top + 10);
            }
        }

        if (globalShadeAlpha > 0) {
            ctx.fillStyle = `rgba(5, 10, 18, ${globalShadeAlpha.toFixed(2)})`;
            ctx.fillRect(0, 0, width, height);
        }

        ctx.restore();
    }

    private drawOriginMarker(ctx: CanvasRenderingContext2D, width: number, height: number): void {
        const originZ = this.getTerrainHeight(0, 0);
        const ox = this.worldToScreenX(0, width);
        const oy = this.worldToScreenY(0, height, originZ);

        ctx.save();
        ctx.strokeStyle = "rgba(245, 158, 11, 0.45)";
        ctx.lineWidth = 1.5;

        ctx.beginPath();
        ctx.arc(ox, oy, 12, 0, Math.PI * 2);
        ctx.stroke();

        ctx.beginPath();
        ctx.moveTo(ox - 18, oy);
        ctx.lineTo(ox + 18, oy);
        ctx.moveTo(ox, oy - 18);
        ctx.lineTo(ox, oy + 18);
        ctx.stroke();

        ctx.fillStyle = "rgba(245, 158, 11, 0.65)";
        ctx.font = '500 11px "Segoe UI", system-ui, sans-serif';
        ctx.textAlign = "center";
        ctx.textBaseline = "top";
        ctx.fillText("Origin (0, 0)", ox, oy + 20);
        ctx.restore();
    }

    private drawNpc(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        npc: WorldNpcSnapshot
    ): void {
        const sx = this.worldToScreenX(npc.x, width);
        const sy = this.worldToScreenY(npc.y, height, npc.z);
        const radius = npc.isHostile ? 11 : 13;
        const faceX = npc.facingX ?? 0;
        const faceY = npc.facingY ?? 1;
        const faceLen = Math.hypot(faceX, faceY) || 1;

        ctx.save();
        ctx.fillStyle = npc.colorHex || "#fbbf24";
        ctx.strokeStyle = npc.isHostile ? "rgba(248, 113, 113, 0.95)" : "rgba(226, 232, 240, 0.85)";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(sx, sy - 4, radius, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();

        // Facing tick so combat standoff reads clearly (NPCs hold distance while looking at the player).
        ctx.strokeStyle = npc.isHostile ? "rgba(254, 202, 202, 0.9)" : "rgba(226, 232, 240, 0.75)";
        ctx.lineWidth = 2;
        ctx.lineCap = "round";
        ctx.beginPath();
        ctx.moveTo(sx, sy - 4);
        ctx.lineTo(sx + (faceX / faceLen) * (radius + 6), sy - 4 + (faceY / faceLen) * (radius + 6));
        ctx.stroke();

        ctx.fillStyle = "#0f172a";
        ctx.font = '600 12px "Segoe UI", system-ui, sans-serif';
        ctx.textAlign = "center";
        ctx.textBaseline = "middle";
        ctx.fillText(npc.iconGlyph || "☺", sx, sy - 4);

        ctx.fillStyle = "rgba(248, 250, 252, 0.92)";
        ctx.font = '600 11px "Segoe UI", system-ui, sans-serif';
        ctx.textBaseline = "top";
        ctx.fillText(npc.name, sx, sy + radius + 2);

        if (npc.maxHealth > 0 && npc.health < npc.maxHealth) {
            const ratio = Math.max(0, Math.min(1, npc.health / npc.maxHealth));
            const barW = 28;
            const barX = sx - barW / 2;
            const barY = sy - radius - 12;
            ctx.fillStyle = "rgba(15, 23, 42, 0.75)";
            ctx.fillRect(barX, barY, barW, 4);
            ctx.fillStyle = npc.isHostile ? "#f87171" : "#4ade80";
            ctx.fillRect(barX, barY, barW * ratio, 4);
        }
        ctx.restore();
    }

    private drawEntity(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        entity: WorldEntityView,
        selfZ = 0,
        isOutdoorHill = false
    ): void {
        const sx = this.worldToScreenX(entity.renderX, width);
        const sy = this.worldToScreenY(entity.renderY, height, entity.renderZ);
        const dz = entity.renderZ - selfZ;
        const radius = !isOutdoorHill && dz < -0.35 ? 13 : 15;

        ctx.save();
        if (!entity.isLocal && !isOutdoorHill && dz > 0.35) {
            ctx.globalAlpha = Math.max(0.32, 0.62 - dz * 0.14);
        } else if (!entity.isLocal && !isOutdoorHill && dz < -0.35) {
            ctx.globalAlpha = Math.max(0.55, 0.85 - Math.abs(dz) * 0.12);
        }

        // Subtle shadow directly under the character's feet
        ctx.fillStyle = "rgba(0, 0, 0, 0.38)";
        ctx.beginPath();
        ctx.ellipse(sx, sy + radius * 0.65, radius * 0.85, radius * 0.38, 0, 0, Math.PI * 2);
        ctx.fill();

        // Active cycling / focusing / burn visual rings visible to everyone nearby.
        if (entity.isBurned) {
            const pulse = 1 + Math.sin(this.animTime * 16) * 0.14;
            ctx.strokeStyle = "rgba(239, 68, 68, 0.85)";
            ctx.lineWidth = 3;
            ctx.beginPath();
            ctx.arc(sx, sy, (radius + 9) * pulse, 0, Math.PI * 2);
            ctx.stroke();
        } else if (entity.activeAction === "Cycle") {
            // Inward-contracting cycling ring
            const phase = 1 - ((this.animTime * 1.4) % 1);
            ctx.strokeStyle = `rgba(56, 189, 248, ${(0.25 + phase * 0.65).toFixed(2)})`;
            ctx.lineWidth = 2.5;
            ctx.beginPath();
            ctx.arc(sx, sy, radius + 5 + phase * 22, 0, Math.PI * 2);
            ctx.stroke();
        } else if (entity.activeAction === "Focus") {
            // Tight pulsing compression ring
            const pulse = 0.9 + Math.sin(this.animTime * 7) * 0.12;
            ctx.strokeStyle = "rgba(34, 197, 94, 0.85)";
            ctx.lineWidth = 3;
            ctx.beginPath();
            ctx.arc(sx, sy, (radius + 6) * pulse, 0, Math.PI * 2);
            ctx.stroke();
        }

        if (entity.activeEnforcerTarget && entity.activeEnforcerAspect) {
            const enfRgb = ASPECT_COLORS[entity.activeEnforcerAspect] ?? ASPECT_COLORS.Pure;
            const pulse = 1 + Math.sin(this.animTime * 9) * 0.1;
            ctx.strokeStyle = `rgba(${enfRgb}, 0.9)`;
            ctx.lineWidth = entity.activeEnforcerTarget === "FullBody" ? 3.5 : 2.5;
            if (entity.activeEnforcerTarget === "Legs") {
                ctx.setLineDash([6, 4]);
                ctx.beginPath();
                ctx.arc(sx, sy, (radius + 9) * pulse, this.animTime * 4, this.animTime * 4 + Math.PI * 1.6);
                ctx.stroke();
                ctx.setLineDash([]);
            } else if (entity.activeEnforcerTarget === "Arms") {
                const fAngle = Math.atan2(entity.facingY, entity.facingX);
                ctx.beginPath();
                ctx.arc(sx, sy, (radius + 8) * pulse, fAngle - 0.9, fAngle + 0.9);
                ctx.stroke();
            } else {
                ctx.beginPath();
                ctx.arc(sx, sy, (radius + 9) * pulse, 0, Math.PI * 2);
                ctx.stroke();
            }
        }

        const glowRgb = entity.isLocal ? "56, 189, 248" : "34, 197, 94";
        const glow = ctx.createRadialGradient(sx, sy, radius * 0.4, sx, sy, radius * 2.1);
        glow.addColorStop(0, `rgba(${glowRgb}, 0.35)`);
        glow.addColorStop(1, `rgba(${glowRgb}, 0)`);
        ctx.fillStyle = glow;
        ctx.beginPath();
        ctx.arc(sx, sy, radius * 2.1, 0, Math.PI * 2);
        ctx.fill();

        // Weapon stick — swings when a melee Swing/Thrust/Smash effect is owned by this entity.
        const baseAngle = Math.atan2(entity.facingY, entity.facingX);
        const swingFx = this.activeEffects.find(
            (fx) =>
                fx.ownerCharacterId === entity.id &&
                (fx.style === "Swing" || fx.style === "Thrust" || fx.style === "Smash" || fx.style === "Slash") &&
                fx.range <= 3.5
        );
        let stickAngle = baseAngle;
        let stickLen = radius + 7;
        if (swingFx) {
            const t = Math.min(1, Math.max(0, swingFx.progress));
            if (swingFx.style === "Thrust") {
                // Jab: extend forward then retract.
                const jab = t < 0.45 ? t / 0.45 : Math.max(0, 1 - (t - 0.45) / 0.55);
                stickLen = radius + 7 + jab * 16;
                stickAngle = baseAngle;
            } else if (swingFx.style === "Smash") {
                // Overhead smash: raise then slam.
                const raise = t < 0.35 ? -0.9 * (t / 0.35) : -0.9 + 1.3 * Math.min(1, (t - 0.35) / 0.4);
                stickAngle = baseAngle + raise;
                stickLen = radius + 10;
            } else {
                // Arc swing across facing cone.
                const sweep = -0.95 + 1.9 * Math.min(1, t / 0.55);
                stickAngle = baseAngle + sweep;
                stickLen = radius + 12;
            }
        }

        const tipX = sx + Math.cos(stickAngle) * stickLen;
        const tipY = sy + Math.sin(stickAngle) * stickLen;
        ctx.strokeStyle = swingFx ? "#f8fafc" : "#e6edf3";
        ctx.lineWidth = swingFx ? 3.4 : 2.5;
        ctx.lineCap = "round";
        ctx.beginPath();
        ctx.moveTo(sx, sy);
        ctx.lineTo(tipX, tipY);
        ctx.stroke();
        if (swingFx) {
            ctx.fillStyle = "rgba(248, 250, 252, 0.95)";
            ctx.beginPath();
            ctx.arc(tipX, tipY, 3.2, 0, Math.PI * 2);
            ctx.fill();
        }

        ctx.fillStyle = entity.isBurned ? "#ef4444" : entity.isLocal ? "#38bdf8" : "#22c55e";
        ctx.strokeStyle = "#e6edf3";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(sx, sy, radius, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();

        ctx.font = '600 13px "Segoe UI", system-ui, sans-serif';
        ctx.textAlign = "center";
        ctx.textBaseline = "bottom";
        ctx.fillStyle = "#e6edf3";
        ctx.fillText(entity.name, sx, sy - radius - 10);

        ctx.font = '500 11px "Segoe UI", system-ui, sans-serif';
        ctx.fillStyle = "#8b9bb0";
        const zDeltaTag = !entity.isLocal && Math.abs(dz) >= 0.35
            ? ` (${dz > 0 ? "+" : ""}${dz.toFixed(1)}z)`
            : "";
        ctx.fillText(`${entity.stage}${zDeltaTag}`, sx, sy - radius + 2);

        // Overhead mini health bar whenever a player is below full health
        if (entity.maxHealth > 0 && entity.health < entity.maxHealth - 0.1) {
            const ratio = Math.max(0, Math.min(1, entity.health / entity.maxHealth));
            const barW = 36;
            const barH = 5;
            const bx = sx - barW * 0.5;
            const by = sy + radius + 6;
            ctx.fillStyle = "rgba(2, 6, 14, 0.8)";
            ctx.fillRect(bx - 1, by - 1, barW + 2, barH + 2);
            ctx.fillStyle = ratio > 0.4 ? "#22c55e" : "#ef4444";
            ctx.fillRect(bx, by, barW * ratio, barH);
        }

        ctx.restore();
    }

    private drawForgedConstructs(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        constructs: ForgedConstructSnapshot[]
    ): void {
        ctx.save();
        for (const c of constructs) {
            const sx = this.worldToScreenX(c.x, width);
            const sy = this.worldToScreenY(c.y, height, c.z ?? 0);
            const rPx = c.radius * PIXELS_PER_UNIT;
            const rgb = ASPECT_COLORS[c.aspect] ?? ASPECT_COLORS.Pure;
            const alpha = Math.min(1, c.remainingRatio * 3.5);

            ctx.save();
            ctx.translate(sx, sy);

            if (c.shape === "Blade") {
                const angle = Math.atan2(c.dirY, c.dirX);
                ctx.rotate(angle);
                ctx.fillStyle = `rgba(${rgb}, ${(0.75 * alpha).toFixed(2)})`;
                ctx.strokeStyle = `rgba(255, 255, 255, ${(0.9 * alpha).toFixed(2)})`;
                ctx.lineWidth = 2;
                ctx.beginPath();
                ctx.moveTo(-rPx * 0.7, -5);
                ctx.lineTo(rPx * 0.55, -7);
                ctx.lineTo(rPx * 1.1, 0);
                ctx.lineTo(rPx * 0.55, 7);
                ctx.lineTo(-rPx * 0.7, 5);
                ctx.closePath();
                ctx.fill();
                ctx.stroke();
            } else if (c.shape === "Shield") {
                const grad = ctx.createRadialGradient(0, 0, rPx * 0.25, 0, 0, rPx);
                grad.addColorStop(0, `rgba(${rgb}, ${(0.12 * alpha).toFixed(2)})`);
                grad.addColorStop(0.8, `rgba(${rgb}, ${(0.35 * alpha).toFixed(2)})`);
                grad.addColorStop(1, `rgba(255, 255, 255, ${(0.75 * alpha).toFixed(2)})`);
                ctx.fillStyle = grad;
                ctx.strokeStyle = `rgba(${rgb}, ${(0.9 * alpha).toFixed(2)})`;
                ctx.lineWidth = 3;
                ctx.beginPath();
                ctx.arc(0, 0, rPx, 0, Math.PI * 2);
                ctx.fill();
                ctx.stroke();
            } else {
                const pulse = 1 + Math.sin(this.animTime * 6) * 0.1;
                const grad = ctx.createRadialGradient(0, 0, 2, 0, 0, rPx * 0.85 * pulse);
                grad.addColorStop(0, `rgba(255, 255, 255, ${(0.95 * alpha).toFixed(2)})`);
                grad.addColorStop(0.5, `rgba(${rgb}, ${(0.72 * alpha).toFixed(2)})`);
                grad.addColorStop(1, `rgba(${rgb}, 0)`);
                ctx.fillStyle = grad;
                ctx.beginPath();
                ctx.arc(0, 0, rPx * 0.85 * pulse, 0, Math.PI * 2);
                ctx.fill();
            }

            ctx.font = '600 10px "Segoe UI", system-ui, sans-serif';
            ctx.textAlign = "center";
            ctx.fillStyle = `rgba(230, 237, 243, ${(0.85 * alpha).toFixed(2)})`;
            ctx.fillText(c.name, 0, -rPx * 0.65 - 6);
            ctx.restore();
        }
        ctx.restore();
    }

    private drawWorldFields(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        fields: WorldFieldEffectSnapshot[]
    ): void {
        ctx.save();
        for (const field of fields) {
            const sx = this.worldToScreenX(field.x, width);
            const sy = this.worldToScreenY(field.y, height, field.z ?? 0);
            const fade = Math.min(1, Math.max(0.15, field.remainingRatio));
            const intensity = Math.min(1.6, Math.max(0.35, field.intensity ?? 1));
            const rPx = field.radius * PIXELS_PER_UNIT;
            const hex = field.colorHint || "#94a3b8";
            const rgb = this.hexToRgb(hex) ?? "148, 163, 184";
            const isBurn = (field.kind || "").toLowerCase() === "burn";
            const isPuddle = (field.kind || "").toLowerCase() === "puddle";

            const grad = ctx.createRadialGradient(sx, sy, rPx * 0.08, sx, sy, rPx);
            grad.addColorStop(0, `rgba(${rgb}, ${(0.34 * fade * intensity).toFixed(2)})`);
            grad.addColorStop(0.65, `rgba(${rgb}, ${(0.16 * fade).toFixed(2)})`);
            grad.addColorStop(1, `rgba(${rgb}, 0)`);
            ctx.fillStyle = grad;
            ctx.beginPath();
            ctx.ellipse(sx, sy, rPx, rPx * (isPuddle ? 0.72 : 0.88), 0, 0, Math.PI * 2);
            ctx.fill();

            ctx.strokeStyle = `rgba(${rgb}, ${(0.75 * fade).toFixed(2)})`;
            ctx.lineWidth = isBurn ? 2.5 : 1.8;
            if (isBurn) {
                ctx.setLineDash([6, 5]);
            }
            ctx.beginPath();
            ctx.ellipse(sx, sy, rPx, rPx * (isPuddle ? 0.72 : 0.88), 0, 0, Math.PI * 2);
            ctx.stroke();
            ctx.setLineDash([]);

            ctx.font = '600 10px "Segoe UI", system-ui, sans-serif';
            ctx.textAlign = "center";
            ctx.fillStyle = `rgba(255, 255, 255, ${(0.78 * fade).toFixed(2)})`;
            ctx.fillText(field.kind, sx, sy - rPx * 0.55 - 4);
        }
        ctx.restore();
    }

    private hexToRgb(hex: string): string | null {
        const cleaned = hex.replace("#", "").trim();
        if (cleaned.length !== 6) {
            return null;
        }
        const r = Number.parseInt(cleaned.slice(0, 2), 16);
        const g = Number.parseInt(cleaned.slice(2, 4), 16);
        const b = Number.parseInt(cleaned.slice(4, 6), 16);
        if ([r, g, b].some((n) => Number.isNaN(n))) {
            return null;
        }
        return `${r}, ${g}, ${b}`;
    }

    private drawRulerZones(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        zones: RulerZoneSnapshot[]
    ): void {
        ctx.save();
        for (const z of zones) {
            const sx = this.worldToScreenX(z.centerX, width);
            const sy = this.worldToScreenY(z.centerY, height, z.centerZ ?? 0);
            const t = Math.min(1, Math.max(0, z.progress));
            const expand = Math.min(1, t * 2.5);
            const fade = Math.max(0, 1 - t * t);
            const rPx = z.radius * PIXELS_PER_UNIT * expand;
            const rgb = ASPECT_COLORS[z.aspect] ?? ASPECT_COLORS.Fire;

            const grad = ctx.createRadialGradient(sx, sy, rPx * 0.1, sx, sy, rPx);
            grad.addColorStop(0, `rgba(${rgb}, ${(0.28 * fade).toFixed(2)})`);
            grad.addColorStop(0.7, `rgba(${rgb}, ${(0.18 * fade).toFixed(2)})`);
            grad.addColorStop(1, `rgba(${rgb}, 0)`);
            ctx.fillStyle = grad;
            ctx.beginPath();
            ctx.arc(sx, sy, rPx, 0, Math.PI * 2);
            ctx.fill();

            ctx.strokeStyle = `rgba(${rgb}, ${(0.85 * fade).toFixed(2)})`;
            ctx.lineWidth = 3;
            ctx.setLineDash([12, 8]);
            ctx.beginPath();
            ctx.arc(sx, sy, rPx, this.animTime * 2.5, this.animTime * 2.5 + Math.PI * 2);
            ctx.stroke();

            ctx.setLineDash([]);
            ctx.strokeStyle = `rgba(255, 255, 255, ${(0.55 * fade).toFixed(2)})`;
            ctx.lineWidth = 1.5;
            ctx.beginPath();
            ctx.arc(sx, sy, rPx * 0.62, 0, Math.PI * 2);
            ctx.stroke();

            ctx.font = '700 12px "Segoe UI", system-ui, sans-serif';
            ctx.textAlign = "center";
            ctx.fillStyle = `rgba(255, 255, 255, ${(0.9 * fade).toFixed(2)})`;
            ctx.fillText(z.name, sx, sy - rPx * 0.65 - 6);
        }
        ctx.restore();
    }

    private drawStrikerEffects(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        effects: StrikerEffectSnapshot[]
    ): void {
        ctx.save();

        for (const fx of effects) {
            const rgb = ASPECT_COLORS[fx.aspect] ?? ASPECT_COLORS.Pure;
            const ox = this.worldToScreenX(fx.originX, width);
            const oy = this.worldToScreenY(fx.originY, height, fx.originZ ?? 0);
            const angle = Math.atan2(fx.dirY, fx.dirX);
            const rangePx = fx.range * PIXELS_PER_UNIT;
            const t = Math.min(1, Math.max(0, fx.progress));
            const fade = Math.max(0, 1 - t * t);

            ctx.save();
            ctx.translate(ox, oy);
            ctx.rotate(angle);

            if (fx.style === "Flame") {
                // Expanding roaring flame cone with layered tongues
                const length = rangePx * Math.min(1, t * 2.2);
                const halfSpread = length * 0.24;

                const grad = ctx.createLinearGradient(16, 0, length, 0);
                grad.addColorStop(0, `rgba(255, 245, 200, ${(0.85 * fade).toFixed(2)})`);
                grad.addColorStop(0.35, `rgba(${rgb}, ${(0.75 * fade).toFixed(2)})`);
                grad.addColorStop(1, `rgba(220, 38, 38, 0)`);

                ctx.fillStyle = grad;
                ctx.beginPath();
                ctx.moveTo(14, -5);
                ctx.lineTo(length, -halfSpread);
                ctx.quadraticCurveTo(length + 18, 0, length, halfSpread);
                ctx.lineTo(14, 5);
                ctx.closePath();
                ctx.fill();

                // Flickering ember sparks
                for (let i = 0; i < 6; i++) {
                    const frac = ((i + 0.5) / 6) * Math.min(1, t * 2);
                    const px = 18 + frac * rangePx * 0.9;
                    const py = Math.sin(this.animTime * 28 + i * 2.1) * (frac * halfSpread * 0.7);
                    ctx.fillStyle = `rgba(254, 240, 138, ${(0.8 * fade).toFixed(2)})`;
                    ctx.beginPath();
                    ctx.arc(px, py, 3.5 * fade + 1, 0, Math.PI * 2);
                    ctx.fill();
                }
            } else if (fx.style === "Slash" || fx.style === "Swing") {
                // Fast-moving razor crescent / melee weapon arc
                const dist = fx.style === "Swing" ? 14 + rangePx * Math.min(1, t * 1.35) : 20 + rangePx * t;
                const arcRadius = fx.style === "Swing" ? 22 + t * 16 : 30 + t * 20;
                const sweep = fx.style === "Swing" ? 1.05 : 0.75;

                ctx.strokeStyle = `rgba(${rgb}, ${(0.45 * fade).toFixed(2)})`;
                ctx.lineWidth = (fx.style === "Swing" ? 8 : 10) * fade + 2;
                ctx.lineCap = "round";
                ctx.beginPath();
                ctx.arc(dist - arcRadius * 0.5, 0, arcRadius, -sweep, sweep);
                ctx.stroke();

                ctx.strokeStyle = `rgba(255, 255, 255, ${(0.95 * fade).toFixed(2)})`;
                ctx.lineWidth = fx.style === "Swing" ? 2.8 : 3.5;
                ctx.beginPath();
                ctx.arc(dist - arcRadius * 0.45, 0, arcRadius, -sweep * 0.92, sweep * 0.92);
                ctx.stroke();
            } else if (fx.style === "Thrust") {
                // Melee jab — sharp forward spear of motion
                const length = 12 + rangePx * Math.min(1, t * 2.4);
                ctx.strokeStyle = `rgba(${rgb}, ${(0.5 * fade).toFixed(2)})`;
                ctx.lineWidth = 7 * fade + 2;
                ctx.lineCap = "round";
                ctx.beginPath();
                ctx.moveTo(10, 0);
                ctx.lineTo(length, 0);
                ctx.stroke();
                ctx.strokeStyle = `rgba(255, 255, 255, ${(0.9 * fade).toFixed(2)})`;
                ctx.lineWidth = 2.4;
                ctx.beginPath();
                ctx.moveTo(12, 0);
                ctx.lineTo(length, 0);
                ctx.stroke();
                ctx.fillStyle = `rgba(255, 255, 255, ${(0.85 * fade).toFixed(2)})`;
                ctx.beginPath();
                ctx.arc(length, 0, 3.5 * fade + 1.5, 0, Math.PI * 2);
                ctx.fill();
            } else if (fx.style === "Smash") {
                // Blunt overhead impact — expanding shock disc near the strike point
                const dist = 10 + rangePx * Math.min(1, 0.55 + t * 0.7);
                const shockR = 8 + t * 22;
                ctx.strokeStyle = `rgba(${rgb}, ${(0.55 * fade).toFixed(2)})`;
                ctx.lineWidth = 5 * fade + 2;
                ctx.beginPath();
                ctx.arc(dist, 0, shockR, 0, Math.PI * 2);
                ctx.stroke();
                ctx.fillStyle = `rgba(${rgb}, ${(0.22 * fade).toFixed(2)})`;
                ctx.beginPath();
                ctx.arc(dist, 0, shockR * 0.7, 0, Math.PI * 2);
                ctx.fill();
            } else if (fx.style === "Blast") {
                // High-pressure surging projectile orb + expanding shockwave ring
                const dist = 18 + rangePx * t;
                const headRadius = 14 + t * 14;

                const tailGrad = ctx.createLinearGradient(16, 0, dist, 0);
                tailGrad.addColorStop(0, `rgba(${rgb}, 0)`);
                tailGrad.addColorStop(1, `rgba(${rgb}, ${(0.75 * fade).toFixed(2)})`);
                ctx.strokeStyle = tailGrad;
                ctx.lineWidth = 12 * fade + 2;
                ctx.lineCap = "round";
                ctx.beginPath();
                ctx.moveTo(Math.max(16, dist - 90), 0);
                ctx.lineTo(dist, 0);
                ctx.stroke();

                const orbGrad = ctx.createRadialGradient(dist, 0, 2, dist, 0, headRadius);
                orbGrad.addColorStop(0, `rgba(255, 255, 255, ${(0.95 * fade).toFixed(2)})`);
                orbGrad.addColorStop(0.5, `rgba(${rgb}, ${(0.8 * fade).toFixed(2)})`);
                orbGrad.addColorStop(1, `rgba(${rgb}, 0)`);
                ctx.fillStyle = orbGrad;
                ctx.beginPath();
                ctx.arc(dist, 0, headRadius, 0, Math.PI * 2);
                ctx.fill();

                ctx.strokeStyle = `rgba(${rgb}, ${(0.6 * fade).toFixed(2)})`;
                ctx.lineWidth = 2;
                ctx.beginPath();
                ctx.arc(dist, 0, headRadius * 1.25, 0, Math.PI * 2);
                ctx.stroke();
            } else {
                // Focused Beam (Pure, Life, etc.)
                const length = rangePx * Math.min(1, t * 3.0);

                ctx.strokeStyle = `rgba(${rgb}, ${(0.4 * fade).toFixed(2)})`;
                ctx.lineWidth = 18 * fade + 4;
                ctx.lineCap = "round";
                ctx.beginPath();
                ctx.moveTo(16, 0);
                ctx.lineTo(length, 0);
                ctx.stroke();

                ctx.strokeStyle = `rgba(255, 255, 255, ${(0.95 * fade).toFixed(2)})`;
                ctx.lineWidth = 5 * fade + 1.5;
                ctx.beginPath();
                ctx.moveTo(16, 0);
                ctx.lineTo(length, 0);
                ctx.stroke();

                ctx.fillStyle = `rgba(${rgb}, ${(0.7 * fade).toFixed(2)})`;
                ctx.beginPath();
                ctx.arc(16, 0, 9 * fade + 3, 0, Math.PI * 2);
                ctx.fill();
            }

            ctx.restore();
        }

        ctx.restore();
    }

    private drawCornerWatermark(ctx: CanvasRenderingContext2D, width: number, height: number): void {
        ctx.save();
        ctx.fillStyle = "rgba(139, 155, 176, 0.45)";
        ctx.font = '500 11px "Segoe UI", system-ui, sans-serif';
        ctx.textAlign = "right";
        ctx.textBaseline = "bottom";
        ctx.fillText(
            `Authoritative Tick #${this.latestServerTick.toLocaleString()}`,
            width - 14,
            height - 12
        );
        ctx.restore();
    }

    private renderStaticHud(name: string, zoneId: string, stage: string): void {
        this.lastRenderedStage = stage;
        this.hud.characterName.textContent = name;
        this.hud.zoneLabel.textContent = zoneId;

        const currentIndex = Math.max(
            0,
            VISIBLE_STAGES.findIndex((s) => s.toLowerCase() === stage.toLowerCase())
        );

        this.hud.stagePips.innerHTML = VISIBLE_STAGES.map((stageName, idx) => {
            const stateClass =
                idx < currentIndex ? "pip reached" : idx === currentIndex ? "pip active" : "pip";
            return `<span class="${stateClass}" title="${stageName}">${stageName}</span>`;
        }).join("");
    }

    private updateDynamicHud(): void {
        const localPlayer = this.getLocalPlayer();
        if (localPlayer) {
            const hpPct = localPlayer.maxHealth > 0
                ? Math.min(100, Math.max(0, (localPlayer.health / localPlayer.maxHealth) * 100))
                : 100;
            this.hud.healthText.textContent = `${Math.round(localPlayer.health)} / ${Math.round(localPlayer.maxHealth)}`;
            this.hud.healthFill.style.width = `${hpPct.toFixed(1)}%`;
            this.hud.healthFill.classList.toggle("low-hp", hpPct <= 35);

            this.hud.coordsLabel.textContent =
                `(${localPlayer.targetX.toFixed(2)}, ${localPlayer.targetY.toFixed(2)}, Z:${localPlayer.targetZ.toFixed(2)})`;
            const zSign = localPlayer.targetZ > 0.01 ? "+" : "";
            this.hud.elevationBadge.textContent = `Z: ${zSign}${localPlayer.targetZ.toFixed(1)}`;
            this.hud.elevationBadge.className = localPlayer.targetZ > 0.35
                ? "badge badge-ok"
                : localPlayer.targetZ < -0.35
                    ? "badge badge-warn"
                    : "badge badge-muted";
            this.hud.chunkLabel.textContent = `(${localPlayer.chunkX}, ${localPlayer.chunkY})`;
            this.hud.nearbyLabel.textContent = this.entities.size.toString();
        }

        const core = this.selfCore;
        if (!core) {
            return;
        }

        const maxHunger = Math.max(1, core.maxHunger ?? 100);
        const hunger = Math.max(0, core.hunger ?? maxHunger);
        const hungerPct = Math.min(100, (hunger / maxHunger) * 100);
        this.hud.hungerText.textContent = `${Math.round(hunger)} / ${Math.round(maxHunger)}`;
        this.hud.hungerFill.style.width = `${hungerPct.toFixed(1)}%`;
        this.hud.hungerFill.classList.toggle("low-need", hungerPct <= 18);

        const maxThirst = Math.max(1, core.maxThirst ?? 100);
        const thirst = Math.max(0, core.thirst ?? maxThirst);
        const thirstPct = Math.min(100, (thirst / maxThirst) * 100);
        this.hud.thirstText.textContent = `${Math.round(thirst)} / ${Math.round(maxThirst)}`;
        this.hud.thirstFill.style.width = `${thirstPct.toFixed(1)}%`;
        this.hud.thirstFill.classList.toggle("low-need", thirstPct <= 18);

        const aspectLabel = core.aspectSummary || core.coreAspect;
        this.hud.coreAspectBadge.textContent = core.aspectPotency < 99
            ? `Core: ${aspectLabel} (${Math.round(core.aspectPotency)}% potency)`
            : `Core: ${aspectLabel}`;
        this.applyCopperSightButtonState();

        // Multi-Core Switcher Pills
        this.syncCoreSwitcher(core);

        // Read-only indicator of the last-used cycling technique (configured inside the Character Window)
        const techId = core.activeCyclingTechnique || "Balanced";
        const techLabel = CYCLING_LABELS[techId] ?? techId;
        const filterTag = techId === "RefiningFilter" && core.targetPurifyAspect
            ? ` [${core.targetPurifyAspect}]`
            : "";
        this.hud.cyclingDesc.textContent = `Last Cycle: ${techLabel}${filterTag} • Regen ${core.madraRegenRate.toFixed(2)}/s`;

        // Path Goal readout
        this.hud.goalText.textContent = core.targetAspectRatioSummary
            ? `Path Goal: ${core.targetAspectRatioSummary}`
            : "Path Goal: None (Freeform)";
        this.hud.toggleGoalButton.textContent = core.targetAspectRatioSummary ? "Edit Goal" : "Set Goal";

        // Bar 1: Core Madra Fullness (supports Negative Deficit down to -25% and Overcharge up to 125%)
        const isDeficit = core.madraCurrent < -0.05;
        const isOvercharged = core.madraCurrent > core.madraMax + 0.05;
        let madraPct = 0;

        if (isDeficit) {
            const floorAbs = Math.max(1, Math.abs(core.negativeMadraFloor));
            madraPct = Math.min(100, (Math.abs(core.madraCurrent) / floorAbs) * 100);
            this.hud.madraText.textContent =
                `${core.madraCurrent.toFixed(0)} / ${core.madraMax.toFixed(0)} (DEFICIT!)`;
        } else {
            madraPct = core.overfillMax > 0
                ? Math.min(100, (core.madraCurrent / core.overfillMax) * 100)
                : 0;
            this.hud.madraText.textContent = isOvercharged
                ? `${core.madraCurrent.toFixed(0)} / ${core.madraMax.toFixed(0)} (Overcharged)`
                : `${core.madraCurrent.toFixed(0)} / ${core.madraMax.toFixed(0)}`;
        }

        this.hud.madraFill.style.width = `${madraPct.toFixed(1)}%`;
        this.hud.madraFill.classList.toggle("overfilled", isOvercharged);
        this.hud.madraFill.classList.toggle("deficit", isDeficit);

        // Position per-character Swing Threshold and 100% Overcharge ticks dynamically on the Madra bar
        this.hud.madraSwingMark.classList.toggle("hidden", isDeficit);
        this.hud.madraOverfillMark.classList.toggle("hidden", isDeficit);
        if (!isDeficit && core.overfillMax > 0) {
            const baseMarkPct = Math.min(100, (core.madraMax / core.overfillMax) * 100);
            const swingMarkPct = Math.min(100, ((core.madraMax * core.coreSwingThreshold) / core.overfillMax) * 100);
            this.hud.madraOverfillMark.style.left = `${baseMarkPct.toFixed(1)}%`;
            this.hud.madraSwingMark.style.left = `${swingMarkPct.toFixed(1)}%`;
        }

        // Bar 2: Core Density (rendered as 0 -> 100% within current stage's continuous density bracket)
        const densityPct = Math.min(100, Math.max(0, core.coreDensityStagePercent));
        this.hud.densityText.textContent = `${densityPct.toFixed(0)}%`;
        this.hud.densityText.title = `Continuous Core Density: ${core.coreDensity.toFixed(1)} (${core.coreDensityTier.toFixed(2)}x tier)`;
        this.hud.densityFill.style.width = `${densityPct.toFixed(1)}%`;

        // Bar 3: Madra Channel Strain (0 -> 100%)
        const strainPct = Math.min(100, Math.max(0, core.channelStrain));
        this.hud.heatText.textContent = core.isBurned ? "CHANNEL BURN!" : `${strainPct.toFixed(0)}%`;
        this.hud.heatFill.style.width = `${strainPct.toFixed(1)}%`;
        this.hud.heatFill.classList.toggle("burned", core.isBurned || strainPct >= 80);

        // Optional Bar 4: Core Affinity Shift Progress (only shown while attuning to a new aspect)
        const isAttuning = Boolean(core.attunementAspect) && core.attunementProgress > 0.2;
        this.hud.attunementRow.classList.toggle("hidden", !isAttuning);
        if (isAttuning) {
            const targetLabel = core.perceivedAmbientAspect ? core.attunementAspect! : "New Aspect";
            this.hud.attunementLabel.textContent = `Attuning: ${core.coreAspect} → ${targetLabel}`;
            this.hud.attunementText.textContent = `${core.attunementProgress.toFixed(0)}%`;
            this.hud.attunementFill.style.width = `${Math.min(100, core.attunementProgress).toFixed(1)}%`;
        }

        // Resonance & Copper Sight feedback
        const statusLabel =
            core.auraResonanceStatus === "Opposed"
                ? "Opposed (Rejected!)"
                : core.auraResonanceStatus === "Attuning"
                    ? "Attuning (Blending Core)"
                    : core.auraResonanceStatus === "Internal"
                        ? "Internal Cycling (Pure Core)"
                        : core.auraResonanceStatus === "Filtering"
                            ? "Filtering (Purifying)"
                            : core.auraResonanceStatus === "Depleted"
                                ? "Dry Ground (Internal Growth Only)"
                                : core.auraResonanceStatus;

        if (this.copperSightEnabled && core.perceivedAmbientDensity !== null && core.perceivedAmbientAmount !== null) {
            if (core.perceivedAmbientAspect && core.perceivedAmbientAmount >= 1) {
                const ambientLabel = core.perceivedAmbientSecondaryAspect
                    ? `${core.perceivedAmbientAspect} + ${core.perceivedAmbientSecondaryAspect}`
                    : core.perceivedAmbientAspect;
                this.hud.resonanceText.textContent =
                    `Copper Sight: ${ambientLabel} (${core.perceivedAmbientDensity.toFixed(1)}x • Amt ${Math.round(core.perceivedAmbientAmount)}) — ${statusLabel}`;
            } else {
                this.hud.resonanceText.textContent = `Copper Sight: Depleted Area (Amt 0)`;
            }
        } else if (this.auraCells !== null) {
            this.hud.resonanceText.textContent = `Aura Resonance: ${statusLabel} (Press V for Sight)`;
        } else {
            this.hud.resonanceText.textContent = `Aura Resonance: ${statusLabel}`;
        }

        this.hud.resonanceText.className =
            core.auraResonanceStatus === "Harmonious" ||
            core.auraResonanceStatus === "Filtering" ||
            core.auraResonanceStatus === "Internal"
                ? "hud-resonance resonance-good"
                : core.auraResonanceStatus === "Opposed"
                    ? "hud-resonance resonance-bad"
                    : core.auraResonanceStatus === "Attuning"
                        ? "hud-resonance resonance-attune"
                        : "hud-resonance";

        // Core Swing diminishing-returns telemetry (server sends 0..100%)
        const overEffPct = Math.round(core.overchargeGrowthEfficiency);
        const underEffPct = Math.round(core.underchargeGrowthEfficiency);
        const swingPct = Math.round(core.coreSwingThreshold * 100);
        this.hud.swingText.textContent =
            `Core Stretch: Over ${overEffPct}% • Deficit ${underEffPct}% (Swing @ ${swingPct}%)`;

        // Sync Bound Techniques hotbar (scoped to active core!) & Active Enforcer Banner
        this.syncAbilityHotbar(core);
        if (core.activeEnforcer) {
            const enf = core.activeEnforcer;
            this.hud.enforcerBanner.textContent =
                `${enf.name} (${enf.target}) • ${enf.remainingSeconds.toFixed(1)}s`;
            this.hud.enforcerBanner.classList.remove("hidden");
        } else {
            this.hud.enforcerBanner.classList.add("hidden");
        }

        this.syncActionTimerFromCore(core);
        this.renderActionTimer();
        this.enqueueCelebrations(core.celebrations);

        // Action buttons & Breakthrough state
        this.hud.breakthroughButton.classList.toggle("hidden", !core.canBreakthrough);
        this.hud.cycleButton.disabled = core.isBurned;
        this.hud.focusButton.disabled = !core.canFocus;
        this.hud.focusButton.title = core.canFocus
            ? "Focus stored Madra into Core Density (F)"
            : core.isBurned
                ? "Channels burned"
                : "Requires positive Madra to Focus";
        if (!core.canFocus && this.lastSentCoreAction === "Focus") {
            this.activeTouchAction = "None";
            this.emitCombinedCoreAction();
        }
    }

    private syncCoreSwitcher(core: PlayerCoreSnapshot): void {
        const cores = core.cores ?? [];
        const idsKey = cores.map((c) => c.coreId).join(",");

        if (idsKey !== this.lastCoreIdsKey) {
            this.lastCoreIdsKey = idsKey;
            this.hud.coreSwitcher.innerHTML = "";
            for (const c of cores) {
                const btn = document.createElement("button");
                btn.type = "button";
                btn.className = "core-pill";
                btn.dataset.coreId = c.coreId;
                btn.addEventListener("click", () => this.onSelectCore(c.coreId));
                this.hud.coreSwitcher.appendChild(btn);
            }
        }

        for (const c of cores) {
            const btn = this.hud.coreSwitcher.querySelector<HTMLButtonElement>(
                `button[data-core-id="${c.coreId}"]`
            );
            if (!btn) continue;
            btn.classList.toggle("active", c.isActive);
            btn.textContent = `${c.coreIndex + 1}: ${c.dominantAspect} ${c.madraCurrent.toFixed(0)}/${c.madraMax.toFixed(0)}`;
            btn.title = `${c.name} (${c.aspectSummary}) • Regen ${c.madraRegenRate.toFixed(2)}/s • Rapid-switch strain up to +${core.coreSwitchStrainCost.toFixed(0)}%`;
        }
    }

    private syncAbilityHotbar(core: PlayerCoreSnapshot): void {
        const techniques = core.techniques ?? [];
        const itemActions = core.equippedActions ?? [];
        const key = `${core.activeCoreId}|`
            + techniques.map((t) => `${t.id}:${t.name}:${t.techniqueType}`).join("|")
            + "#"
            + itemActions.map((a) => `${a.itemId}:${a.actionId}`).join("|");
        if (key === this.lastTechBarKey) {
            return;
        }
        this.lastTechBarKey = key;

        const entries: HotbarEntry[] = [
            ...techniques.map((technique): HotbarEntry => ({ type: "technique", technique })),
            ...itemActions.map((action): HotbarEntry => ({ type: "item", action }))
        ].slice(0, HOTBAR_SLOT_COUNT);
        this.hotbarEntries = entries;

        this.hud.techniqueHotbar.innerHTML = "";
        this.hud.techniqueHotbar.classList.toggle("hidden", entries.length === 0);

        entries.forEach((entry, idx) => {
            const btn = document.createElement("button");
            btn.type = "button";
            const label = document.createElement("span");
            const slotKey = document.createElement("small");
            slotKey.textContent = String(idx + 1);

            if (entry.type === "technique") {
                const tech = entry.technique;
                btn.className = "tech-hotbar-btn";
                btn.title = `${tech.name} (${tech.aspect} ${tech.techniqueType}) • Cost ${tech.madraCost.toFixed(0)} Madra`;
                label.textContent = tech.name;
            } else {
                const action = entry.action;
                btn.className = "tech-hotbar-btn tech-hotbar-btn-item";
                btn.title = `${action.itemName}: ${action.label} (${action.kind}${action.aspect ? ` • ${action.aspect}` : ""}) • Range ${action.range.toFixed(1)}`;
                label.textContent = `${action.iconGlyph} ${action.label}`;
            }

            btn.append(label, slotKey);
            btn.addEventListener("click", () => this.triggerHotbarEntry(entry));
            this.hud.techniqueHotbar.appendChild(btn);
        });
    }

    private triggerHotbarEntry(entry: HotbarEntry): void {
        if (entry.type === "technique") {
            this.triggerBoundTechnique(entry.technique.id);
            return;
        }

        if (entry.action.kind === "Build") {
            this.togglePlayerBuildMode();
            return;
        }

        if (!this.onUseEquippedAction) {
            return;
        }
        void this.onUseEquippedAction(entry.action).then((res) => {
            this.showCastToast(res.message, !res.success);
            if (res.success && this.isTimedLaborMessage(res.message, entry.action.kind)) {
                this.beginActionTimerFromMessage(res.message, this.laborFallbackLabel(entry.action.kind));
            }
        });
    }

    private isTimedLaborMessage(message: string, kind?: string): boolean {
        if (/\(([0-9]+(?:\.[0-9]+)?)s\)/i.test(message)) {
            return true;
        }
        const k = (kind ?? "").toLowerCase();
        return k === "repair" || k === "dig" || k === "flatten" || k === "raise" || k === "build" ||
            k === "mine" || k === "till" || k === "harvest" || k === "butcher";
    }

    private laborFallbackLabel(kind?: string): string {
        switch ((kind ?? "").toLowerCase()) {
            case "repair":
                return "Repairing…";
            case "dig":
                return "Digging…";
            case "flatten":
                return "Flattening…";
            case "raise":
                return "Raising…";
            case "build":
                return "Building…";
            case "mine":
                return "Mining…";
            case "till":
                return "Tilling…";
            case "harvest":
                return "Harvesting…";
            case "butcher":
                return "Butchering…";
            default:
                return "Working…";
        }
    }

    private syncActionTimerFromCore(core: PlayerCoreSnapshot): void {
        const remaining = core.repairCastRemaining ?? 0;
        const total = core.repairCastTotal ?? 0;
        if (remaining > 0.02 && total > 0.02) {
            const raw = (core.repairCastLabel ?? "Working").trim();
            const label = /…|\.\.\.$/.test(raw) ? raw : `${raw}…`;
            const endsAtMs = performance.now() + remaining * 1000;
            // Prefer a longer server remaining so we don't shrink the bar on late snapshots.
            if (!this.activeActionTimer || this.activeActionTimer.endsAtMs < endsAtMs - 80) {
                this.activeActionTimer = { label, totalSeconds: total, endsAtMs };
            } else {
                this.activeActionTimer.label = label;
                this.activeActionTimer.totalSeconds = total;
            }
        } else if (this.activeActionTimer && (core.repairCastRemaining ?? 0) <= 0.02) {
            this.activeActionTimer = null;
        }
    }

    /** Public so Inventory / other UI can kick the cast bar when a timed action starts. */
    public beginActionTimerFromMessage(message: string, fallbackLabel = "Working…"): void {
        const timed = /^(.*?)\s*(?:…|\.\.\.)\s*\(([0-9]+(?:\.[0-9]+)?)s\)\s*$/i.exec(message.trim())
            ?? /\(([0-9]+(?:\.[0-9]+)?)s\)/.exec(message);
        let label = fallbackLabel;
        let seconds = 2.2;
        if (timed && timed.length >= 3 && timed[2]) {
            label = `${timed[1].trim()}…`;
            seconds = Number(timed[2]);
        } else if (timed && timed[1]) {
            seconds = Number(timed[1]);
            label = message.replace(/\s*\([^)]*\)\s*$/, "").trim() || fallbackLabel;
            if (!/…|\.\.\.$/.test(label)) {
                label = `${label}…`;
            }
        } else {
            label = message.replace(/\s*\([^)]*\)\s*$/, "").trim() || fallbackLabel;
            if (!/…|\.\.\.$/.test(label)) {
                label = `${label}…`;
            }
        }
        if (!Number.isFinite(seconds) || seconds <= 0) {
            seconds = 2.2;
        }
        this.activeActionTimer = {
            label,
            totalSeconds: seconds,
            endsAtMs: performance.now() + seconds * 1000
        };
        this.renderActionTimer();
    }

    private enqueueCelebrations(notices: CelebrationNotice[] | null | undefined): void {
        if (!notices || notices.length === 0) {
            return;
        }
        for (const notice of notices) {
            if (!notice?.title && !notice?.message) {
                continue;
            }
            this.celebrationQueue.push(notice);
        }
        // Snapshots keep the same SelfCore reference between HUD refreshes — clear so we only toast once.
        if (this.selfCore) {
            this.selfCore.celebrations = null;
        }
        this.pumpCelebrationQueue();
    }

    private pumpCelebrationQueue(): void {
        if (this.celebrationToastTimer !== null || this.celebrationQueue.length === 0) {
            return;
        }
        const next = this.celebrationQueue.shift()!;
        this.showCelebrationToast(next);
    }

    private showCelebrationToast(notice: CelebrationNotice): void {
        const title = (notice.title || "").trim();
        const message = (notice.message || "").trim();
        const kind = (notice.kind || "").toLowerCase();
        const toast = this.hud.castToast;
        toast.textContent = title && message && title !== message ? `${title} — ${message}` : (title || message);
        toast.classList.remove("error", "hidden");
        toast.classList.add("celebrate");
        toast.classList.toggle("celebrate-level", kind.includes("skill"));
        toast.classList.toggle("celebrate-mastery", kind.includes("mastery"));
        toast.classList.toggle("celebrate-breakthrough", kind.includes("breakthrough"));
        toast.classList.toggle("celebrate-loot", kind.includes("loot"));
        if (this.celebrationToastTimer !== null) {
            window.clearTimeout(this.celebrationToastTimer);
        }
        if (this.castToastTimer !== null) {
            window.clearTimeout(this.castToastTimer);
            this.castToastTimer = null;
        }
        // Loot pickups are shorter so harvest spam stays readable.
        const holdMs = kind.includes("loot") ? 2600 : 4200;
        this.celebrationToastTimer = window.setTimeout(() => {
            toast.classList.add("hidden");
            toast.classList.remove(
                "celebrate",
                "celebrate-level",
                "celebrate-mastery",
                "celebrate-breakthrough",
                "celebrate-loot");
            this.celebrationToastTimer = null;
            this.pumpCelebrationQueue();
        }, holdMs);
    }

    private renderActionTimer(): void {
        const timerEl = this.hud.actionTimer;
        const fillEl = this.hud.actionTimerFill;
        if (!timerEl || !fillEl) {
            return;
        }

        const timer = this.activeActionTimer;
        if (!timer) {
            timerEl.classList.add("hidden");
            fillEl.style.width = "0%";
            return;
        }

        const remainingMs = timer.endsAtMs - performance.now();
        if (remainingMs <= 0) {
            this.activeActionTimer = null;
            timerEl.classList.add("hidden");
            fillEl.style.width = "100%";
            return;
        }

        const remaining = remainingMs / 1000;
        const progress = Math.min(1, Math.max(0, 1 - remaining / timer.totalSeconds));
        const labelEl = timerEl.querySelector(".action-timer-label");
        const etaEl = timerEl.querySelector(".action-timer-eta");
        if (labelEl) {
            labelEl.textContent = timer.label;
        }
        if (etaEl) {
            etaEl.textContent = `${remaining.toFixed(1)}s`;
        }
        fillEl.style.width = `${(progress * 100).toFixed(1)}%`;
        timerEl.classList.remove("hidden");
    }

    private drawWorldActionTimer(ctx: CanvasRenderingContext2D, width: number, height: number): void {
        const timer = this.activeActionTimer;
        if (!timer) {
            return;
        }

        const remainingMs = timer.endsAtMs - performance.now();
        if (remainingMs <= 0) {
            return;
        }

        const remaining = remainingMs / 1000;
        const progress = Math.min(1, Math.max(0, 1 - remaining / timer.totalSeconds));

        let sx = width * 0.5;
        let sy = height * 0.42;
        for (const entity of this.entities.values()) {
            if (entity.isLocal) {
                sx = this.worldToScreenX(entity.renderX, width);
                sy = this.worldToScreenY(entity.renderY, height, entity.renderZ) - 42;
                break;
            }
        }

        const barW = Math.min(160, Math.max(120, width * 0.42));
        const barH = 12;
        const x = sx - barW * 0.5;
        const y = Math.max(8, sy);

        ctx.save();
        ctx.fillStyle = "rgba(0, 0, 0, 0.7)";
        ctx.fillRect(x - 4, y - 16, barW + 8, barH + 22);
        ctx.fillStyle = "#fde68a";
        ctx.font = "bold 11px Segoe UI, sans-serif";
        ctx.textAlign = "center";
        ctx.textBaseline = "bottom";
        ctx.fillText(`${timer.label} ${remaining.toFixed(1)}s`, sx, y - 2);

        ctx.fillStyle = "rgba(255, 255, 255, 0.18)";
        ctx.fillRect(x, y, barW, barH);
        ctx.fillStyle = "#fbbf24";
        ctx.fillRect(x, y, barW * progress, barH);
        ctx.strokeStyle = "#fbbf24";
        ctx.lineWidth = 1.5;
        ctx.strokeRect(x, y, barW, barH);
        ctx.restore();
    }

    private triggerBoundTechnique(techniqueId: string): void {
        void this.onCastTechnique(techniqueId).then((res) => {
            this.showCastToast(res.message, !res.success);
        });
    }

    public showToast(message: string, isError = false): void {
        this.showCastToast(message, isError);
    }

    private showCastToast(message: string, isError: boolean): void {
        // Don't clobber an active celebration toast with a routine cast message.
        if (this.celebrationToastTimer !== null && !isError) {
            return;
        }
        this.hud.castToast.textContent = message;
        this.hud.castToast.classList.toggle("error", isError);
        this.hud.castToast.classList.remove("hidden", "celebrate", "celebrate-level", "celebrate-mastery", "celebrate-breakthrough");
        if (this.castToastTimer !== null) {
            window.clearTimeout(this.castToastTimer);
        }
        this.castToastTimer = window.setTimeout(() => {
            this.hud.castToast.classList.add("hidden");
            this.castToastTimer = null;
        }, 3200);
    }

    private drawWorldContainer(
        ctx: CanvasRenderingContext2D,
        w: number,
        h: number,
        wc: WorldContainerSnapshot,
        localPlayer: WorldEntityView | null
    ): void {
        const sx = this.worldToScreenX(wc.x, w);
        const sy = this.worldToScreenY(wc.y, h, wc.z ?? 0);
        if (sx < -64 || sx > w + 64 || sy < -64 || sy > h + 64) {
            return;
        }

        const inReach = localPlayer !== null &&
            Math.hypot(wc.x - localPlayer.renderX, wc.y - localPlayer.renderY) <= 3.5 &&
            Math.abs((wc.z ?? 0) - localPlayer.renderZ) <= 1.25;

        // Ground shadow
        ctx.fillStyle = "rgba(0, 0, 0, 0.38)";
        ctx.beginPath();
        ctx.ellipse(sx, sy + 9, 17, 7, 0, 0, Math.PI * 2);
        ctx.fill();

        // Subtle reach highlight ring when standing close enough to open
        if (inReach) {
            ctx.strokeStyle = wc.isFollowing ? "rgba(56, 189, 248, 0.72)" : "rgba(74, 222, 128, 0.58)";
            ctx.lineWidth = 1.6;
            ctx.beginPath();
            ctx.ellipse(sx, sy + 7, 21, 10, 0, 0, Math.PI * 2);
            ctx.stroke();
        }

        if (wc.containerType === "WorldChest") {
            // Wooden banded storage chest with brass clasp
            ctx.fillStyle = "#7c4a21";
            ctx.strokeStyle = "#3b210e";
            ctx.lineWidth = 1.6;
            ctx.fillRect(sx - 13, sy - 9, 26, 17);
            ctx.strokeRect(sx - 13, sy - 9, 26, 17);
            ctx.fillStyle = "#9a5d2a";
            ctx.fillRect(sx - 13, sy - 11, 26, 6);
            ctx.strokeRect(sx - 13, sy - 11, 26, 6);
            // Iron straps & gold lock
            ctx.fillStyle = "#cbd5e1";
            ctx.fillRect(sx - 9, sy - 11, 2.5, 19);
            ctx.fillRect(sx + 6.5, sy - 11, 2.5, 19);
            ctx.fillStyle = "#facc15";
            ctx.fillRect(sx - 2.5, sy - 6, 5, 5);
        } else if (wc.containerType === "Cart") {
            // Wooden hand cart with spoked wheels & cargo bed
            ctx.fillStyle = "#6b3e1b";
            ctx.strokeStyle = "#2f1a0a";
            ctx.lineWidth = 1.6;
            ctx.fillRect(sx - 16, sy - 10, 30, 15);
            ctx.strokeRect(sx - 16, sy - 10, 30, 15);
            // Cart slats
            ctx.strokeStyle = "#9a5d2a";
            ctx.beginPath();
            ctx.moveTo(sx - 14, sy - 5);
            ctx.lineTo(sx + 12, sy - 5);
            ctx.moveTo(sx + 14, sy - 3);
            ctx.lineTo(sx + 21, sy - 7);
            ctx.stroke();
            // Two wheels
            ctx.fillStyle = "#1e293b";
            ctx.strokeStyle = "#b45309";
            ctx.lineWidth = 2;
            ctx.beginPath();
            ctx.arc(sx - 9, sy + 7, 5, 0, Math.PI * 2);
            ctx.arc(sx + 7, sy + 7, 5, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
        } else if (wc.containerType === "GroundItem") {
            const defId = wc.itemDefinitionId ?? "";
            if (defId === "ancient-sword-rack") {
                // Wooden weapon rack bristling with sharp upright steel blades!
                ctx.fillStyle = "#5c3416";
                ctx.strokeStyle = "#2b1608";
                ctx.lineWidth = 1.4;
                ctx.fillRect(sx - 14, sy + 2, 28, 5);
                ctx.fillRect(sx - 12, sy - 7, 24, 3);
                ctx.fillRect(sx - 13, sy - 11, 3, 18);
                ctx.fillRect(sx + 10, sy - 11, 3, 18);
                // 4 gleaming steel blades standing upright in the rack
                for (const ox of [-7, -2.5, 2.5, 7]) {
                    ctx.fillStyle = "#e2e8f0";
                    ctx.fillRect(sx + ox - 1, sy - 18, 2.2, 20);
                    ctx.fillStyle = "#94a3b8";
                    ctx.fillRect(sx + ox - 3, sy - 2, 6.2, 2);
                }
            } else if (defId === "blackflame-brazier") {
                // Heavy iron fire-bowl with live flickering embers & flame!
                const flicker = Math.sin(this.animTime * 9 + sx) * 2.5;
                ctx.fillStyle = "rgba(239, 68, 68, 0.25)";
                ctx.beginPath();
                ctx.arc(sx, sy - 6, 17 + flicker * 0.5, 0, Math.PI * 2);
                ctx.fill();
                // Iron tripod + cauldron
                ctx.fillStyle = "#1e293b";
                ctx.strokeStyle = "#0f172a";
                ctx.lineWidth = 1.6;
                ctx.beginPath();
                ctx.ellipse(sx, sy - 1, 13, 8, 0, 0, Math.PI * 2);
                ctx.fill();
                ctx.stroke();
                // Flickering flame core
                ctx.fillStyle = "#f97316";
                ctx.beginPath();
                ctx.moveTo(sx - 8, sy - 3);
                ctx.quadraticCurveTo(sx - 4, sy - 16 - flicker, sx, sy - 19 - flicker);
                ctx.quadraticCurveTo(sx + 5, sy - 15 - flicker, sx + 8, sy - 3);
                ctx.closePath();
                ctx.fill();
                ctx.fillStyle = "#fde047";
                ctx.beginPath();
                ctx.arc(sx, sy - 6, 4.2, 0, Math.PI * 2);
                ctx.fill();
            } else if (defId === "hewn-quarry-stone") {
                // Dressed limestone block
                ctx.fillStyle = "#b8a68e";
                ctx.strokeStyle = "#4b4237";
                ctx.lineWidth = 1.5;
                ctx.fillRect(sx - 12, sy - 9, 24, 16);
                ctx.strokeRect(sx - 12, sy - 9, 24, 16);
                ctx.fillStyle = "#d6c7b2";
                ctx.fillRect(sx - 12, sy - 11, 24, 6);
                ctx.strokeRect(sx - 12, sy - 11, 24, 6);
            } else if (defId === "timber-beam") {
                // Heavy ironwood timber beam
                ctx.fillStyle = "#854d0e";
                ctx.strokeStyle = "#422006";
                ctx.lineWidth = 1.5;
                ctx.fillRect(sx - 16, sy - 4, 32, 9);
                ctx.strokeRect(sx - 16, sy - 4, 32, 9);
                ctx.fillStyle = "#a16207";
                ctx.beginPath();
                ctx.ellipse(sx + 16, sy + 0.5, 3, 4.5, 0, 0, Math.PI * 2);
                ctx.fill();
                ctx.stroke();
            } else {
                // Crisp glowing ground item parcel/token with item glyph & aspect color
                const color = wc.colorHex || "#94a3b8";
                ctx.fillStyle = "rgba(15, 23, 42, 0.9)";
                ctx.strokeStyle = color;
                ctx.lineWidth = 1.8;
                ctx.beginPath();
                ctx.arc(sx, sy - 2, 11, 0, Math.PI * 2);
                ctx.fill();
                ctx.stroke();
                ctx.fillStyle = color;
                ctx.font = "700 13px system-ui, -apple-system, sans-serif";
                ctx.textAlign = "center";
                ctx.textBaseline = "middle";
                ctx.fillText(wc.iconGlyph || "◆", sx, sy - 1.5);
                ctx.textBaseline = "alphabetic";
            }
        } else if (wc.containerType === "Workbench") {
            // Carpenter's bench: plank top, legs, and upright tools.
            ctx.fillStyle = "#7c4a21";
            ctx.strokeStyle = "#3b210e";
            ctx.lineWidth = 1.6;
            ctx.fillRect(sx - 16, sy - 6, 32, 10);
            ctx.strokeRect(sx - 16, sy - 6, 32, 10);
            ctx.fillStyle = "#9a5d2a";
            ctx.fillRect(sx - 16, sy - 8, 32, 4);
            ctx.strokeRect(sx - 16, sy - 8, 32, 4);
            // Legs
            ctx.fillStyle = "#5c3416";
            ctx.fillRect(sx - 14, sy + 3, 3, 7);
            ctx.fillRect(sx + 11, sy + 3, 3, 7);
            // Saw + mallet on top
            ctx.strokeStyle = "#cbd5e1";
            ctx.lineWidth = 1.8;
            ctx.beginPath();
            ctx.moveTo(sx - 10, sy - 10);
            ctx.lineTo(sx - 2, sy - 16);
            ctx.stroke();
            ctx.fillStyle = "#b45309";
            ctx.fillRect(sx + 4, sy - 18, 3, 12);
            ctx.fillStyle = "#78716c";
            ctx.fillRect(sx + 2, sy - 20, 7, 3);
        } else if (wc.containerType === "Sawmill") {
            // Log cradle + circular blade (spinning highlight).
            const spin = this.animTime * 6;
            ctx.fillStyle = "#6b3e1b";
            ctx.strokeStyle = "#2f1a0a";
            ctx.lineWidth = 1.5;
            ctx.beginPath();
            ctx.ellipse(sx - 4, sy + 2, 14, 6, 0, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
            // Timber log
            ctx.fillStyle = "#a16207";
            ctx.beginPath();
            ctx.ellipse(sx - 6, sy - 2, 12, 5, -0.15, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
            ctx.fillStyle = "#d6c7b2";
            ctx.beginPath();
            ctx.ellipse(sx + 5, sy - 4, 3.5, 4.5, 0, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
            // Circular saw blade
            ctx.save();
            ctx.translate(sx + 10, sy - 8);
            ctx.rotate(spin);
            ctx.fillStyle = "#e2e8f0";
            ctx.strokeStyle = "#64748b";
            ctx.lineWidth = 1.2;
            ctx.beginPath();
            ctx.arc(0, 0, 8, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
            for (let i = 0; i < 8; i++) {
                const a = (i / 8) * Math.PI * 2;
                ctx.beginPath();
                ctx.moveTo(Math.cos(a) * 5, Math.sin(a) * 5);
                ctx.lineTo(Math.cos(a) * 9.5, Math.sin(a) * 9.5);
                ctx.stroke();
            }
            ctx.restore();
        } else if (wc.containerType === "Forge") {
            // Stone hearth + glowing coals + anvil.
            const flicker = Math.sin(this.animTime * 8 + sx) * 1.8;
            ctx.fillStyle = "#57534e";
            ctx.strokeStyle = "#292524";
            ctx.lineWidth = 1.5;
            ctx.fillRect(sx - 15, sy - 4, 22, 12);
            ctx.strokeRect(sx - 15, sy - 4, 22, 12);
            ctx.fillStyle = "#78716c";
            ctx.fillRect(sx - 15, sy - 7, 22, 4);
            // Coals / fire
            ctx.fillStyle = "rgba(249, 115, 22, 0.35)";
            ctx.beginPath();
            ctx.arc(sx - 4, sy - 2, 8 + flicker * 0.3, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#f97316";
            ctx.beginPath();
            ctx.arc(sx - 5, sy - 1, 3.5, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#fde047";
            ctx.beginPath();
            ctx.arc(sx - 4, sy - 2, 1.8, 0, Math.PI * 2);
            ctx.fill();
            // Anvil
            ctx.fillStyle = "#334155";
            ctx.strokeStyle = "#0f172a";
            ctx.fillRect(sx + 6, sy - 2, 12, 6);
            ctx.fillRect(sx + 8, sy + 3, 8, 5);
            ctx.strokeRect(sx + 6, sy - 2, 12, 6);
            ctx.fillStyle = "#94a3b8";
            ctx.fillRect(sx + 5, sy - 5, 14, 4);
            ctx.strokeRect(sx + 5, sy - 5, 14, 4);
        } else {
            // Pack Animal (Pack Mule with saddlebags!)
            ctx.fillStyle = "#8d6e63";
            ctx.strokeStyle = "#3e2723";
            ctx.lineWidth = 1.5;
            ctx.beginPath();
            ctx.ellipse(sx, sy - 2, 13, 8, 0, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
            // Head + ears
            ctx.beginPath();
            ctx.ellipse(sx + 12, sy - 7, 5.5, 4.5, -0.2, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();
            ctx.beginPath();
            ctx.moveTo(sx + 10, sy - 11);
            ctx.lineTo(sx + 9, sy - 16);
            ctx.moveTo(sx + 13, sy - 11);
            ctx.lineTo(sx + 14, sy - 16);
            ctx.stroke();
            // Saddlebags
            ctx.fillStyle = "#b45309";
            ctx.fillRect(sx - 6, sy - 8, 12, 9);
            ctx.strokeRect(sx - 6, sy - 8, 12, 9);
        }

        // Crisp label above container
        ctx.font = "600 10.5px system-ui, -apple-system, sans-serif";
        ctx.textAlign = "center";
        const qtyTag = wc.containerType === "GroundItem" && (wc.quantity ?? 0) > 1 ? ` ×${wc.quantity}` : "";
        const label = wc.isFollowing ? `${wc.name} (Follow)` : `${wc.name}${qtyTag}`;
        const tw = ctx.measureText(label).width;
        ctx.fillStyle = "rgba(11, 17, 23, 0.78)";
        ctx.fillRect(sx - tw * 0.5 - 4, sy - 27, tw + 8, 13);
        ctx.fillStyle = inReach ? "#86efac" : "#e2e8f0";
        ctx.fillText(label, sx, sy - 17);
    }

    private updateFps(now: number): void {
        this.fpsFrames++;
        const elapsed = now - this.fpsWindowStart;
        if (elapsed >= 500) {
            const fps = Math.round((this.fpsFrames * 1000) / elapsed);
            this.hud.fpsLabel.textContent = `${fps} fps`;
            this.fpsFrames = 0;
            this.fpsWindowStart = now;
        }
    }
}
