import {
    CyclingFlowSnapshot,
    PathPoint,
    PlayerCoreSnapshot,
    PlayerCoreSummarySnapshot,
    PlayerTechniqueSummarySnapshot,
    TechniqueBlueprint,
    TechniquePathAnalysis
} from "./models.js";

const ASPECT_RGB: Record<string, string> = {
    Pure: "56, 189, 248",
    Fire: "249, 115, 22",
    Water: "59, 130, 246",
    Wind: "45, 212, 191",
    Earth: "217, 119, 6",
    Life: "34, 197, 94",
    Sword: "226, 232, 240",
    Force: "168, 85, 247",
    Light: "253, 224, 71",
    Dreams: "196, 181, 253",
    Venom: "74, 222, 128",
    Heat: "251, 146, 60"
};

interface GuideDefinition {
    label: string;
    baseBpm: number;
    targetPressureMin: number;
    targetPressureMax: number;
    targetRadius: number;
    secondaryRadius?: number;
    direction: number; // +1 CW, -1 CCW
    hint: string;
}

const PATTERN_GUIDES: Record<string, GuideDefinition> = {
    Focus: {
        label: "Core Focus (Density)",
        baseBpm: 44,
        targetPressureMin: 0.65,
        targetPressureMax: 0.90,
        targetRadius: 0.28,
        direction: 1,
        hint: "44 BPM (1.4s) • Pressure 65–90% • Contract tightly around core (r ≤ 36%) and breathe on beat."
    },
    Wellspring: {
        label: "Core Wellspring (+Regen)",
        baseBpm: 38,
        targetPressureMin: 0.34,
        targetPressureMax: 0.58,
        targetRadius: 0.45,
        direction: 1,
        hint: "38 BPM (1.6s) • Pressure 34–58% • Clockwise inner-mid ring (45%) with calm, steady breaths."
    },
    PurificationWheel: {
        label: "Purification Wheel (+Cap)",
        baseBpm: 18,
        targetPressureMin: 0.72,
        targetPressureMax: 0.94,
        targetRadius: 0.46,
        direction: -1,
        hint: "18 BPM (3.3s • Very Slow!) • Pressure 72–94% • Flip to CCW ↺ inner-mid ring for deep capacity stretch."
    },
    RavenousDraw: {
        label: "Ravenous Draw (Fast Pull)",
        baseBpm: 84,
        targetPressureMin: 0.72,
        targetPressureMax: 0.96,
        targetRadius: 0.82,
        secondaryRadius: 0.34,
        direction: -1,
        hint: "84 BPM (0.7s • Frantic!) • Pressure 72–96% • Flip to CCW ↺ • Pump Expand ↔ Contract hard — gulp aura in pulses, don't hold a steady ring."
    },
    StillWater: {
        label: "Still Water (-Strain)",
        baseBpm: 24,
        targetPressureMin: 0.14,
        targetPressureMax: 0.36,
        targetRadius: 0.56,
        direction: 1,
        hint: "24 BPM (2.5s • Slow) • Pressure 14–36% • Feather very gentle pressure in the mid ring (CW) for minimal strain."
    },
    AspectImprint: {
        label: "Aspect Imprint (+Shift)",
        baseBpm: 28,
        targetPressureMin: 0.30,
        targetPressureMax: 0.52,
        targetRadius: 0.88,
        direction: 1,
        hint: "28 BPM (2.1s • Slow soak) • Pressure 30–52% • Hold a steady outer orbit (r ≥ 74%) — pumping ruins the imprint."
    },
    RefiningFilter: {
        label: "Refining Filter (Purify)",
        baseBpm: 32,
        targetPressureMin: 0.42,
        targetPressureMax: 0.66,
        targetRadius: 0.66,
        direction: -1,
        hint: "32 BPM (1.9s • Measured) • Pressure 42–66% • Flip to CCW ↺ mid-outer ring to purify/isolate target aspect."
    },
    Balanced: {
        label: "Balanced Cycle",
        baseBpm: 56,
        targetPressureMin: 0.40,
        targetPressureMax: 0.66,
        targetRadius: 0.62,
        direction: 1,
        hint: "56 BPM (1.1s) • Pressure 40–66% • Clockwise mid ring (62%) with balanced pressure and rhythm."
    }
};

export interface CharacterWindowElements {
    modal: HTMLElement;
    closeButton: HTMLButtonElement;
    btnModeCycling: HTMLButtonElement;
    btnModeTechniques: HTMLButtonElement;
    burnBanner: HTMLElement;
    cyclingModePanel: HTMLElement;
    techniqueModePanel: HTMLElement;
    paperDollTip: HTMLElement;
    titleName: HTMLElement;
    titleStage: HTMLElement;
    titleAspect: HTMLElement;
    splitCoreButton: HTMLButtonElement;
    canvas: HTMLCanvasElement;
    detectedPatternLabel: HTMLElement;
    flowQualityLabel: HTMLElement;
    breathRatingLabel: HTMLElement;
    loopsLabel: HTMLElement;
    madraMiniLabel: HTMLElement;
    densityMiniLabel: HTMLElement;
    strainMiniLabel: HTMLElement;
    regenMiniLabel: HTMLElement;
    guideSelect: HTMLSelectElement;
    purifyAspectSelect: HTMLSelectElement;
    guideHint: HTMLElement;
    breathMeterFill: HTMLElement;
    breathBpmLabel: HTMLElement;
    pressureZone: HTMLElement;
    pressureFill: HTMLElement;
    pressurePctLabel: HTMLElement;
    dirLabel: HTMLElement;
    btnPressure: HTMLButtonElement;
    btnToggleDir: HTMLButtonElement;
    btnExpand: HTMLButtonElement;
    btnContract: HTMLButtonElement;
    btnBreath: HTMLButtonElement;
    // Technique mode UI elements
    techWeaveCard: HTMLElement;
    techClassifiedLabel: HTMLElement;
    techResonanceBadge: HTMLElement;
    techWeaveFill: HTMLElement;
    techStatusText: HTMLElement;
    techNameInput: HTMLInputElement;
    btnClearTechPath: HTMLButtonElement;
    techBlueprintSelect: HTMLSelectElement;
    btnLoadBlueprint: HTMLButtonElement;
    techBlueprintDesc: HTMLElement;
    techBoundHeading: HTMLElement;
    techBoundList: HTMLElement;
}

export type CyclingControlSender = (pressure: boolean, flowDirection: number, radialDir: number) => void;
export type ToggleDirectionSender = () => void;
export type BreathPulseSender = () => void;
export type StopManualCyclingSender = () => void;
export type SelectCoreSender = (coreId: string) => void;
export type SplitCoreSender = () => void;
export type SelectCyclingTechniqueSender = (techniqueId: string, targetPurifyAspect: string | null) => void;
export type SetPaperDollModeSender = (techniqueMode: boolean) => void;
export type SetTechniquePathSender = (points: PathPoint[], customName: string | null) => Promise<TechniquePathAnalysis | null>;
export type ClearTechniquePathSender = () => void;
export type FetchBlueprintsSender = () => Promise<TechniqueBlueprint[]>;
export type DeleteTechniqueSender = (techniqueId: string) => void;
export type OpenStateChangedCallback = (isOpen: boolean) => void;

interface TrailSample {
    angle: number;
    radius: number;
}

interface CoreHitCircle {
    coreId: string;
    x: number;
    y: number;
    r: number;
}

/**
 * Interactive Character Paper Doll window supporting TWO uncluttered modes via header toggle:
 * 1) Cycling Mode: Circulatory rings, vertical Pressure bar, persistent CW/CCW direction, pattern Breath tempos.
 * 2) Techniques Mode: Freehand path drawing (or personalized starter blueprints) on the Paper Doll for
 *    Striker, Enforcer (Legs/Arms/FullBody), Forger (Blade/Shield/Orb), and Ruler (requires ambient aura!),
 *    then weaving Madra along the drawn path using the exact same cycling buttons.
 */
export class CharacterPaperDollWindow {
    private readonly els: CharacterWindowElements;
    private readonly ctx: CanvasRenderingContext2D;
    private readonly onSendControl: CyclingControlSender;
    private readonly onToggleDirection: ToggleDirectionSender;
    private readonly onBreathPulse: BreathPulseSender;
    private readonly onStopManual: StopManualCyclingSender;
    private readonly onSelectCore: SelectCoreSender;
    private readonly onSplitCore: SplitCoreSender;
    private readonly onSelectCyclingTechnique: SelectCyclingTechniqueSender;
    private readonly onSetPaperDollMode: SetPaperDollModeSender;
    private readonly onSetTechniquePath: SetTechniquePathSender;
    private readonly onClearTechniquePath: ClearTechniquePathSender;
    private readonly onFetchBlueprints: FetchBlueprintsSender;
    private readonly onDeleteTechnique: DeleteTechniqueSender;
    private readonly onOpenStateChanged: OpenStateChangedCallback;

    private isOpen = false;
    private isTechniqueMode = false;
    private characterName = "---";
    private characterStage = "Foundation";
    private coreSnapshot: PlayerCoreSnapshot | null = null;
    private activeGuide = "Balanced";

    // Smooth client-side render interpolation between server ticks
    private renderAngle = 0;
    private renderRadius = 0.52;
    private renderPressure = 0;
    private renderBreathPhase = 0;
    private renderBreathBpm = 56;
    private currentFlowDirection = 1;
    /** Technique mode: false = weave first-made→last-made; true = last-made→first-made. */
    private pathOrderReversed = false;
    private lastFrameMs = 0;
    private rafId: number | null = null;
    private readonly trail: TrailSample[] = [];
    private coreHitCircles: CoreHitCircle[] = [];
    private breathFlashAlpha = 0;
    private breathFlashColor = "34, 197, 94";

    // Technique drawing & personalized blueprints state
    private drawnPath: PathPoint[] = [];
    private isDrawingStroke = false;
    private drawPointerId: number | null = null;
    private drawMovedEnough = false;
    private backdropPointerId: number | null = null;
    private blueprints: TechniqueBlueprint[] = [];
    private selectedBlueprint: TechniqueBlueprint | null = null;
    private lastRenderedTechKey = "";
    private lastBlueprintCoreKey = "";
    private lastActiveCoreId = "";
    private isFetchingBlueprints = false;
    private lastEmptyBlueprintAttemptMs = 0;

    // Multi-touch + keyboard control state
    private readonly activePointers = new Map<number, string>();
    private readonly heldKeys = new Set<string>();
    private lastSentPressure = false;
    private lastSentRadial = 0;

    constructor(
        els: CharacterWindowElements,
        onSendControl: CyclingControlSender,
        onToggleDirection: ToggleDirectionSender,
        onBreathPulse: BreathPulseSender,
        onStopManual: StopManualCyclingSender,
        onSelectCore: SelectCoreSender,
        onSplitCore: SplitCoreSender,
        onSelectCyclingTechnique: SelectCyclingTechniqueSender,
        onSetPaperDollMode: SetPaperDollModeSender,
        onSetTechniquePath: SetTechniquePathSender,
        onClearTechniquePath: ClearTechniquePathSender,
        onFetchBlueprints: FetchBlueprintsSender,
        onDeleteTechnique: DeleteTechniqueSender,
        onOpenStateChanged: OpenStateChangedCallback
    ) {
        this.els = els;
        const ctx = els.canvas.getContext("2d");
        if (!ctx) {
            throw new Error("Unable to acquire 2D canvas context for Character Paper Doll.");
        }
        this.ctx = ctx;
        this.onSendControl = onSendControl;
        this.onToggleDirection = onToggleDirection;
        this.onBreathPulse = onBreathPulse;
        this.onStopManual = onStopManual;
        this.onSelectCore = onSelectCore;
        this.onSplitCore = onSplitCore;
        this.onSelectCyclingTechnique = onSelectCyclingTechnique;
        this.onSetPaperDollMode = onSetPaperDollMode;
        this.onSetTechniquePath = onSetTechniquePath;
        this.onClearTechniquePath = onClearTechniquePath;
        this.onFetchBlueprints = onFetchBlueprints;
        this.onDeleteTechnique = onDeleteTechnique;
        this.onOpenStateChanged = onOpenStateChanged;

        this.bindStaticListeners();
    }

    public get opened(): boolean {
        return this.isOpen;
    }

    public setCharacterIdentity(name: string, stage: string): void {
        this.characterName = name;
        this.characterStage = stage;
        this.els.titleName.textContent = name;
        this.els.titleStage.textContent = stage;
    }

    /**
     * Filters cycling technique dropdown to Balanced + NPC-taught methods.
     * Admins keep the full list for tooling.
     */
    public setDiscoveredKnowledge(discoveredCyclingIdsJson: string, isAdmin: boolean): void {
        let known = new Set<string>(["Balanced", "Focus"]);
        try {
            const parsed = JSON.parse(discoveredCyclingIdsJson || "[]") as string[];
            for (const id of parsed) {
                if (id) {
                    known.add(id);
                }
            }
        } catch {
            // ignore malformed
        }
        if (isAdmin) {
            known = new Set(
                Array.from(this.els.guideSelect.options).map((o) => o.value).filter(Boolean)
            );
            known.add("Focus");
        }

        const current = this.els.guideSelect.value;
        for (const opt of Array.from(this.els.guideSelect.options)) {
            const show = isAdmin || known.has(opt.value);
            opt.hidden = !show;
            opt.disabled = !show;
        }
        if (!known.has(current)) {
            this.els.guideSelect.value = "Balanced";
            this.activeGuide = "Balanced";
        }
    }

    public open(): void {
        if (this.isOpen) {
            return;
        }
        this.isOpen = true;
        this.els.modal.classList.remove("hidden");
        this.onOpenStateChanged(true);
        this.resizeCanvas();
        if (this.coreSnapshot?.activeCyclingTechnique && PATTERN_GUIDES[this.coreSnapshot.activeCyclingTechnique]) {
            this.activeGuide = this.coreSnapshot.activeCyclingTechnique;
            this.els.guideSelect.value = this.activeGuide;
        }
        this.updateGuideHint();
        this.updateDirectionButton();
        this.syncModeUi();
        this.els.burnBanner.classList.toggle("hidden", !(this.coreSnapshot?.isBurned));
        this.onSetPaperDollMode(this.isTechniqueMode);
        if (this.isTechniqueMode) {
            void this.refreshBlueprints(true);
        }
        this.lastFrameMs = performance.now();
        this.rafId = requestAnimationFrame(this.frameLoop);
        window.addEventListener("keydown", this.handleKeyDown);
        window.addEventListener("keyup", this.handleKeyUp);
        window.addEventListener("resize", this.resizeCanvas);
        window.addEventListener("blur", this.handleWindowBlur);
    }

    public close(): void {
        if (!this.isOpen) {
            return;
        }
        this.isOpen = false;
        this.isDrawingStroke = false;
        this.drawPointerId = null;
        this.els.modal.classList.add("hidden");
        if (this.rafId !== null) {
            cancelAnimationFrame(this.rafId);
            this.rafId = null;
        }
        this.activePointers.clear();
        this.heldKeys.clear();
        this.updateButtonHighlights(false, 0);
        this.lastSentPressure = false;
        this.lastSentRadial = 0;
        this.onStopManual();
        this.onOpenStateChanged(false);

        window.removeEventListener("keydown", this.handleKeyDown);
        window.removeEventListener("keyup", this.handleKeyUp);
        window.removeEventListener("resize", this.resizeCanvas);
        window.removeEventListener("blur", this.handleWindowBlur);
    }

    /**
     * Called after SignalR auto-reconnects and re-enters the world so the modal's active mode
     * and starter blueprint dropdown immediately resync with the server.
     */
    public syncAfterReconnect(): void {
        this.lastBlueprintCoreKey = "";
        this.lastEmptyBlueprintAttemptMs = 0;
        if (this.isOpen) {
            this.onSetPaperDollMode(this.isTechniqueMode);
            if (this.isTechniqueMode) {
                void this.refreshBlueprints(true);
            }
        }
    }

    public toggle(): void {
        if (this.isOpen) {
            this.close();
        } else {
            this.open();
        }
    }

    public applyCoreSnapshot(core: PlayerCoreSnapshot | null, stage?: string): void {
        this.coreSnapshot = core;
        if (stage) {
            this.characterStage = stage;
            this.els.titleStage.textContent = stage;
        }
        if (!core) {
            this.els.burnBanner.classList.add("hidden");
            return;
        }

        const aspectLabel = core.aspectSummary || core.coreAspect;
        this.els.titleAspect.textContent = core.aspectPotency < 99
            ? `${core.activeCoreName}: ${aspectLabel} (${Math.round(core.aspectPotency)}%)`
            : `${core.activeCoreName}: ${aspectLabel}`;

        this.els.splitCoreButton.classList.toggle("hidden", !core.canSplitCore);
        const keepPct = Math.round(core.coreSplitRetentionRatio * 100);
        this.els.splitCoreButton.textContent = `Split Core (${keepPct}/${keepPct})`;

        this.els.madraMiniLabel.textContent = `${core.madraCurrent.toFixed(0)} / ${core.madraMax.toFixed(1)}`;
        this.els.densityMiniLabel.textContent = `${core.coreDensityStagePercent.toFixed(0)}%`;
        this.els.strainMiniLabel.textContent = core.isBurned ? "BURN!" : `${core.channelStrain.toFixed(0)}%`;
        this.els.regenMiniLabel.textContent = `${core.madraRegenRate.toFixed(3)}/s`;
        this.els.burnBanner.classList.toggle("hidden", !core.isBurned);

        if (this.lastActiveCoreId && core.activeCoreId && core.activeCoreId !== this.lastActiveCoreId) {
            // Switching split cores clears any half-drawn path from the previous core.
            this.drawnPath = [];
            this.pathOrderReversed = false;
            this.els.techNameInput.value = "";
            this.updateDirectionButton();
        }
        this.lastActiveCoreId = core.activeCoreId || "";
        this.els.techBoundHeading.textContent = `${core.activeCoreName} Techniques (Cast in World with 1–8)`;

        const blueprintKey = `${core.activeCoreId}:${core.aspectSummary || core.coreAspect}`;
        if (this.isTechniqueMode && this.isOpen && !this.isFetchingBlueprints) {
            const needsRefresh =
                blueprintKey !== this.lastBlueprintCoreKey ||
                (this.blueprints.length === 0 && performance.now() - this.lastEmptyBlueprintAttemptMs >= 1200);
            if (needsRefresh) {
                void this.refreshBlueprints();
            }
        }

        // Sync bound techniques list whenever active core, count, or mastery changes
        this.renderBoundTechniquesList(core.activeCoreId, core.activeCoreName, core.techniques ?? []);

        if (this.isTechniqueMode && core.techniqueWeave) {
            const tw = core.techniqueWeave;
            this.renderPressure = tw.pressureLevel;
            this.renderBreathPhase = tw.breathPhase;
            this.renderBreathBpm = tw.breathBpm > 0 ? tw.breathBpm : 50;
            this.currentFlowDirection = tw.flowDirection < 0 ? -1 : 1;

            const secPerBeat = (60 / Math.max(10, this.renderBreathBpm)).toFixed(1);
            this.els.breathBpmLabel.textContent = `${Math.round(this.renderBreathBpm)} BPM (${secPerBeat}s) • Space`;
            this.updateDirectionButton();
            this.updatePressureGauge(tw.pressureLevel, tw.targetPressureMin, tw.targetPressureMax);

            const subTag = tw.enforcerTarget !== "None"
                ? ` (${tw.enforcerTarget})`
                : tw.forgerShape !== "None"
                    ? ` (${tw.forgerShape})`
                    : tw.requiresAmbientAura
                        ? (tw.compatibleAuraAvailable ? " (Aura ✓)" : " (No Aura!)")
                        : "";
            this.els.techClassifiedLabel.textContent = tw.hasValidPath
                ? `[${tw.resolvedAspect}] ${tw.classifiedType}${subTag}: ${tw.suggestedName}`
                : "Draw a Path on the Paper Doll";
            this.els.techResonanceBadge.textContent = tw.hasValidPath
                ? `Fit ${Math.round(tw.resonanceFit)}% • ${tw.estimatedMadraCost.toFixed(0)} M`
                : "Fit: --%";
            this.els.techWeaveFill.style.width = `${Math.round(tw.weaveProgress * 100)}%`;
            this.els.techStatusText.textContent = tw.statusMessage;
            this.els.techWeaveCard.classList.toggle("blocked", tw.isBlockedByAura);
            return;
        }

        const flow = core.cyclingFlow;
        if (flow) {
            this.renderAngle = flow.streamAngle;
            this.renderRadius = flow.streamRadius;
            this.renderPressure = flow.pressureLevel;
            this.renderBreathPhase = flow.breathPhase;
            this.renderBreathBpm = flow.breathBpm > 0 ? flow.breathBpm : 56;
            this.currentFlowDirection = flow.flowDirection < 0 ? -1 : 1;

            const guideDef = PATTERN_GUIDES[flow.detectedPattern];
            this.els.detectedPatternLabel.textContent = guideDef ? guideDef.label : flow.detectedPattern;
            this.els.flowQualityLabel.textContent = `${Math.round(flow.flowQuality * 100)}%`;
            this.els.breathRatingLabel.textContent =
                `${flow.lastBreathRating} (${Math.round(flow.breathSyncScore * 100)}%)`;
            const secPerBeat = (60 / Math.max(10, this.renderBreathBpm)).toFixed(1);
            this.els.breathBpmLabel.textContent = `${Math.round(this.renderBreathBpm)} BPM (${secPerBeat}s) • Space`;
            this.els.loopsLabel.textContent = flow.completedLoops.toString();

            const showPurifier = this.activeGuide === "RefiningFilter" || flow.detectedPattern === "RefiningFilter";
            this.els.purifyAspectSelect.classList.toggle("hidden", !showPurifier);
            if (showPurifier && core.targetPurifyAspect && document.activeElement !== this.els.purifyAspectSelect) {
                this.els.purifyAspectSelect.value = core.targetPurifyAspect;
            }

            this.updateDirectionButton();
            this.updatePressureGauge(flow.pressureLevel, flow.targetPressureMin, flow.targetPressureMax);
        }
    }

    public syncDirectionFeedback(flow: CyclingFlowSnapshot | null): void {
        if (!flow) return;
        if (!this.isTechniqueMode) {
            this.currentFlowDirection = flow.flowDirection < 0 ? -1 : 1;
            this.updateDirectionButton();
        }
    }

    public flashBreathFeedback(flow: CyclingFlowSnapshot | null): void {
        const rating = this.isTechniqueMode
            ? (this.coreSnapshot?.techniqueWeave?.lastBreathRating ?? "Good")
            : (flow?.lastBreathRating ?? "Good");
        this.breathFlashAlpha = 1.0;
        if (rating === "Perfect!") {
            this.breathFlashColor = "34, 197, 94";
        } else if (rating === "Good") {
            this.breathFlashColor = "56, 189, 248";
        } else {
            this.breathFlashColor = "239, 68, 68";
        }
        if (flow && !this.isTechniqueMode) {
            this.els.breathRatingLabel.textContent =
                `${flow.lastBreathRating} (${Math.round(flow.breathSyncScore * 100)}%)`;
        }
    }

    private setMode(techniqueMode: boolean): void {
        if (this.isTechniqueMode === techniqueMode) {
            return;
        }
        this.isTechniqueMode = techniqueMode;
        this.isDrawingStroke = false;
        this.drawPointerId = null;
        this.activePointers.clear();
        this.heldKeys.clear();
        this.lastSentPressure = false;
        this.lastSentRadial = 0;
        this.updateButtonHighlights(false, 0);
        this.syncModeUi();
        this.onSetPaperDollMode(techniqueMode);

        if (techniqueMode) {
            void this.refreshBlueprints(true);
        }
    }

    private syncModeUi(): void {
        this.els.btnModeCycling.classList.toggle("active", !this.isTechniqueMode);
        this.els.btnModeCycling.setAttribute("aria-selected", (!this.isTechniqueMode).toString());
        this.els.btnModeTechniques.classList.toggle("active", this.isTechniqueMode);
        this.els.btnModeTechniques.setAttribute("aria-selected", this.isTechniqueMode.toString());

        this.els.cyclingModePanel.classList.toggle("hidden", this.isTechniqueMode);
        this.els.techniqueModePanel.classList.toggle("hidden", !this.isTechniqueMode);

        this.els.paperDollTip.textContent = this.isTechniqueMode
            ? "Tap a core to switch • Drag elsewhere to draw a Madra path • Hold Pressure + Breath to weave"
            : "Tap a core to switch • Feather Pressure in the green band";
        this.els.canvas.classList.toggle("drawing-mode", this.isTechniqueMode);
        this.updateDirectionButton();
    }

    private async refreshBlueprints(force = false): Promise<void> {
        if (this.isFetchingBlueprints && !force) {
            return;
        }
        this.isFetchingBlueprints = true;
        try {
            const list = await this.onFetchBlueprints();
            this.blueprints = list;
            if (list.length > 0) {
                this.lastBlueprintCoreKey = `${this.coreSnapshot?.activeCoreId ?? ""}:${this.coreSnapshot?.aspectSummary || this.coreSnapshot?.coreAspect || ""}`;
                this.lastEmptyBlueprintAttemptMs = 0;
            } else {
                this.lastBlueprintCoreKey = "";
                this.lastEmptyBlueprintAttemptMs = performance.now();
            }

            const prevId = this.selectedBlueprint?.id ?? "";
            this.els.techBlueprintSelect.innerHTML = "";
            if (list.length === 0) {
                const emptyOpt = document.createElement("option");
                emptyOpt.value = "";
                emptyOpt.textContent = "Loading starter patterns...";
                this.els.techBlueprintSelect.appendChild(emptyOpt);
                this.selectedBlueprint = null;
                this.els.techBlueprintDesc.textContent = "Waiting for realm session to load starter patterns...";
                return;
            }

            for (const bp of list) {
                const opt = document.createElement("option");
                opt.value = bp.id;
                const sub = bp.enforcerTarget !== "None"
                    ? `/${bp.enforcerTarget}`
                    : bp.forgerShape !== "None"
                        ? `/${bp.forgerShape}`
                        : "";
                opt.textContent = `[${bp.aspect}] ${bp.name} (${bp.techniqueType}${sub})`;
                this.els.techBlueprintSelect.appendChild(opt);
            }

            const chosen = list.find((b) => b.id === prevId) ?? list[0] ?? null;
            this.selectedBlueprint = chosen;
            if (chosen) {
                this.els.techBlueprintSelect.value = chosen.id;
                this.els.techBlueprintDesc.textContent = chosen.description;
            }
        } catch {
            this.lastBlueprintCoreKey = "";
            this.lastEmptyBlueprintAttemptMs = performance.now();
        } finally {
            this.isFetchingBlueprints = false;
        }
    }

    private renderBoundTechniquesList(
        activeCoreId: string,
        activeCoreName: string,
        techniques: PlayerTechniqueSummarySnapshot[]
    ): void {
        const key = `${activeCoreId}|` + techniques.map((t) => `${t.id}:${t.bindingMastery}:${t.resonanceScore}`).join("|");
        if (key === this.lastRenderedTechKey) {
            return;
        }
        this.lastRenderedTechKey = key;
        this.els.techBoundList.innerHTML = "";

        if (techniques.length === 0) {
            const empty = document.createElement("span");
            empty.className = "guide-hint";
            empty.textContent = `No techniques bound to ${activeCoreName} yet—draw a path and weave to 100%!`;
            this.els.techBoundList.appendChild(empty);
            return;
        }

        techniques.forEach((tech, idx) => {
            const row = document.createElement("div");
            row.className = "tech-bound-item";

            const info = document.createElement("div");
            info.className = "tech-bound-info";
            const title = document.createElement("strong");
            title.textContent = `[${idx + 1}] ${tech.name}`;
            const sub = document.createElement("small");
            const detail = tech.enforcerTarget !== "None"
                ? tech.enforcerTarget
                : tech.forgerShape !== "None"
                    ? tech.forgerShape
                    : tech.techniqueType;
            sub.textContent = `${tech.aspect} • ${tech.techniqueType} (${detail}) • Mastery ${Math.round(tech.bindingMastery)}%`;
            info.appendChild(title);
            info.appendChild(sub);

            const actions = document.createElement("div");
            actions.className = "tech-bound-actions";

            const practiceBtn = document.createElement("button");
            practiceBtn.type = "button";
            practiceBtn.className = "btn-secondary btn-compact";
            practiceBtn.textContent = "Practice";
            practiceBtn.title = "Load this bound path onto the Paper Doll to deepen Mastery";
            practiceBtn.addEventListener("click", () => {
                try {
                    const parsed = JSON.parse(tech.pathPointsJson) as PathPoint[];
                    if (Array.isArray(parsed) && parsed.length > 0) {
                        this.drawnPath = parsed;
                        this.pathOrderReversed = false;
                        this.updateDirectionButton();
                        this.els.techNameInput.value = tech.name;
                        void this.onSetTechniquePath(parsed, tech.name);
                    }
                } catch {
                    // Ignore malformed path JSON.
                }
            });

            const delBtn = document.createElement("button");
            delBtn.type = "button";
            delBtn.className = "btn-danger btn-compact";
            delBtn.textContent = "×";
            delBtn.title = `Unbind ${tech.name}`;
            delBtn.addEventListener("click", () => this.onDeleteTechnique(tech.id));

            actions.appendChild(practiceBtn);
            actions.appendChild(delBtn);

            row.appendChild(info);
            row.appendChild(actions);
            this.els.techBoundList.appendChild(row);
        });
    }

    private bindStaticListeners(): void {
        this.els.closeButton.addEventListener("click", () => this.close());
        // Close only on a clean backdrop tap — not when the finger scrolled the modal.
        this.els.modal.addEventListener("pointerdown", (e) => {
            this.backdropPointerId = e.target === this.els.modal ? e.pointerId : null;
        });
        this.els.modal.addEventListener("pointerup", (e) => {
            if (this.backdropPointerId !== null &&
                e.pointerId === this.backdropPointerId &&
                e.target === this.els.modal) {
                this.close();
            }
            this.backdropPointerId = null;
        });
        this.els.modal.addEventListener("pointercancel", () => {
            this.backdropPointerId = null;
        });

        this.els.btnModeCycling.addEventListener("click", () => this.setMode(false));
        this.els.btnModeTechniques.addEventListener("click", () => this.setMode(true));

        this.els.splitCoreButton.addEventListener("click", () => {
            const core = this.coreSnapshot;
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
        });

        const handleTechniqueChange = () => {
            this.activeGuide = this.els.guideSelect.value;
            this.updateGuideHint();
            const isPurifier = this.activeGuide === "RefiningFilter";
            this.els.purifyAspectSelect.classList.toggle("hidden", !isPurifier);

            const def = PATTERN_GUIDES[this.activeGuide];
            if (def) {
                this.renderBreathBpm = def.baseBpm;
                const secPerBeat = (60 / def.baseBpm).toFixed(1);
                this.els.breathBpmLabel.textContent = `${def.baseBpm} BPM (${secPerBeat}s) • Space`;
                this.updatePressureGauge(this.renderPressure, def.targetPressureMin, def.targetPressureMax);
                // Match circulatory spin to the technique's preferred rotation (e.g. Ravenous CCW straw pull).
                if (this.currentFlowDirection !== def.direction) {
                    this.currentFlowDirection = def.direction;
                    this.updateDirectionButton();
                    this.onSendControl(this.lastSentPressure, def.direction, this.lastSentRadial);
                }
            }

            const targetAspect = isPurifier ? this.els.purifyAspectSelect.value : null;
            this.onSelectCyclingTechnique(this.activeGuide, targetAspect);
        };

        this.els.guideSelect.addEventListener("change", handleTechniqueChange);
        this.els.purifyAspectSelect.addEventListener("change", handleTechniqueChange);

        this.els.btnClearTechPath.addEventListener("click", () => {
            this.drawnPath = [];
            this.pathOrderReversed = false;
            this.updateDirectionButton();
            this.els.techNameInput.value = "";
            this.onClearTechniquePath();
        });

        this.els.techBlueprintSelect.addEventListener("change", () => {
            const id = this.els.techBlueprintSelect.value;
            this.selectedBlueprint = this.blueprints.find((b) => b.id === id) ?? null;
            this.els.techBlueprintDesc.textContent = this.selectedBlueprint?.description ?? "";
        });

        this.els.btnLoadBlueprint.addEventListener("click", () => {
            if (!this.selectedBlueprint) return;
            this.drawnPath = [...this.selectedBlueprint.canonicalPoints];
            this.pathOrderReversed = false;
            this.updateDirectionButton();
            this.els.techNameInput.value = this.selectedBlueprint.name;
            void this.onSetTechniquePath(this.drawnPath, this.selectedBlueprint.name);
        });

        // Paper Doll Canvas interactions:
        // - Both modes: tap a core orb to switch split cores
        // - Techniques mode only: drag elsewhere to draw a Madra path
        this.els.canvas.addEventListener("pointerdown", (e) => {
            const rect = this.els.canvas.getBoundingClientRect();
            const x = e.clientX - rect.left;
            const y = e.clientY - rect.top;
            for (const hit of this.coreHitCircles) {
                if (!hit.coreId) {
                    continue;
                }
                const dx = x - hit.x;
                const dy = y - hit.y;
                if (dx * dx + dy * dy <= hit.r * hit.r) {
                    e.preventDefault();
                    this.onSelectCore(hit.coreId);
                    return;
                }
            }

            if (!this.isTechniqueMode) {
                return;
            }

            e.preventDefault();
            this.els.canvas.setPointerCapture?.(e.pointerId);
            this.isDrawingStroke = true;
            this.drawMovedEnough = false;
            this.drawPointerId = e.pointerId;
            // Clear any old blueprint name when freehand-drawing a brand new path
            if (this.selectedBlueprint && this.els.techNameInput.value.trim() === this.selectedBlueprint.name) {
                this.els.techNameInput.value = "";
            }
            this.drawnPath = [this.clientToNormalizedPoint(e.clientX, e.clientY)];
            this.pathOrderReversed = false;
            this.updateDirectionButton();
        });

        this.els.canvas.addEventListener("pointermove", (e) => {
            if (!this.isTechniqueMode || !this.isDrawingStroke || e.pointerId !== this.drawPointerId) {
                return;
            }
            e.preventDefault();
            const pt = this.clientToNormalizedPoint(e.clientX, e.clientY);
            const prev = this.drawnPath[this.drawnPath.length - 1];
            const dist = prev ? Math.hypot(pt.x - prev.x, pt.y - prev.y) : 0;
            if (dist >= 0.04) {
                this.drawMovedEnough = true;
                // Allow long intricate strokes (like Ruler sigils) without truncating mid-drag;
                // we resample evenly along the full arc length down to <=128 points on release.
                if (this.drawnPath.length < 640) {
                    this.drawnPath.push(pt);
                }
            }
        });

        const finishDrawStroke = (e: PointerEvent) => {
            if (!this.isDrawingStroke || e.pointerId !== this.drawPointerId) {
                return;
            }
            this.isDrawingStroke = false;
            this.drawPointerId = null;
            // Ignore accidental taps / scroll bumps that never really dragged a path.
            if (this.drawMovedEnough && this.drawnPath.length >= 2) {
                this.drawnPath = this.resamplePathByArcLength(this.drawnPath, 128);
                const customName = this.els.techNameInput.value.trim() || null;
                void this.onSetTechniquePath(this.drawnPath, customName);
            } else {
                this.drawnPath = [];
            }
            this.drawMovedEnough = false;
        };

        this.els.canvas.addEventListener("pointerup", finishDrawStroke);
        this.els.canvas.addEventListener("pointercancel", finishDrawStroke);
        this.els.canvas.addEventListener("lostpointercapture", finishDrawStroke);

        const bindHoldButton = (btn: HTMLButtonElement, controlName: string) => {
            btn.addEventListener("pointerdown", (e) => {
                e.preventDefault();
                btn.setPointerCapture?.(e.pointerId);
                this.activePointers.set(e.pointerId, controlName);
                this.emitCombinedControl();
            });
            const release = (e: PointerEvent) => {
                if (this.activePointers.delete(e.pointerId)) {
                    this.emitCombinedControl();
                }
            };
            btn.addEventListener("pointerup", release);
            btn.addEventListener("pointercancel", release);
            btn.addEventListener("lostpointercapture", release);
        };

        bindHoldButton(this.els.btnPressure, "pressure");
        bindHoldButton(this.els.btnExpand, "expand");
        bindHoldButton(this.els.btnContract, "contract");

        this.els.btnToggleDir.addEventListener("pointerdown", (e) => {
            e.preventDefault();
            if (this.isTechniqueMode) {
                this.flipTechniquePathOrder();
                return;
            }
            this.currentFlowDirection = -this.currentFlowDirection;
            this.updateDirectionButton();
            this.onToggleDirection();
        });

        this.els.btnBreath.addEventListener("pointerdown", (e) => {
            e.preventDefault();
            this.els.btnBreath.classList.add("active");
            this.onBreathPulse();
            window.setTimeout(() => this.els.btnBreath.classList.remove("active"), 130);
        });
    }

    private resamplePathByArcLength(pts: PathPoint[], maxPoints: number): PathPoint[] {
        if (pts.length <= maxPoints || maxPoints < 2) {
            return pts;
        }

        const cumLen: number[] = new Array(pts.length);
        cumLen[0] = 0;
        let totalLen = 0;
        for (let i = 1; i < pts.length; i++) {
            totalLen += Math.hypot(pts[i].x - pts[i - 1].x, pts[i].y - pts[i - 1].y);
            cumLen[i] = totalLen;
        }

        if (totalLen <= 0.0001) {
            return pts.slice(0, maxPoints);
        }

        const resampled: PathPoint[] = [pts[0]];
        let seg = 1;
        for (let i = 1; i < maxPoints - 1; i++) {
            const target = (i / (maxPoints - 1)) * totalLen;
            while (seg < pts.length - 1 && cumLen[seg] < target) {
                seg++;
            }
            const prevDist = cumLen[seg - 1];
            const segLen = Math.max(0.00001, cumLen[seg] - prevDist);
            const t = Math.max(0, Math.min(1, (target - prevDist) / segLen));
            const a = pts[seg - 1];
            const b = pts[seg];
            resampled.push({
                x: Math.round((a.x + (b.x - a.x) * t) * 1000) / 1000,
                y: Math.round((a.y + (b.y - a.y) * t) * 1000) / 1000
            });
        }
        resampled.push(pts[pts.length - 1]);
        return resampled;
    }

    private clientToNormalizedPoint(clientX: number, clientY: number): PathPoint {
        const rect = this.els.canvas.getBoundingClientRect();
        const w = Math.max(170, rect.width);
        const h = Math.max(210, rect.height);
        const cx = w * 0.5;
        const cy = h * 0.52;
        const maxOrbitR = Math.min(w * 0.43, h * 0.38);

        const nx = (clientX - rect.left - cx) / Math.max(1, maxOrbitR);
        const ny = (clientY - rect.top - cy) / Math.max(1, maxOrbitR);
        return {
            x: Math.round(Math.max(-1.18, Math.min(1.18, nx)) * 1000) / 1000,
            y: Math.round(Math.max(-1.18, Math.min(1.18, ny)) * 1000) / 1000
        };
    }

    private updateGuideHint(): void {
        const def = PATTERN_GUIDES[this.activeGuide] ?? PATTERN_GUIDES.Balanced;
        this.els.guideHint.textContent = def.hint;
        const isPurifier = this.activeGuide === "RefiningFilter" || this.coreSnapshot?.cyclingFlow?.detectedPattern === "RefiningFilter";
        this.els.purifyAspectSelect.classList.toggle("hidden", !isPurifier);
    }

    private updateDirectionButton(): void {
        if (this.isTechniqueMode) {
            this.els.dirLabel.textContent = this.pathOrderReversed
                ? "R • Last→1st"
                : "R • 1st→Last";
            this.els.btnToggleDir.classList.toggle("ccw", this.pathOrderReversed);
            this.els.btnToggleDir.title = "Flip path order: first-made ↔ last-made (R)";
            return;
        }

        const isCcw = this.currentFlowDirection < 0;
        this.els.dirLabel.textContent = isCcw ? "R • CCW ↺" : "R • CW ↻";
        this.els.btnToggleDir.classList.toggle("ccw", isCcw);
        this.els.btnToggleDir.title = "Flip flow direction CW/CCW (R)";
    }

    private flipTechniquePathOrder(): void {
        if (this.drawnPath.length < 2) {
            this.currentFlowDirection = -this.currentFlowDirection;
            this.updateDirectionButton();
            this.onToggleDirection();
            return;
        }

        this.drawnPath = [...this.drawnPath].reverse();
        this.pathOrderReversed = !this.pathOrderReversed;
        this.currentFlowDirection = -this.currentFlowDirection;
        this.updateDirectionButton();
        this.onToggleDirection();
    }

    private updatePressureGauge(level: number, targetMin: number, targetMax: number): void {
        const pct = Math.min(100, Math.max(0, level * 100));
        const minPct = Math.min(100, Math.max(0, targetMin * 100));
        const maxPct = Math.min(100, Math.max(minPct, targetMax * 100));

        this.els.pressureZone.style.bottom = `${minPct.toFixed(1)}%`;
        this.els.pressureZone.style.height = `${Math.max(4, maxPct - minPct).toFixed(1)}%`;
        this.els.pressureFill.style.height = `${pct.toFixed(1)}%`;
        this.els.pressurePctLabel.textContent = `${Math.round(pct)}%`;

        const inZone = level >= targetMin && level <= targetMax;
        const overZone = level > targetMax;
        this.els.pressureFill.classList.toggle("in-zone", inZone);
        this.els.pressureFill.classList.toggle("over-zone", overZone);
    }

    private readonly handleKeyDown = (event: KeyboardEvent): void => {
        if (!this.isOpen) return;
        const target = event.target as HTMLElement | null;
        if (target && (target.tagName === "INPUT" || target.tagName === "TEXTAREA" || target.tagName === "SELECT")) {
            return;
        }

        if (event.key === "Escape" || event.key.toLowerCase() === "c") {
            event.preventDefault();
            this.close();
            return;
        }

        if (event.code === "Space") {
            event.preventDefault();
            if (!event.repeat) {
                this.els.btnBreath.classList.add("active");
                this.onBreathPulse();
            }
            return;
        }

        const k = event.key.toLowerCase();
        if (k === "r" && !event.repeat) {
            event.preventDefault();
            if (this.isTechniqueMode) {
                this.flipTechniquePathOrder();
                return;
            }
            this.currentFlowDirection = -this.currentFlowDirection;
            this.updateDirectionButton();
            this.onToggleDirection();
            return;
        }

        if ((k === "a" || k === "arrowleft") && !event.repeat) {
            event.preventDefault();
            if (this.currentFlowDirection !== -1) {
                this.currentFlowDirection = -1;
                this.updateDirectionButton();
                this.onSendControl(this.lastSentPressure, -1, this.lastSentRadial);
            }
            return;
        }
        if ((k === "d" || k === "arrowright") && !event.repeat) {
            event.preventDefault();
            if (this.currentFlowDirection !== 1) {
                this.currentFlowDirection = 1;
                this.updateDirectionButton();
                this.onSendControl(this.lastSentPressure, 1, this.lastSentRadial);
            }
            return;
        }

        if (k === "w" || k === "q" || k === "e") {
            event.preventDefault();
            if (!this.heldKeys.has(k)) {
                this.heldKeys.add(k);
                this.emitCombinedControl();
            }
        }
    };

    private readonly handleKeyUp = (event: KeyboardEvent): void => {
        if (!this.isOpen) return;
        if (event.code === "Space") {
            this.els.btnBreath.classList.remove("active");
            return;
        }
        const k = event.key.toLowerCase();
        if (this.heldKeys.delete(k)) {
            this.emitCombinedControl();
        }
    };

    private readonly handleWindowBlur = (): void => {
        this.activePointers.clear();
        this.heldKeys.clear();
        this.isDrawingStroke = false;
        this.drawPointerId = null;
        this.emitCombinedControl();
    };

    private emitCombinedControl(): void {
        const pointerVals = new Set(this.activePointers.values());
        const pressure = pointerVals.has("pressure") || this.heldKeys.has("w");
        const expand = pointerVals.has("expand") || this.heldKeys.has("e");
        const contract = pointerVals.has("contract") || this.heldKeys.has("q");

        const radialDir = (expand ? 1 : 0) - (contract ? 1 : 0);
        this.updateButtonHighlights(pressure, radialDir);

        if (pressure !== this.lastSentPressure || radialDir !== this.lastSentRadial) {
            this.lastSentPressure = pressure;
            this.lastSentRadial = radialDir;
            this.onSendControl(pressure, this.currentFlowDirection, radialDir);
        }
    }

    private updateButtonHighlights(pressure: boolean, radialDir: number): void {
        this.els.btnPressure.classList.toggle("active", pressure);
        this.els.btnExpand.classList.toggle("active", radialDir > 0);
        this.els.btnContract.classList.toggle("active", radialDir < 0);
    }

    private readonly resizeCanvas = (): void => {
        if (!this.isOpen) return;
        const rect = this.els.canvas.getBoundingClientRect();
        const dpr = window.devicePixelRatio || 1;
        const w = Math.max(170, Math.floor(rect.width));
        const h = Math.max(210, Math.floor(rect.height));
        this.els.canvas.width = Math.floor(w * dpr);
        this.els.canvas.height = Math.floor(h * dpr);
        this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    };

    private readonly frameLoop = (now: number): void => {
        if (!this.isOpen) return;
        const dt = Math.min(0.05, Math.max(0, (now - this.lastFrameMs) / 1000));
        this.lastFrameMs = now;

        const flow = this.coreSnapshot?.cyclingFlow;
        const tw = this.coreSnapshot?.techniqueWeave;

        this.renderBreathPhase = (this.renderBreathPhase + dt * (this.renderBreathBpm / 60)) % 1;

        if (this.lastSentPressure) {
            this.renderPressure = Math.min(1, this.renderPressure + 0.62 * dt);
        } else {
            this.renderPressure = Math.max(0, this.renderPressure - 0.34 * dt);
        }

        if (this.isTechniqueMode && tw) {
            this.updatePressureGauge(this.renderPressure, tw.targetPressureMin, tw.targetPressureMax);
        } else if (flow) {
            this.renderAngle = (this.renderAngle + flow.angularVelocity * dt) % (Math.PI * 2);
            if (this.renderAngle < 0) this.renderAngle += Math.PI * 2;
            this.updatePressureGauge(this.renderPressure, flow.targetPressureMin, flow.targetPressureMax);
        }

        const beatProximity = 1 - Math.min(this.renderBreathPhase, 1 - this.renderBreathPhase) * 2;
        this.els.breathMeterFill.style.width = `${Math.round(beatProximity * 100)}%`;
        this.els.breathMeterFill.classList.toggle("on-beat", beatProximity >= 0.72);

        if (this.breathFlashAlpha > 0) {
            this.breathFlashAlpha = Math.max(0, this.breathFlashAlpha - dt * 2.6);
        }

        if (!this.isTechniqueMode && flow && (flow.isManualActive || Math.abs(flow.angularVelocity) > 0.1)) {
            this.trail.push({ angle: this.renderAngle, radius: this.renderRadius });
            if (this.trail.length > 34) {
                this.trail.shift();
            }
        } else if (this.trail.length > 0) {
            this.trail.shift();
        }

        this.drawPaperDoll();
        this.rafId = requestAnimationFrame(this.frameLoop);
    };

    private drawPaperDoll(): void {
        const ctx = this.ctx;
        const rect = this.els.canvas.getBoundingClientRect();
        const w = Math.max(170, rect.width);
        const h = Math.max(210, rect.height);
        const cx = w * 0.5;
        const cy = h * 0.52;
        const maxOrbitR = Math.min(w * 0.43, h * 0.38);

        ctx.clearRect(0, 0, w, h);

        const bgGrad = ctx.createRadialGradient(cx, cy, 10, cx, cy, maxOrbitR * 1.35);
        bgGrad.addColorStop(0, "rgba(24, 36, 52, 0.95)");
        bgGrad.addColorStop(1, "rgba(11, 17, 23, 0.98)");
        ctx.fillStyle = bgGrad;
        ctx.fillRect(0, 0, w, h);

        const core = this.coreSnapshot;
        const aspectRgb = ASPECT_RGB[core?.coreAspect ?? "Pure"] ?? ASPECT_RGB.Pure;
        const strainPct = core?.channelStrain ?? 0;
        const channelRgb = core?.isBurned || strainPct >= 85
            ? "239, 68, 68"
            : strainPct >= 55
                ? "245, 158, 11"
                : "56, 189, 248";

        this.drawBodySilhouette(ctx, cx, cy, maxOrbitR);
        this.drawCirculatoryNetwork(ctx, cx, cy, maxOrbitR, channelRgb, strainPct);

        if (this.isTechniqueMode) {
            this.drawBlueprintOverlay(ctx, cx, cy, maxOrbitR);
            this.drawBreathMetronome(ctx, cx, cy, maxOrbitR);
            this.drawCores(ctx, cx, cy, maxOrbitR, core?.cores ?? [], aspectRgb);
            this.drawPlayerTechniquePath(ctx, cx, cy, maxOrbitR, aspectRgb);
        } else {
            this.drawGuideTrack(ctx, cx, cy, maxOrbitR);
            this.drawBreathMetronome(ctx, cx, cy, maxOrbitR);
            this.drawCores(ctx, cx, cy, maxOrbitR, core?.cores ?? [], aspectRgb);
            this.drawMadraStream(ctx, cx, cy, maxOrbitR, aspectRgb);
        }
    }

    private drawBlueprintOverlay(ctx: CanvasRenderingContext2D, cx: number, cy: number, maxR: number): void {
        const bp = this.selectedBlueprint;
        const pts = bp?.canonicalPoints;
        if (!bp || !pts || pts.length < 2) return;

        const bpRgb = ASPECT_RGB[bp.aspect] ?? "250, 204, 21";

        ctx.save();
        ctx.setLineDash([5, 5]);
        ctx.strokeStyle = `rgba(${bpRgb}, 0.50)`;
        ctx.lineWidth = 2.2;
        ctx.lineCap = "round";
        ctx.lineJoin = "round";
        ctx.beginPath();
        ctx.moveTo(cx + pts[0].x * maxR, cy + pts[0].y * maxR);
        for (let i = 1; i < pts.length; i++) {
            ctx.lineTo(cx + pts[i].x * maxR, cy + pts[i].y * maxR);
        }
        ctx.stroke();

        // Start marker on personalized blueprint
        ctx.setLineDash([]);
        ctx.fillStyle = `rgba(${bpRgb}, 0.85)`;
        ctx.beginPath();
        ctx.arc(cx + pts[0].x * maxR, cy + pts[0].y * maxR, 4.5, 0, Math.PI * 2);
        ctx.fill();

        // End arrowhead on blueprint so direction is unmistakable
        const end = pts[pts.length - 1];
        const prev = pts[pts.length - 2];
        const angle = Math.atan2(end.y - prev.y, end.x - prev.x);
        const ex = cx + end.x * maxR;
        const ey = cy + end.y * maxR;
        ctx.beginPath();
        ctx.moveTo(ex + Math.cos(angle) * 6, ey + Math.sin(angle) * 6);
        ctx.lineTo(ex + Math.cos(angle + 2.5) * 5, ey + Math.sin(angle + 2.5) * 5);
        ctx.lineTo(ex + Math.cos(angle - 2.5) * 5, ey + Math.sin(angle - 2.5) * 5);
        ctx.closePath();
        ctx.fill();
        ctx.restore();
    }

    private drawPlayerTechniquePath(
        ctx: CanvasRenderingContext2D,
        cx: number,
        cy: number,
        maxR: number,
        aspectRgb: string
    ): void {
        const pts = this.drawnPath;
        if (pts.length < 2) return;

        const tw = this.coreSnapshot?.techniqueWeave;
        const progress = tw?.weaveProgress ?? 0;
        const isBlocked = tw?.isBlockedByAura ?? false;
        const resolvedRgb = tw?.hasValidPath && tw.resolvedAspect && ASPECT_RGB[tw.resolvedAspect]
            ? ASPECT_RGB[tw.resolvedAspect]
            : aspectRgb;
        const strokeRgb = isBlocked ? "239, 68, 68" : resolvedRgb;

        ctx.save();
        ctx.lineCap = "round";
        ctx.lineJoin = "round";

        // Base drawn path outline
        ctx.strokeStyle = `rgba(${strokeRgb}, 0.42)`;
        ctx.lineWidth = 4;
        ctx.beginPath();
        ctx.moveTo(cx + pts[0].x * maxR, cy + pts[0].y * maxR);
        for (let i = 1; i < pts.length; i++) {
            ctx.lineTo(cx + pts[i].x * maxR, cy + pts[i].y * maxR);
        }
        ctx.stroke();

        // Woven illuminated portion (0% -> weaveProgress)
        if (progress > 0.005) {
            const litCount = Math.max(2, Math.floor(pts.length * progress));
            ctx.strokeStyle = `rgba(${strokeRgb}, 0.95)`;
            ctx.lineWidth = 5.5;
            ctx.beginPath();
            ctx.moveTo(cx + pts[0].x * maxR, cy + pts[0].y * maxR);
            for (let i = 1; i < Math.min(pts.length, litCount); i++) {
                ctx.lineTo(cx + pts[i].x * maxR, cy + pts[i].y * maxR);
            }
            ctx.stroke();

            // Leading Madra pulse orb along the drawn path
            const headIdx = Math.min(pts.length - 1, Math.floor((pts.length - 1) * progress));
            const head = pts[headIdx];
            const hx = cx + head.x * maxR;
            const hy = cy + head.y * maxR;

            const glow = ctx.createRadialGradient(hx, hy, 1, hx, hy, 16);
            glow.addColorStop(0, "rgba(255, 255, 255, 0.96)");
            glow.addColorStop(0.45, `rgba(${strokeRgb}, 0.85)`);
            glow.addColorStop(1, `rgba(${strokeRgb}, 0)`);
            ctx.fillStyle = glow;
            ctx.beginPath();
            ctx.arc(hx, hy, 16, 0, Math.PI * 2);
            ctx.fill();
        }

        // End arrowhead showing flow direction
        const end = pts[pts.length - 1];
        const prev = pts[pts.length - 2];
        const angle = Math.atan2(end.y - prev.y, end.x - prev.x);
        const ex = cx + end.x * maxR;
        const ey = cy + end.y * maxR;
        ctx.fillStyle = `rgba(${strokeRgb}, 0.95)`;
        ctx.beginPath();
        ctx.moveTo(ex + Math.cos(angle) * 7, ey + Math.sin(angle) * 7);
        ctx.lineTo(ex + Math.cos(angle + 2.5) * 6, ey + Math.sin(angle + 2.5) * 6);
        ctx.lineTo(ex + Math.cos(angle - 2.5) * 6, ey + Math.sin(angle - 2.5) * 6);
        ctx.closePath();
        ctx.fill();

        ctx.restore();
    }

    private drawBodySilhouette(ctx: CanvasRenderingContext2D, cx: number, cy: number, scale: number): void {
        ctx.save();
        ctx.fillStyle = "rgba(148, 163, 184, 0.08)";
        ctx.strokeStyle = "rgba(148, 163, 184, 0.30)";
        ctx.lineWidth = 1.6;

        const headY = cy - scale * 0.98;
        const headR = scale * 0.21;
        ctx.beginPath();
        ctx.arc(cx, headY, headR, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();

        ctx.beginPath();
        ctx.moveTo(cx - scale * 0.11, headY + headR);
        ctx.lineTo(cx - scale * 0.48, cy - scale * 0.58);
        ctx.lineTo(cx - scale * 0.72, cy + scale * 0.14);
        ctx.lineTo(cx - scale * 0.56, cy + scale * 0.18);
        ctx.lineTo(cx - scale * 0.34, cy - scale * 0.34);
        ctx.lineTo(cx - scale * 0.30, cy + scale * 0.32);
        ctx.lineTo(cx - scale * 0.34, cy + scale * 1.12);
        ctx.lineTo(cx - scale * 0.12, cy + scale * 1.12);
        ctx.lineTo(cx - scale * 0.04, cy + scale * 0.44);
        ctx.lineTo(cx + scale * 0.04, cy + scale * 0.44);
        ctx.lineTo(cx + scale * 0.12, cy + scale * 1.12);
        ctx.lineTo(cx + scale * 0.34, cy + scale * 1.12);
        ctx.lineTo(cx + scale * 0.30, cy + scale * 0.32);
        ctx.lineTo(cx + scale * 0.34, cy - scale * 0.34);
        ctx.lineTo(cx + scale * 0.56, cy + scale * 0.18);
        ctx.lineTo(cx + scale * 0.72, cy + scale * 0.14);
        ctx.lineTo(cx + scale * 0.48, cy - scale * 0.58);
        ctx.lineTo(cx + scale * 0.11, headY + headR);
        ctx.closePath();
        ctx.fill();
        ctx.stroke();
        ctx.restore();
    }

    private drawCirculatoryNetwork(
        ctx: CanvasRenderingContext2D,
        cx: number,
        cy: number,
        maxR: number,
        channelRgb: string,
        strainPct: number
    ): void {
        ctx.save();
        const alphaBase = (this.isTechniqueMode ? 0.12 : 0.22) + (strainPct / 100) * 0.20;

        for (const r of [0.28, 0.56, 0.88]) {
            ctx.strokeStyle = `rgba(${channelRgb}, ${alphaBase.toFixed(2)})`;
            ctx.lineWidth = r === 0.56 ? 1.6 : 1.1;
            ctx.beginPath();
            ctx.arc(cx, cy, maxR * r, 0, Math.PI * 2);
            ctx.stroke();
        }

        ctx.strokeStyle = `rgba(${channelRgb}, ${(alphaBase * 0.75).toFixed(2)})`;
        ctx.lineWidth = 1.1;
        for (let i = 0; i < 8; i++) {
            const angle = (i * Math.PI) / 4;
            ctx.beginPath();
            ctx.moveTo(cx + Math.cos(angle) * maxR * 0.18, cy + Math.sin(angle) * maxR * 0.18);
            ctx.lineTo(cx + Math.cos(angle) * maxR * 0.94, cy + Math.sin(angle) * maxR * 0.94);
            ctx.stroke();
        }
        ctx.restore();
    }

    private drawGuideTrack(ctx: CanvasRenderingContext2D, cx: number, cy: number, maxR: number): void {
        const guide = PATTERN_GUIDES[this.activeGuide];
        if (!guide) return;

        ctx.save();
        const isRavenous = this.activeGuide === "RavenousDraw";
        const isImprint = this.activeGuide === "AspectImprint";

        if (isRavenous) {
            // Pulsing dual-ring gulp track — orange/amber, dashed, animated.
            const pulse = 0.55 + Math.sin(performance.now() * 0.012) * 0.2;
            ctx.setLineDash([4, 4]);
            ctx.strokeStyle = `rgba(251, 146, 60, ${pulse.toFixed(2)})`;
            ctx.lineWidth = 2.4;
        } else if (isImprint) {
            // Soft violet soak band on the outer perimeter.
            ctx.setLineDash([10, 6]);
            ctx.strokeStyle = "rgba(167, 139, 250, 0.65)";
            ctx.lineWidth = 3;
        } else {
            ctx.setLineDash([6, 5]);
            ctx.strokeStyle = "rgba(250, 204, 21, 0.55)";
            ctx.lineWidth = 2;
        }

        const rPx = maxR * guide.targetRadius;
        ctx.beginPath();
        ctx.arc(cx, cy, rPx, 0, Math.PI * 2);
        ctx.stroke();

        if (guide.secondaryRadius) {
            ctx.strokeStyle = isRavenous
                ? "rgba(251, 146, 60, 0.40)"
                : "rgba(250, 204, 21, 0.35)";
            ctx.beginPath();
            ctx.arc(cx, cy, maxR * guide.secondaryRadius, 0, Math.PI * 2);
            ctx.stroke();
        }

        if (isImprint) {
            // Soft filled soak annulus hint between 74% and target.
            ctx.setLineDash([]);
            ctx.fillStyle = "rgba(167, 139, 250, 0.08)";
            ctx.beginPath();
            ctx.arc(cx, cy, rPx, 0, Math.PI * 2);
            ctx.arc(cx, cy, maxR * 0.74, 0, Math.PI * 2, true);
            ctx.fill();
        }

        ctx.setLineDash([]);
        ctx.fillStyle = isRavenous
            ? "rgba(251, 146, 60, 0.9)"
            : isImprint
                ? "rgba(167, 139, 250, 0.9)"
                : "rgba(250, 204, 21, 0.85)";
        const topY = cy - rPx;
        const dir = guide.direction;
        ctx.beginPath();
        ctx.moveTo(cx + dir * 8, topY);
        ctx.lineTo(cx - dir * 5, topY - 5);
        ctx.lineTo(cx - dir * 5, topY + 5);
        ctx.closePath();
        ctx.fill();
        ctx.restore();
    }

    private drawBreathMetronome(ctx: CanvasRenderingContext2D, cx: number, cy: number, maxR: number): void {
        ctx.save();
        const targetBeatR = maxR * 0.34;
        const pulseR = targetBeatR + (1 - this.renderBreathPhase) * maxR * 0.62;
        const beatProximity = 1 - Math.min(this.renderBreathPhase, 1 - this.renderBreathPhase) * 2;
        const isBeatWindow = beatProximity >= 0.72;

        ctx.strokeStyle = isBeatWindow
            ? "rgba(34, 197, 94, 0.85)"
            : "rgba(148, 163, 184, 0.25)";
        ctx.lineWidth = isBeatWindow ? 2.6 : 1.2;
        ctx.beginPath();
        ctx.arc(cx, cy, targetBeatR, 0, Math.PI * 2);
        ctx.stroke();

        ctx.strokeStyle = isBeatWindow
            ? "rgba(74, 222, 128, 0.80)"
            : "rgba(56, 189, 248, 0.28)";
        ctx.lineWidth = 1.8;
        ctx.beginPath();
        ctx.arc(cx, cy, pulseR, 0, Math.PI * 2);
        ctx.stroke();

        if (this.breathFlashAlpha > 0) {
            ctx.strokeStyle = `rgba(${this.breathFlashColor}, ${(this.breathFlashAlpha * 0.85).toFixed(2)})`;
            ctx.lineWidth = 4;
            ctx.beginPath();
            ctx.arc(cx, cy, targetBeatR + (1 - this.breathFlashAlpha) * 18, 0, Math.PI * 2);
            ctx.stroke();
        }
        ctx.restore();
    }

    private drawCores(
        ctx: CanvasRenderingContext2D,
        cx: number,
        cy: number,
        maxR: number,
        cores: PlayerCoreSummarySnapshot[],
        fallbackRgb: string
    ): void {
        this.coreHitCircles = [];
        const list = cores.length > 0 ? cores : [{
            coreId: "",
            coreIndex: 0,
            name: "Primary Core",
            dominantAspect: this.coreSnapshot?.coreAspect ?? "Pure",
            aspectSummary: this.coreSnapshot?.aspectSummary ?? "Pure",
            madraCurrent: this.coreSnapshot?.madraCurrent ?? 50,
            madraMax: this.coreSnapshot?.madraMax ?? 100,
            coreDensity: this.coreSnapshot?.coreDensity ?? 0,
            coreDensityStagePercent: this.coreSnapshot?.coreDensityStagePercent ?? 0,
            madraRegenRate: this.coreSnapshot?.madraRegenRate ?? 0.18,
            activeCyclingTechnique: "Balanced",
            isActive: true
        }];

        ctx.save();
        for (let i = 0; i < list.length; i++) {
            const c = list[i];
            const rgb = ASPECT_RGB[c.dominantAspect] ?? fallbackRgb;
            let ox = cx;
            let oy = cy;
            if (list.length === 2) {
                ox = cx + (i === 0 ? -15 : 15);
            } else if (list.length >= 3) {
                const a = (i * Math.PI * 2) / list.length - Math.PI / 2;
                ox = cx + Math.cos(a) * 17;
                oy = cy + Math.sin(a) * 15;
            }

            const orbR = c.isActive ? Math.max(11, maxR * 0.13) : Math.max(8, maxR * 0.09);
            const fullness = c.madraMax > 0 ? Math.min(1.25, Math.max(0.1, c.madraCurrent / c.madraMax)) : 0.5;

            const glow = ctx.createRadialGradient(ox, oy, 2, ox, oy, orbR * 2.1);
            glow.addColorStop(0, `rgba(${rgb}, ${(c.isActive ? 0.85 : 0.45).toFixed(2)})`);
            glow.addColorStop(1, `rgba(${rgb}, 0)`);
            ctx.fillStyle = glow;
            ctx.beginPath();
            ctx.arc(ox, oy, orbR * 2.1, 0, Math.PI * 2);
            ctx.fill();

            ctx.fillStyle = `rgba(${rgb}, ${(0.45 + Math.min(0.55, fullness * 0.5)).toFixed(2)})`;
            ctx.strokeStyle = c.isActive ? "#ffffff" : "rgba(230, 237, 243, 0.5)";
            ctx.lineWidth = c.isActive ? 2.2 : 1.2;
            ctx.beginPath();
            ctx.arc(ox, oy, orbR, 0, Math.PI * 2);
            ctx.fill();
            ctx.stroke();

            if (c.coreId) {
                // Generous hit pad so twin cores stay tappable on phones (esp. in Techniques mode).
                this.coreHitCircles.push({ coreId: c.coreId, x: ox, y: oy, r: orbR + 12 });
            }
        }
        ctx.restore();
    }

    private drawMadraStream(
        ctx: CanvasRenderingContext2D,
        cx: number,
        cy: number,
        maxR: number,
        aspectRgb: string
    ): void {
        const flow = this.coreSnapshot?.cyclingFlow;
        const quality = flow?.flowQuality ?? 0;
        const pattern = flow?.detectedPattern ?? this.activeGuide;
        const isRavenous = pattern === "RavenousDraw";
        const isImprint = pattern === "AspectImprint";
        const streamRgb = isRavenous ? "251, 146, 60" : isImprint ? "167, 139, 250" : aspectRgb;

        ctx.save();

        if (this.trail.length > 1) {
            for (let i = 1; i < this.trail.length; i++) {
                const prev = this.trail[i - 1];
                const curr = this.trail[i];
                const frac = i / this.trail.length;
                const x1 = cx + Math.cos(prev.angle) * maxR * prev.radius;
                const y1 = cy + Math.sin(prev.angle) * maxR * prev.radius;
                const x2 = cx + Math.cos(curr.angle) * maxR * curr.radius;
                const y2 = cy + Math.sin(curr.angle) * maxR * curr.radius;

                // Ravenous: jagged radial gulp segments; Imprint: soft wide soak ribbon.
                const widthBoost = isRavenous ? 2.2 : isImprint ? 3.5 : 0;
                ctx.strokeStyle = `rgba(${streamRgb}, ${(frac * (0.35 + quality * 0.45)).toFixed(2)})`;
                ctx.lineWidth = 2 + frac * (4 + quality * 4) + widthBoost;
                ctx.lineCap = "round";
                ctx.beginPath();
                ctx.moveTo(x1, y1);
                ctx.lineTo(x2, y2);
                ctx.stroke();
            }
        }

        const px = cx + Math.cos(this.renderAngle) * maxR * this.renderRadius;
        const py = cy + Math.sin(this.renderAngle) * maxR * this.renderRadius;
        const nodeR = (isRavenous ? 7.5 : isImprint ? 8.5 : 6) + quality * 4.5;

        const orbGlow = ctx.createRadialGradient(px, py, 1, px, py, nodeR * 2.4);
        orbGlow.addColorStop(0, "rgba(255, 255, 255, 0.95)");
        orbGlow.addColorStop(0.45, `rgba(${streamRgb}, 0.85)`);
        orbGlow.addColorStop(1, `rgba(${streamRgb}, 0)`);
        ctx.fillStyle = orbGlow;
        ctx.beginPath();
        ctx.arc(px, py, nodeR * 2.4, 0, Math.PI * 2);
        ctx.fill();

        if (isRavenous) {
            // Quick inhale sparkles around the gulp node.
            for (let i = 0; i < 3; i++) {
                const a = this.renderAngle + (i - 1) * 0.55;
                const rr = maxR * (this.renderRadius - 0.08 - i * 0.04);
                ctx.fillStyle = `rgba(254, 215, 170, ${(0.35 + quality * 0.4).toFixed(2)})`;
                ctx.beginPath();
                ctx.arc(cx + Math.cos(a) * rr, cy + Math.sin(a) * rr, 2.2, 0, Math.PI * 2);
                ctx.fill();
            }
        }

        ctx.restore();
    }
}
