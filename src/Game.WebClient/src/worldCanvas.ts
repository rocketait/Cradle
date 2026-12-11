import {
    CoreOperationResult,
    ForgedConstructSnapshot,
    PlayerCharacterDto,
    PlayerCoreSnapshot,
    PlayerTechniqueSummarySnapshot,
    RulerZoneSnapshot,
    StrikerEffectSnapshot,
    VitalAuraCell,
    WorldEntityView,
    WorldStateSnapshot,
    WorldTileSnapshot
} from "./models.js";

/**
 * Spatial grid constants matching Game.Core.Spatial.ChunkCoord (16x16 units per chunk).
 */
const PIXELS_PER_UNIT = 48;
const ELEVATION_PX = 24;
const WALL_HEIGHT_PX = 24;
const RAILING_HEIGHT_PX = 14;
const CHUNK_SIZE_UNITS = 16;
const INTERPOLATION_SPEED = 18;
const SNAP_DISTANCE_SQ = 64;
const INPUT_SEND_MIN_INTERVAL_MS = 45;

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
    castToast: HTMLElement;
    buildToggleButton: HTMLButtonElement;
    buildBar: HTMLElement;
    buildZDownButton: HTMLButtonElement;
    buildZUpButton: HTMLButtonElement;
    buildZMatchButton: HTMLButtonElement;
    buildDoneButton: HTMLButtonElement;
    buildZLabel: HTMLElement;
    buildBrushPalette: HTMLElement;
}

export type InputChangeCallback = (moveX: number, moveY: number) => void;
export type CoreActionCallback = (action: "None" | "Cycle" | "Focus") => void;
export type BreakthroughCallback = () => void;
export type CastTechniqueCallback = (techniqueId: string) => Promise<CoreOperationResult>;
export type SelectCoreCallback = (coreId: string) => void;
export type TargetRatioCallback = (targetMix: Record<string, number> | null) => Promise<CoreOperationResult>;
export type SetWorldTileCallback = (tileX: number, tileY: number, z: number, tileType: string) => Promise<CoreOperationResult>;

/**
 * Authoritative multiplayer HTML5 2D Canvas renderer with client-side interpolation,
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

    private localCharacterId: string | null = null;
    private readonly entities = new Map<string, WorldEntityView>();
    private selfCore: PlayerCoreSnapshot | null = null;
    private auraCells: VitalAuraCell[] | null = null;
    private activeEffects: StrikerEffectSnapshot[] = [];
    private forgedConstructs: ForgedConstructSnapshot[] = [];
    private rulerZones: RulerZoneSnapshot[] = [];
    private worldTiles: WorldTileSnapshot[] = [];
    private lastRenderedStage = "";
    private lastCoreIdsKey = "";
    private lastTechBarKey = "";
    private castToastTimer: number | null = null;

    private cameraX = 0;
    private cameraY = 0;
    private cameraZ = 0;
    private upperLayerVisibility = 1;
    private viewportWidth = 0;
    private viewportHeight = 0;

    // Admin in-world 3D map builder state
    private isAdminUser = false;
    private isBuildMode = false;
    private buildBrushType = "StoneWall";
    private buildBrushZ = 0;
    private buildPointerId: number | null = null;
    private lastPaintedKey = "";
    private hoverTileX: number | null = null;
    private hoverTileY: number | null = null;

    private readonly pressedKeys = new Set<string>();
    private touchPointerId: number | null = null;
    private touchMoveX = 0;
    private touchMoveY = 0;

    private activeTouchAction: "None" | "Cycle" | "Focus" = "None";
    private lastSentCoreAction: "None" | "Cycle" | "Focus" = "None";

    private lastSentMoveX = 0;
    private lastSentMoveY = 0;
    private lastInputSentAt = 0;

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
        onSetWorldTile: SetWorldTileCallback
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
    }

    public setAdminPermissions(isAdmin: boolean): void {
        this.isAdminUser = isAdmin;
        this.hud.buildToggleButton.classList.toggle("hidden", !isAdmin);
        if (!isAdmin && this.isBuildMode) {
            this.setBuildMode(false);
        }
    }

    public mount(character: PlayerCharacterDto): void {
        this.unmount();

        this.isMounted = true;
        this.localCharacterId = character.id;
        this.entities.clear();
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
        this.activeEffects = [];
        this.forgedConstructs = [];
        this.rulerZones = [];
        this.worldTiles = [];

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
        this.canvas.addEventListener("pointerdown", this.handleCanvasPointerDown);
        this.canvas.addEventListener("pointermove", this.handleCanvasPointerMove);
        window.addEventListener("pointerup", this.handleCanvasPointerUp);
        window.addEventListener("pointercancel", this.handleCanvasPointerUp);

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
            if (this.lastSentMoveX !== 0 || this.lastSentMoveY !== 0) {
                this.lastSentMoveX = 0;
                this.lastSentMoveY = 0;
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
        this.canvas.removeEventListener("pointerdown", this.handleCanvasPointerDown);
        this.canvas.removeEventListener("pointermove", this.handleCanvasPointerMove);
        window.removeEventListener("pointerup", this.handleCanvasPointerUp);
        window.removeEventListener("pointercancel", this.handleCanvasPointerUp);
        this.setBuildMode(false);

        if (this.resizeObserver) {
            this.resizeObserver.disconnect();
            this.resizeObserver = null;
        }

        this.pressedKeys.clear();
        this.activeTouchAction = "None";
        this.resetTouchStick();
        this.entities.clear();
        this.selfCore = null;
        this.auraCells = null;
        this.activeEffects = [];
        this.worldTiles = [];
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
        this.selfCore = snapshot.selfCore;
        this.auraCells = snapshot.auraCells;
        this.activeEffects = snapshot.activeEffects ?? [];
        this.forgedConstructs = snapshot.forgedConstructs ?? [];
        this.rulerZones = snapshot.rulerZones ?? [];
        this.worldTiles = snapshot.worldTiles ?? [];

        const seenIds = new Set<string>();

        for (const incoming of snapshot.entities) {
            seenIds.add(incoming.characterId);
            const isLocal = incoming.characterId === snapshot.selfCharacterId;
            const existing = this.entities.get(incoming.characterId);
            const incomingZ = incoming.z ?? 0;

            if (existing) {
                const dx = incoming.x - existing.renderX;
                const dy = incoming.y - existing.renderY;
                if (dx * dx + dy * dy > SNAP_DISTANCE_SQ) {
                    existing.renderX = incoming.x;
                    existing.renderY = incoming.y;
                    existing.renderZ = incomingZ;
                }

                existing.name = incoming.name;
                existing.stage = incoming.stage;
                existing.zoneId = incoming.zoneId;
                existing.targetX = incoming.x;
                existing.targetY = incoming.y;
                existing.targetZ = incomingZ;
                existing.facingX = incoming.facingX;
                existing.facingY = incoming.facingY;
                existing.chunkX = incoming.chunkX;
                existing.chunkY = incoming.chunkY;
                existing.activeAction = incoming.activeAction;
                existing.isBurned = incoming.isBurned;
                existing.activeEnforcerTarget = incoming.activeEnforcerTarget ?? null;
                existing.activeEnforcerAspect = incoming.activeEnforcerAspect ?? null;
                existing.isLocal = isLocal;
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
                    isLocal
                });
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

        // Number keys 1–8 cast bound Sacred Arts techniques (Striker / Enforcer / Forger / Ruler)
        if (/^[1-8]$/.test(key) && !event.repeat) {
            const slotIdx = Number.parseInt(key, 10) - 1;
            const bound = this.selfCore?.techniques?.[slotIdx];
            if (bound) {
                event.preventDefault();
                this.triggerBoundTechnique(bound.id);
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

    private setBuildMode(enabled: boolean): void {
        this.isBuildMode = enabled && this.isAdminUser;
        document.body.classList.toggle("build-mode-active", this.isBuildMode);
        this.hud.buildBar.classList.toggle("hidden", !this.isBuildMode);
        this.hud.buildToggleButton.classList.toggle("btn-build-active", this.isBuildMode);
        this.hud.buildToggleButton.textContent = this.isBuildMode ? "Build ✓" : "Build";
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
        }
    }

    private updateBuildZLabel(): void {
        const sign = this.buildBrushZ > 0 ? "+" : "";
        this.hud.buildZLabel.textContent = `${sign}${this.buildBrushZ.toFixed(2).replace(/0$/, "")}`;
    }

    private readonly handleBuildToggle = (): void => {
        this.setBuildMode(!this.isBuildMode);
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
        const { tileX, tileY } = this.screenToWorldTile(clientX, clientY, this.buildBrushZ);
        this.hoverTileX = tileX;
        this.hoverTileY = tileY;
        const key = `${tileX},${tileY},${this.buildBrushZ},${this.buildBrushType}`;
        if (key === this.lastPaintedKey) {
            return;
        }
        this.lastPaintedKey = key;
        void this.onSetWorldTile(tileX, tileY, this.buildBrushZ, this.buildBrushType).then((res) => {
            if (!res.success && res.message) {
                this.showCastToast(res.message, true);
            }
        });
    }

    private readonly handleCanvasPointerDown = (event: PointerEvent): void => {
        if (!this.isBuildMode || this.inputPaused) {
            return;
        }
        if (event.button !== 0 && event.pointerType === "mouse") {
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
        const { tileX, tileY } = this.screenToWorldTile(event.clientX, event.clientY, this.buildBrushZ);
        this.hoverTileX = tileX;
        this.hoverTileY = tileY;
        if (this.buildPointerId === event.pointerId) {
            event.preventDefault();
            this.paintTileAtPointer(event.clientX, event.clientY);
        }
    };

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

    private emitCombinedInput(force: boolean): void {
        if (!this.isMounted) {
            return;
        }

        let moveX = 0;
        let moveY = 0;

        if (this.pressedKeys.has("w") || this.pressedKeys.has("arrowup")) {
            moveY -= 1;
        }
        if (this.pressedKeys.has("s") || this.pressedKeys.has("arrowdown")) {
            moveY += 1;
        }
        if (this.pressedKeys.has("a") || this.pressedKeys.has("arrowleft")) {
            moveX -= 1;
        }
        if (this.pressedKeys.has("d") || this.pressedKeys.has("arrowright")) {
            moveX += 1;
        }

        if (moveX !== 0 || moveY !== 0) {
            const len = Math.hypot(moveX, moveY);
            moveX /= len;
            moveY /= len;
        } else {
            moveX = this.touchMoveX;
            moveY = this.touchMoveY;
        }

        const qx = Math.round(moveX * 20) / 20;
        const qy = Math.round(moveY * 20) / 20;

        const changed = qx !== this.lastSentMoveX || qy !== this.lastSentMoveY;
        if (!changed) {
            return;
        }

        const now = performance.now();
        const isStopping = qx === 0 && qy === 0;
        if (!force && !isStopping && now - this.lastInputSentAt < INPUT_SEND_MIN_INTERVAL_MS) {
            return;
        }

        this.lastSentMoveX = qx;
        this.lastSentMoveY = qy;
        this.lastInputSentAt = now;
        this.onInputChanged(qx, qy);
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

        this.interpolateEntities(dt);
        this.drawFrame();
        this.updateFps(now);

        this.rafId = requestAnimationFrame(this.frameLoop);
    };

    private interpolateEntities(dt: number): void {
        const lerpAlpha = 1 - Math.exp(-INTERPOLATION_SPEED * dt);

        for (const entity of this.entities.values()) {
            entity.renderX += (entity.targetX - entity.renderX) * lerpAlpha;
            entity.renderY += (entity.targetY - entity.renderY) * lerpAlpha;
            entity.renderZ += (entity.targetZ - entity.renderZ) * lerpAlpha;
        }

        const localPlayer = this.getLocalPlayer();
        if (localPlayer) {
            const camAlpha = 1 - Math.exp(-12 * dt);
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
        if (player.renderZ < -0.10) {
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
        const selfLayerZ = Math.round(selfZ * 4) / 4;
        const isUnderground = selfZ < -0.10;

        ctx.fillStyle = isUnderground ? "#07090e" : "#0b1117";
        ctx.fillRect(0, 0, w, h);

        // 1. Collect all discrete Z elevation bands (always including ground Z = 0).
        const layerSet = new Set<number>([0]);
        for (const tile of this.worldTiles) {
            layerSet.add(Math.round(tile.z * 4) / 4);
        }
        for (const entity of this.entities.values()) {
            layerSet.add(Math.round(entity.renderZ * 4) / 4);
        }
        for (const c of this.forgedConstructs) {
            layerSet.add(Math.round((c.z ?? 0) * 4) / 4);
        }
        for (const rz of this.rulerZones) {
            layerSet.add(Math.round((rz.centerZ ?? 0) * 4) / 4);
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
        //    depth shading for lower exposed levels, and upper-level translucency.
        for (const layerZ of sortedLayers) {
            // Solid ground (Z = 0) is opaque by default: when standing at or above ground level,
            // hide subterranean rooms (Z < 0) so you never see through solid earth into a basement,
            // while NEVER skipping the player's own elevation layer!
            if (!isUnderground && layerZ < -0.05 && Math.abs(layerZ - selfLayerZ) > 0.01) {
                continue;
            }

            const dz = layerZ - selfZ;
            const isAbove = dz > 0.30 || (isUnderground && layerZ >= -0.01);
            const isBelow = dz < -0.30;

            // When you step underneath a ceiling/upper floor (or underground), cleanly cut away
            // higher levels so upper walls, railings, and rooms above your head never X-ray over you!
            // (In Admin Build Mode, keep a faint preview of the selected Brush Z if building above.)
            const isEditingThisUpperLayer =
                this.isBuildMode && Math.abs(Math.round(this.buildBrushZ * 4) / 4 - layerZ) <= 0.01;
            if (isAbove && this.upperLayerVisibility <= 0.02 && !isEditingThisUpperLayer) {
                continue;
            }

            const layerAlpha = isAbove
                ? Math.max(this.upperLayerVisibility, isEditingThisUpperLayer ? 0.32 : 0)
                : 1.0;
            const shadeAlpha = isBelow ? Math.min(0.55, Math.abs(dz) * 0.30) : 0;

            ctx.save();
            ctx.globalAlpha = layerAlpha;

            // Ground plane (Z = 0): opaque valley earth backdrop when above ground, plus grid and origin
            if (Math.abs(layerZ) < 0.01) {
                if (!isUnderground) {
                    ctx.fillStyle = "#0b1117";
                    ctx.fillRect(0, 0, w, h);
                }
                this.drawGridAndChunks(ctx, w, h);
                this.drawOriginMarker(ctx, w, h);
                if (shadeAlpha > 0) {
                    ctx.fillStyle = `rgba(5, 10, 18, ${(shadeAlpha * 0.65).toFixed(2)})`;
                    ctx.fillRect(0, 0, w, h);
                }
            }

            // Collect tiles belonging to this elevation band (plus stairwell openings into Z = 0 when on surface!)
            const floorTiles: WorldTileSnapshot[] = [];
            const stairTiles: WorldTileSnapshot[] = [];
            const verticalTiles: WorldTileSnapshot[] = [];
            const deckOccupied = new Set<string>();
            const wallOccupied = new Set<string>();

            for (const tile of this.worldTiles) {
                const tz = Math.round(tile.z * 4) / 4;
                const isSurfaceStairOpening =
                    !isUnderground &&
                    Math.abs(layerZ) < 0.01 &&
                    tz < -0.05 &&
                    tz + 1.0 >= -0.05 &&
                    this.isStairType(tile.tileType);

                if (isSurfaceStairOpening) {
                    stairTiles.push(tile);
                    continue;
                }

                if (Math.abs(tz - layerZ) > 0.01) {
                    continue;
                }

                if (tile.tileType === "StoneWall" || tile.tileType === "WoodWall") {
                    verticalTiles.push(tile);
                    wallOccupied.add(`${tile.tileX},${tile.tileY}`);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                } else if (tile.tileType === "Railing") {
                    // Railing sits on a flush wood deck drawn in the flat floor pass, with slim rails in the vertical pass
                    floorTiles.push(tile);
                    verticalTiles.push(tile);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                } else if (this.isStairType(tile.tileType)) {
                    stairTiles.push(tile);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                } else {
                    floorTiles.push(tile);
                    deckOccupied.add(`${tile.tileX},${tile.tileY}`);
                }
            }

            // Sort tiles deterministically North-to-South, West-to-East so seams never flicker or overlap unevenly.
            floorTiles.sort((a, b) => a.tileY - b.tileY || a.tileX - b.tileX);
            stairTiles.sort((a, b) => a.tileY - b.tileY || a.tileX - b.tileX);

            // Pass A0: Elevated platform drop-shadows drawn UNDER the entire layer (never onto neighboring floor tiles!)
            if (layerZ > 0.05 && floorTiles.length > 0) {
                const shadowDrop = Math.min(ELEVATION_PX, layerZ * ELEVATION_PX) * 0.55 + 4;
                ctx.save();
                ctx.fillStyle = "rgba(2, 6, 14, 0.34)";
                for (const tile of floorTiles) {
                    const sx = this.worldToScreenX(tile.tileX, w);
                    const sy = this.worldToScreenY(tile.tileY, h, tile.z);
                    if (sx + PIXELS_PER_UNIT < -16 || sx > w + 16 || sy + PIXELS_PER_UNIT < -40 || sy > h + 40) {
                        continue;
                    }
                    ctx.fillRect(sx + 5, sy + shadowDrop, PIXELS_PER_UNIT, PIXELS_PER_UNIT);
                }
                ctx.restore();
            }

            // Pass A1: Flat, flush floor surfaces (slab edge thickness ONLY on exposed south edges!)
            const hasWallInRange = (x: number, y: number, dx: number, dy: number): boolean =>
                wallOccupied.has(`${x + dx},${y + dy}`) ||
                wallOccupied.has(`${x + dx * 2},${y + dy * 2}`) ||
                wallOccupied.has(`${x + dx * 3},${y + dy * 3}`);

            for (const tile of floorTiles) {
                const hasSouthNeighbor = deckOccupied.has(`${tile.tileX},${tile.tileY + 1}`);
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
                this.drawFlatFloorTile(
                    ctx,
                    w,
                    h,
                    tile,
                    shadeAlpha,
                    isAbove,
                    localPlayer,
                    !hasSouthNeighbor,
                    isDoorwayThreshold);
            }

            // Pass A2: Directional stair ramps (drawn cleanly over floor seams)
            for (const tile of stairTiles) {
                this.drawStairTile(ctx, w, h, tile, shadeAlpha, isAbove, localPlayer, !isUnderground);
            }

            // Pass A3: 3D Vital Aura clouds at this elevation (only when Copper Sight is toggled ON!)
            if (this.copperSightEnabled && this.auraCells && this.auraCells.length > 0) {
                const layerAuras = this.auraCells.filter(
                    (cell) => Math.abs(Math.round((cell.centerZ ?? 0) * 4) / 4 - layerZ) <= 0.01
                );
                if (layerAuras.length > 0) {
                    this.drawVitalAura(ctx, w, h, layerAuras, isAbove, localPlayer);
                }
            }

            const layerRulers = this.rulerZones.filter((rz) => Math.abs(Math.round((rz.centerZ ?? 0) * 4) / 4 - layerZ) <= 0.01);
            if (layerRulers.length > 0) {
                this.drawRulerZones(ctx, w, h, layerRulers);
            }

            // Pass B: Y-sorted 2.5D vertical walls, railings, forged constructs, and player entities
            type SortableDraw = { sortY: number; sortX: number; draw: () => void };
            const drawables: SortableDraw[] = [];

            for (const tile of verticalTiles) {
                const hasSouthWall = wallOccupied.has(`${tile.tileX},${tile.tileY + 1}`);
                drawables.push({
                    sortY: tile.tileY + 0.95,
                    sortX: tile.tileX,
                    draw: () => this.drawVerticalTile(ctx, w, h, tile, shadeAlpha, isAbove, localPlayer, !hasSouthWall)
                });
            }

            for (const c of this.forgedConstructs) {
                if (Math.abs(Math.round((c.z ?? 0) * 4) / 4 - layerZ) <= 0.01) {
                    drawables.push({
                        sortY: c.y,
                        sortX: c.x,
                        draw: () => this.drawForgedConstructs(ctx, w, h, [c])
                    });
                }
            }

            for (const entity of this.entities.values()) {
                if (Math.abs(Math.round(entity.renderZ * 4) / 4 - layerZ) <= 0.01) {
                    drawables.push({
                        sortY: entity.renderY + 0.02,
                        sortX: entity.renderX,
                        draw: () => this.drawEntity(ctx, w, h, entity, selfZ)
                    });
                }
            }

            drawables.sort((a, b) => a.sortY - b.sortY || a.sortX - b.sortX);
            for (const item of drawables) {
                item.draw();
            }

            // Pass C: Striker effects at this Z
            const layerEffects = this.activeEffects.filter((fx) => Math.abs(Math.round((fx.originZ ?? 0) * 4) / 4 - layerZ) <= 0.01);
            if (layerEffects.length > 0) {
                this.drawStrikerEffects(ctx, w, h, layerEffects);
            }

            ctx.restore();
        }

        // 3. Admin Build Mode live tile highlight preview at brush Z
        if (this.isBuildMode && this.hoverTileX !== null && this.hoverTileY !== null) {
            this.drawBuildPreview(ctx, w, h, this.hoverTileX, this.hoverTileY, this.buildBrushZ);
        }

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

        // Only draw slab front thickness on the OUTER exposed south edge of an elevated platform!
        if (tile.z > 0.05 && showExposedSouthEdge) {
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
            ctx.fillRect(sx, sy, s + 1, s + (tile.z > 0.05 && showExposedSouthEdge ? 7 : 1));
        }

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
        clipToGroundOpening: boolean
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

        // When viewing stairs descending below the solid Z = 0 ground plane from above,
        // clip strictly at the south lip of the Z = 0 opening (pitY + s) so the ground/block
        // to the south realistically obscures the lower sunken steps!
        if (clipToGroundOpening && tile.z < -0.05) {
            const pitY = Math.floor(this.worldToScreenY(tile.tileY, height, 0));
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
            ctx.fillRect(sx, pitY, s + 1, Math.min(s, Math.round(Math.abs(tile.z) * ELEVATION_PX)));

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
        const sx = this.worldToScreenX(tileX, width);
        const sy = this.worldToScreenY(tileY, height, brushZ);
        const s = PIXELS_PER_UNIT;
        const isErase = this.buildBrushType === "Empty";

        ctx.save();
        ctx.fillStyle = isErase ? "rgba(239, 68, 68, 0.22)" : "rgba(56, 189, 248, 0.22)";
        ctx.strokeStyle = isErase ? "rgba(248, 113, 113, 0.95)" : "rgba(125, 211, 252, 0.95)";
        ctx.lineWidth = 2;
        ctx.setLineDash([5, 4]);
        ctx.fillRect(sx, sy, s, s);
        ctx.strokeRect(sx + 1, sy + 1, s - 2, s - 2);

        ctx.setLineDash([]);
        ctx.font = '700 10px "Segoe UI", system-ui, sans-serif';
        ctx.textAlign = "center";
        ctx.textBaseline = "bottom";
        ctx.fillStyle = isErase ? "#fecaca" : "#bae6fd";
        ctx.fillText(`(${tileX},${tileY}) Z:${brushZ.toFixed(1)}`, sx + s * 0.5, sy - 4);
        ctx.restore();
    }

    private drawVitalAura(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        cells: VitalAuraCell[],
        isAbove = false,
        localPlayer: WorldEntityView | null = null
    ): void {
        const pulse = 0.92 + Math.sin(this.animTime * 2.2) * 0.08;
        const baseLayerAlpha = ctx.globalAlpha;
        ctx.save();

        for (const cell of cells) {
            const cellZ = cell.centerZ ?? 0;
            const sx = this.worldToScreenX(cell.centerX, width);
            const sy = this.worldToScreenY(cell.centerY, height, cellZ);
            const amountFactor = Math.min(1, Math.sqrt(Math.max(0, cell.amount) / 600));
            const densityFactor = Math.min(1, cell.density / 2.2);
            const radiusPx = cell.cellSize * PIXELS_PER_UNIT * (0.42 + 0.44 * amountFactor) * pulse;

            if (sx + radiusPx < 0 || sx - radiusPx > width || sy + radiusPx < 0 || sy - radiusPx > height) {
                continue;
            }

            let cellFade = 1;
            if (isAbove && localPlayer) {
                const distSelf = Math.hypot(cell.centerX - localPlayer.renderX, cell.centerY - localPlayer.renderY);
                const focusX = localPlayer.renderX + localPlayer.facingX * 1.35;
                const focusY = localPlayer.renderY + localPlayer.facingY * 1.35;
                const d = Math.min(distSelf, Math.hypot(cell.centerX - focusX, cell.centerY - focusY));
                cellFade = d <= 1.35 ? 0.14 : d < 3.4 ? 0.14 + ((d - 1.35) / 2.05) * 0.86 : 1;
            }
            ctx.globalAlpha = baseLayerAlpha * cellFade;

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

    private drawGridAndChunks(ctx: CanvasRenderingContext2D, width: number, height: number): void {
        const halfUnitsX = width / (2 * PIXELS_PER_UNIT) + 1;
        const halfUnitsY = height / (2 * PIXELS_PER_UNIT) + 1;

        const minX = Math.floor(this.cameraX - halfUnitsX);
        const maxX = Math.ceil(this.cameraX + halfUnitsX);
        const minY = Math.floor(this.cameraY - halfUnitsY);
        const maxY = Math.ceil(this.cameraY + halfUnitsY);

        ctx.lineWidth = 1;
        ctx.strokeStyle = "rgba(139, 155, 176, 0.08)";
        ctx.beginPath();
        for (let x = minX; x <= maxX; x++) {
            const sx = Math.round(this.worldToScreenX(x, width)) + 0.5;
            ctx.moveTo(sx, 0);
            ctx.lineTo(sx, height);
        }
        for (let y = minY; y <= maxY; y++) {
            const sy = Math.round(this.worldToScreenY(y, height)) + 0.5;
            ctx.moveTo(0, sy);
            ctx.lineTo(width, sy);
        }
        ctx.stroke();

        const localPlayer = this.getLocalPlayer();
        const playerChunkX = localPlayer ? localPlayer.chunkX : 0;
        const playerChunkY = localPlayer ? localPlayer.chunkY : 0;

        const minChunkX = Math.floor(minX / CHUNK_SIZE_UNITS);
        const maxChunkX = Math.floor(maxX / CHUNK_SIZE_UNITS);
        const minChunkY = Math.floor(minY / CHUNK_SIZE_UNITS);
        const maxChunkY = Math.floor(maxY / CHUNK_SIZE_UNITS);

        for (let cy = minChunkY; cy <= maxChunkY; cy++) {
            for (let cx = minChunkX; cx <= maxChunkX; cx++) {
                const left = this.worldToScreenX(cx * CHUNK_SIZE_UNITS, width);
                const top = this.worldToScreenY(cy * CHUNK_SIZE_UNITS, height);
                const sizePx = CHUNK_SIZE_UNITS * PIXELS_PER_UNIT;

                const isCurrentChunk = cx === playerChunkX && cy === playerChunkY;
                const isNeighborChunk =
                    Math.abs(cx - playerChunkX) <= 1 && Math.abs(cy - playerChunkY) <= 1;

                if (isCurrentChunk) {
                    ctx.fillStyle = "rgba(56, 189, 248, 0.045)";
                    ctx.fillRect(left, top, sizePx, sizePx);
                } else if (isNeighborChunk) {
                    ctx.fillStyle = "rgba(34, 197, 94, 0.018)";
                    ctx.fillRect(left, top, sizePx, sizePx);
                }

                ctx.fillStyle = isCurrentChunk
                    ? "rgba(56, 189, 248, 0.45)"
                    : "rgba(139, 155, 176, 0.25)";
                ctx.font = '600 12px "Segoe UI", system-ui, sans-serif';
                ctx.textAlign = "left";
                ctx.textBaseline = "top";
                ctx.fillText(`Chunk (${cx}, ${cy})`, left + 10, top + 10);
            }
        }

        ctx.lineWidth = 1.5;
        ctx.strokeStyle = "rgba(56, 189, 248, 0.28)";
        ctx.beginPath();
        for (let cx = minChunkX; cx <= maxChunkX + 1; cx++) {
            const sx = this.worldToScreenX(cx * CHUNK_SIZE_UNITS, width);
            ctx.moveTo(sx, 0);
            ctx.lineTo(sx, height);
        }
        for (let cy = minChunkY; cy <= maxChunkY + 1; cy++) {
            const sy = this.worldToScreenY(cy * CHUNK_SIZE_UNITS, height);
            ctx.moveTo(0, sy);
            ctx.lineTo(width, sy);
        }
        ctx.stroke();
    }

    private drawOriginMarker(ctx: CanvasRenderingContext2D, width: number, height: number): void {
        const ox = this.worldToScreenX(0, width);
        const oy = this.worldToScreenY(0, height);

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

    private drawEntity(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        entity: WorldEntityView,
        selfZ = 0
    ): void {
        const sx = this.worldToScreenX(entity.renderX, width);
        const sy = this.worldToScreenY(entity.renderY, height, entity.renderZ);
        const dz = entity.renderZ - selfZ;
        const radius = dz < -0.35 ? 13 : 15;

        ctx.save();
        if (!entity.isLocal && dz > 0.35) {
            ctx.globalAlpha = Math.max(0.32, 0.62 - dz * 0.14);
        } else if (!entity.isLocal && dz < -0.35) {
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

        const tipX = sx + entity.facingX * (radius + 7);
        const tipY = sy + entity.facingY * (radius + 7);
        ctx.strokeStyle = "#e6edf3";
        ctx.lineWidth = 2.5;
        ctx.beginPath();
        ctx.moveTo(sx, sy);
        ctx.lineTo(tipX, tipY);
        ctx.stroke();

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
            } else if (fx.style === "Slash") {
                // Fast-moving razor crescent arc
                const dist = 20 + rangePx * t;
                const arcRadius = 30 + t * 20;

                ctx.strokeStyle = `rgba(${rgb}, ${(0.45 * fade).toFixed(2)})`;
                ctx.lineWidth = 10 * fade + 2;
                ctx.lineCap = "round";
                ctx.beginPath();
                ctx.arc(dist - arcRadius * 0.5, 0, arcRadius, -0.75, 0.75);
                ctx.stroke();

                ctx.strokeStyle = `rgba(255, 255, 255, ${(0.95 * fade).toFixed(2)})`;
                ctx.lineWidth = 3.5;
                ctx.beginPath();
                ctx.arc(dist - arcRadius * 0.45, 0, arcRadius, -0.7, 0.7);
                ctx.stroke();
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
        this.syncTechniqueHotbar(core.activeCoreId, core.techniques ?? []);
        if (core.activeEnforcer) {
            const enf = core.activeEnforcer;
            this.hud.enforcerBanner.textContent =
                `${enf.name} (${enf.target}) • ${enf.remainingSeconds.toFixed(1)}s`;
            this.hud.enforcerBanner.classList.remove("hidden");
        } else {
            this.hud.enforcerBanner.classList.add("hidden");
        }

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

    private syncTechniqueHotbar(activeCoreId: string, techniques: PlayerTechniqueSummarySnapshot[]): void {
        const key = `${activeCoreId}|` + techniques.map((t) => `${t.id}:${t.name}:${t.techniqueType}`).join("|");
        if (key === this.lastTechBarKey) {
            return;
        }
        this.lastTechBarKey = key;
        this.hud.techniqueHotbar.innerHTML = "";
        this.hud.techniqueHotbar.classList.toggle("hidden", techniques.length === 0);

        techniques.forEach((tech, idx) => {
            const btn = document.createElement("button");
            btn.type = "button";
            btn.className = "tech-hotbar-btn";
            btn.title = `${tech.name} (${tech.aspect} ${tech.techniqueType}) • Cost ${tech.madraCost.toFixed(0)} Madra`;
            btn.innerHTML = `<span>${tech.name}</span><small>${idx + 1}</small>`;
            btn.addEventListener("click", () => this.triggerBoundTechnique(tech.id));
            this.hud.techniqueHotbar.appendChild(btn);
        });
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
        this.hud.castToast.textContent = message;
        this.hud.castToast.classList.toggle("error", isError);
        this.hud.castToast.classList.remove("hidden");
        if (this.castToastTimer !== null) {
            window.clearTimeout(this.castToastTimer);
        }
        this.castToastTimer = window.setTimeout(() => {
            this.hud.castToast.classList.add("hidden");
            this.castToastTimer = null;
        }, 3200);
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
