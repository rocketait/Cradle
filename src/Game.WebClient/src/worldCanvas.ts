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
    WorldStateSnapshot
} from "./models.js";

/**
 * Spatial grid constants matching Game.Core.Spatial.ChunkCoord (16x16 units per chunk).
 */
const PIXELS_PER_UNIT = 48;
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
    copperSightBadge: HTMLElement;
    zoneLabel: HTMLElement;
    stagePips: HTMLElement;
    coreSwitcher: HTMLElement;
    splitCoreButton: HTMLButtonElement;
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
}

export type InputChangeCallback = (moveX: number, moveY: number) => void;
export type CoreActionCallback = (action: "None" | "Cycle" | "Focus") => void;
export type BreakthroughCallback = () => void;
export type CastTechniqueCallback = (techniqueId: string) => Promise<CoreOperationResult>;
export type SelectCoreCallback = (coreId: string) => void;
export type SplitCoreCallback = () => void;
export type TargetRatioCallback = (targetMix: Record<string, number> | null) => Promise<CoreOperationResult>;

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
    private readonly onSplitCore: SplitCoreCallback;
    private readonly onSetTargetRatio: TargetRatioCallback;

    private localCharacterId: string | null = null;
    private readonly entities = new Map<string, WorldEntityView>();
    private selfCore: PlayerCoreSnapshot | null = null;
    private auraCells: VitalAuraCell[] | null = null;
    private activeEffects: StrikerEffectSnapshot[] = [];
    private forgedConstructs: ForgedConstructSnapshot[] = [];
    private rulerZones: RulerZoneSnapshot[] = [];
    private lastRenderedStage = "";
    private lastCoreIdsKey = "";
    private lastTechBarKey = "";
    private castToastTimer: number | null = null;

    private cameraX = 0;
    private cameraY = 0;
    private viewportWidth = 0;
    private viewportHeight = 0;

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

    constructor(
        canvas: HTMLCanvasElement,
        hud: WorldHudElements,
        onInputChanged: InputChangeCallback,
        onCoreActionChanged: CoreActionCallback,
        onBreakthroughTriggered: BreakthroughCallback,
        onCastTechnique: CastTechniqueCallback,
        onSelectCore: SelectCoreCallback,
        onSplitCore: SplitCoreCallback,
        onSetTargetRatio: TargetRatioCallback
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
        this.onSplitCore = onSplitCore;
        this.onSetTargetRatio = onSetTargetRatio;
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

        this.entities.set(character.id, {
            id: character.id,
            name: character.name,
            stage: character.stage,
            zoneId: character.zoneId,
            renderX: character.x,
            renderY: character.y,
            targetX: character.x,
            targetY: character.y,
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

        this.cameraX = character.x;
        this.cameraY = character.y;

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
        this.hud.splitCoreButton.addEventListener("click", this.handleSplitCoreClick);
        this.hud.toggleHudInfoButton.addEventListener("click", this.handleToggleHudInfo);
        this.hud.toggleGoalButton.addEventListener("click", this.handleToggleGoalEditor);

        this.hudInfoMinimized = localStorage.getItem("cradle_hud_info_minimized") === "1";
        this.applyHudMinimizedState();
        this.hud.goalPrimarySelect.addEventListener("change", this.handleGoalPreviewUpdate);
        this.hud.goalSecondarySelect.addEventListener("change", this.handleGoalPreviewUpdate);
        this.hud.goalRatioSlider.addEventListener("input", this.handleGoalPreviewUpdate);
        this.hud.saveGoalButton.addEventListener("click", this.handleSaveGoal);
        this.hud.clearGoalButton.addEventListener("click", this.handleClearGoal);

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
        this.hud.splitCoreButton.removeEventListener("click", this.handleSplitCoreClick);
        this.hud.toggleHudInfoButton.removeEventListener("click", this.handleToggleHudInfo);
        this.hud.toggleGoalButton.removeEventListener("click", this.handleToggleGoalEditor);
        this.hud.goalPrimarySelect.removeEventListener("change", this.handleGoalPreviewUpdate);
        this.hud.goalSecondarySelect.removeEventListener("change", this.handleGoalPreviewUpdate);
        this.hud.goalRatioSlider.removeEventListener("input", this.handleGoalPreviewUpdate);
        this.hud.saveGoalButton.removeEventListener("click", this.handleSaveGoal);
        this.hud.clearGoalButton.removeEventListener("click", this.handleClearGoal);
        this.hud.goalEditor.classList.add("hidden");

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

        const seenIds = new Set<string>();

        for (const incoming of snapshot.entities) {
            seenIds.add(incoming.characterId);
            const isLocal = incoming.characterId === snapshot.selfCharacterId;
            const existing = this.entities.get(incoming.characterId);

            if (existing) {
                const dx = incoming.x - existing.renderX;
                const dy = incoming.y - existing.renderY;
                if (dx * dx + dy * dy > SNAP_DISTANCE_SQ) {
                    existing.renderX = incoming.x;
                    existing.renderY = incoming.y;
                }

                existing.name = incoming.name;
                existing.stage = incoming.stage;
                existing.zoneId = incoming.zoneId;
                existing.targetX = incoming.x;
                existing.targetY = incoming.y;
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
                    targetX: incoming.x,
                    targetY: incoming.y,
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

    private readonly handleSplitCoreClick = (): void => {
        const core = this.selfCore;
        if (!core || !core.canSplitCore) {
            return;
        }
        const keepPct = Math.round(core.coreSplitRetentionRatio * 100);
        const lostPct = Math.max(0, 100 - keepPct * 2);
        const confirmed = window.confirm(
            `Split ${core.activeCoreName}? Both halves will keep ${keepPct}% Max Madra (${lostPct}% lost) and retain full Core Density.`
        );
        if (confirmed) {
            this.onSplitCore();
        }
    };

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
        }

        const localPlayer = this.getLocalPlayer();
        if (localPlayer) {
            const camAlpha = 1 - Math.exp(-12 * dt);
            this.cameraX += (localPlayer.renderX - this.cameraX) * camAlpha;
            this.cameraY += (localPlayer.renderY - this.cameraY) * camAlpha;
        }
    }

    private getLocalPlayer(): WorldEntityView | null {
        return this.localCharacterId ? this.entities.get(this.localCharacterId) ?? null : null;
    }

    private drawFrame(): void {
        const ctx = this.ctx;
        const w = this.viewportWidth;
        const h = this.viewportHeight;

        ctx.fillStyle = "#0b1117";
        ctx.fillRect(0, 0, w, h);

        this.drawGridAndChunks(ctx, w, h);

        // Copper Sight: render ambient Vital Aura clouds only when the server includes AuraCells.
        if (this.auraCells && this.auraCells.length > 0) {
            this.drawVitalAura(ctx, w, h, this.auraCells);
        }

        this.drawOriginMarker(ctx, w, h);

        if (this.rulerZones.length > 0) {
            this.drawRulerZones(ctx, w, h, this.rulerZones);
        }

        if (this.forgedConstructs.length > 0) {
            this.drawForgedConstructs(ctx, w, h, this.forgedConstructs);
        }

        let localPlayer: WorldEntityView | null = null;
        for (const entity of this.entities.values()) {
            if (entity.isLocal) {
                localPlayer = entity;
                continue;
            }
            this.drawEntity(ctx, w, h, entity);
        }

        if (localPlayer) {
            this.drawEntity(ctx, w, h, localPlayer);
        }

        if (this.activeEffects.length > 0) {
            this.drawStrikerEffects(ctx, w, h, this.activeEffects);
        }

        this.drawCornerWatermark(ctx, w, h);
    }

    private worldToScreenX(worldX: number, width: number): number {
        return width * 0.5 + (worldX - this.cameraX) * PIXELS_PER_UNIT;
    }

    private worldToScreenY(worldY: number, height: number): number {
        return height * 0.5 + (worldY - this.cameraY) * PIXELS_PER_UNIT;
    }

    private drawVitalAura(
        ctx: CanvasRenderingContext2D,
        width: number,
        height: number,
        cells: VitalAuraCell[]
    ): void {
        const pulse = 0.92 + Math.sin(this.animTime * 2.2) * 0.08;
        ctx.save();

        for (const cell of cells) {
            const sx = this.worldToScreenX(cell.centerX, width);
            const sy = this.worldToScreenY(cell.centerY, height);
            const amountFactor = Math.min(1, Math.sqrt(Math.max(0, cell.amount) / 600));
            const densityFactor = Math.min(1, cell.density / 2.2);
            const radiusPx = cell.cellSize * PIXELS_PER_UNIT * (0.42 + 0.44 * amountFactor) * pulse;

            if (sx + radiusPx < 0 || sx - radiusPx > width || sy + radiusPx < 0 || sy - radiusPx > height) {
                continue;
            }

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

            // Label visible aura cells so Copper Sight players can read aspect(s), density grade, and remaining amount.
            if (cell.amount >= 20 && cell.density >= 0.25) {
                const aspectTitle = cell.secondaryAspect
                    ? `${cell.aspect}+${cell.secondaryAspect}`
                    : cell.aspect;
                ctx.fillStyle = `rgba(${rgb}, 0.92)`;
                ctx.font = '600 11px "Segoe UI", system-ui, sans-serif';
                ctx.textAlign = "center";
                ctx.textBaseline = "middle";
                ctx.fillText(`${aspectTitle} ${cell.density.toFixed(1)}x`, sx, sy - 6);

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
        entity: WorldEntityView
    ): void {
        const sx = this.worldToScreenX(entity.renderX, width);
        const sy = this.worldToScreenY(entity.renderY, height);
        const radius = 15;

        ctx.save();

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
        ctx.fillText(entity.stage, sx, sy - radius + 2);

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
            const sy = this.worldToScreenY(c.y, height);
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
            const sy = this.worldToScreenY(z.centerY, height);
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
            const oy = this.worldToScreenY(fx.originY, height);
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
                `(${localPlayer.targetX.toFixed(2)}, ${localPlayer.targetY.toFixed(2)})`;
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
        this.hud.copperSightBadge.classList.toggle("hidden", this.auraCells === null);

        // Multi-Core Switcher Pills & Split Core button
        this.syncCoreSwitcher(core);
        this.hud.splitCoreButton.classList.toggle("hidden", !core.canSplitCore);
        const keepPct = Math.round(core.coreSplitRetentionRatio * 100);
        this.hud.splitCoreButton.textContent = `Split Core (${keepPct}/${keepPct})`;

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

        if (core.perceivedAmbientDensity !== null && core.perceivedAmbientAmount !== null) {
            if (core.perceivedAmbientAspect && core.perceivedAmbientAmount >= 1) {
                const ambientLabel = core.perceivedAmbientSecondaryAspect
                    ? `${core.perceivedAmbientAspect} + ${core.perceivedAmbientSecondaryAspect}`
                    : core.perceivedAmbientAspect;
                this.hud.resonanceText.textContent =
                    `Copper Sight: ${ambientLabel} (${core.perceivedAmbientDensity.toFixed(1)}x • Amt ${Math.round(core.perceivedAmbientAmount)}) — ${statusLabel}`;
            } else {
                this.hud.resonanceText.textContent = `Copper Sight: Depleted Area (Amt 0)`;
            }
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
