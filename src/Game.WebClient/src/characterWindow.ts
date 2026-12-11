import { CyclingFlowSnapshot, PlayerCoreSnapshot, PlayerCoreSummarySnapshot } from "./models.js";

const ASPECT_RGB: Record<string, string> = {
    Pure: "56, 189, 248",
    Fire: "249, 115, 22",
    Water: "59, 130, 246",
    Wind: "45, 212, 191",
    Earth: "217, 119, 6",
    Life: "34, 197, 94",
    Sword: "226, 232, 240",
    Force: "168, 85, 247"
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
        baseBpm: 72,
        targetPressureMin: 0.64,
        targetPressureMax: 0.90,
        targetRadius: 0.82,
        secondaryRadius: 0.34,
        direction: 1,
        hint: "72 BPM (0.8s • Fast!) • Pressure 64–90% • Pump Expand ↔ Contract repeatedly to drain external aura rapidly."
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
        baseBpm: 50,
        targetPressureMin: 0.48,
        targetPressureMax: 0.72,
        targetRadius: 0.86,
        direction: 1,
        hint: "50 BPM (1.2s) • Pressure 48–72% • Expand to outer perimeter channels (r ≥ 74%) to soak ambient aura."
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
    titleName: HTMLElement;
    titleStage: HTMLElement;
    titleAspect: HTMLElement;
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
}

export type CyclingControlSender = (pressure: boolean, flowDirection: number, radialDir: number) => void;
export type ToggleDirectionSender = () => void;
export type BreathPulseSender = () => void;
export type StopManualCyclingSender = () => void;
export type SelectCoreSender = (coreId: string) => void;
export type SelectCyclingTechniqueSender = (techniqueId: string, targetPurifyAspect: string | null) => void;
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
 * Interactive Character Window with Paper Doll silhouette, placeholder equipment slots,
 * vertical Pressure Intensity bar with target sweet-spot zone, single CW/CCW direction toggle,
 * pattern-specific Breath metronome, clickable split cores, and multi-touch/keyboard cycling pad.
 */
export class CharacterPaperDollWindow {
    private readonly els: CharacterWindowElements;
    private readonly ctx: CanvasRenderingContext2D;
    private readonly onSendControl: CyclingControlSender;
    private readonly onToggleDirection: ToggleDirectionSender;
    private readonly onBreathPulse: BreathPulseSender;
    private readonly onStopManual: StopManualCyclingSender;
    private readonly onSelectCore: SelectCoreSender;
    private readonly onSelectCyclingTechnique: SelectCyclingTechniqueSender;
    private readonly onOpenStateChanged: OpenStateChangedCallback;

    private isOpen = false;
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
    private lastFrameMs = 0;
    private rafId: number | null = null;
    private readonly trail: TrailSample[] = [];
    private coreHitCircles: CoreHitCircle[] = [];
    private breathFlashAlpha = 0;
    private breathFlashColor = "34, 197, 94";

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
        onSelectCyclingTechnique: SelectCyclingTechniqueSender,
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
        this.onSelectCyclingTechnique = onSelectCyclingTechnique;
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
            return;
        }

        const aspectLabel = core.aspectSummary || core.coreAspect;
        this.els.titleAspect.textContent = core.aspectPotency < 99
            ? `${core.activeCoreName}: ${aspectLabel} (${Math.round(core.aspectPotency)}%)`
            : `${core.activeCoreName}: ${aspectLabel}`;

        this.els.madraMiniLabel.textContent = `${core.madraCurrent.toFixed(0)} / ${core.madraMax.toFixed(1)}`;
        this.els.densityMiniLabel.textContent = `${core.coreDensityStagePercent.toFixed(0)}%`;
        this.els.strainMiniLabel.textContent = core.isBurned ? "BURN!" : `${core.channelStrain.toFixed(0)}%`;
        this.els.regenMiniLabel.textContent = `${core.madraRegenRate.toFixed(3)}/s`;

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
        this.currentFlowDirection = flow.flowDirection < 0 ? -1 : 1;
        this.updateDirectionButton();
    }

    public flashBreathFeedback(flow: CyclingFlowSnapshot | null): void {
        if (!flow) return;
        this.breathFlashAlpha = 1.0;
        if (flow.lastBreathRating === "Perfect!") {
            this.breathFlashColor = "34, 197, 94";
        } else if (flow.lastBreathRating === "Good") {
            this.breathFlashColor = "56, 189, 248";
        } else {
            this.breathFlashColor = "239, 68, 68";
        }
        this.els.breathRatingLabel.textContent =
            `${flow.lastBreathRating} (${Math.round(flow.breathSyncScore * 100)}%)`;
    }

    private bindStaticListeners(): void {
        this.els.closeButton.addEventListener("click", () => this.close());
        this.els.modal.addEventListener("click", (e) => {
            if (e.target === this.els.modal) {
                this.close();
            }
        });

        const handleTechniqueChange = () => {
            this.activeGuide = this.els.guideSelect.value;
            this.updateGuideHint();
            const isPurifier = this.activeGuide === "RefiningFilter";
            this.els.purifyAspectSelect.classList.toggle("hidden", !isPurifier);

            // Immediately preview the new technique's Breath tempo & Pressure sweet-spot while server confirms
            const def = PATTERN_GUIDES[this.activeGuide];
            if (def) {
                this.renderBreathBpm = def.baseBpm;
                const secPerBeat = (60 / def.baseBpm).toFixed(1);
                this.els.breathBpmLabel.textContent = `${def.baseBpm} BPM (${secPerBeat}s) • Space`;
                this.updatePressureGauge(this.renderPressure, def.targetPressureMin, def.targetPressureMax);
            }

            const targetAspect = isPurifier ? this.els.purifyAspectSelect.value : null;
            this.onSelectCyclingTechnique(this.activeGuide, targetAspect);
        };

        this.els.guideSelect.addEventListener("change", handleTechniqueChange);
        this.els.purifyAspectSelect.addEventListener("change", handleTechniqueChange);

        this.els.canvas.addEventListener("click", (e) => {
            const rect = this.els.canvas.getBoundingClientRect();
            const x = e.clientX - rect.left;
            const y = e.clientY - rect.top;
            for (const hit of this.coreHitCircles) {
                const dx = x - hit.x;
                const dy = y - hit.y;
                if (dx * dx + dy * dy <= hit.r * hit.r) {
                    this.onSelectCore(hit.coreId);
                    break;
                }
            }
        });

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
        };

        bindHoldButton(this.els.btnPressure, "pressure");
        bindHoldButton(this.els.btnExpand, "expand");
        bindHoldButton(this.els.btnContract, "contract");

        this.els.btnToggleDir.addEventListener("pointerdown", (e) => {
            e.preventDefault();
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

    private updateGuideHint(): void {
        const def = PATTERN_GUIDES[this.activeGuide] ?? PATTERN_GUIDES.Balanced;
        this.els.guideHint.textContent = def.hint;
        const isPurifier = this.activeGuide === "RefiningFilter" || this.coreSnapshot?.cyclingFlow?.detectedPattern === "RefiningFilter";
        this.els.purifyAspectSelect.classList.toggle("hidden", !isPurifier);
    }

    private updateDirectionButton(): void {
        const isCcw = this.currentFlowDirection < 0;
        this.els.dirLabel.textContent = isCcw ? "Dir: CCW ↺" : "Dir: CW ↻";
        this.els.btnToggleDir.classList.toggle("ccw", isCcw);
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
            this.currentFlowDirection = -this.currentFlowDirection;
            this.updateDirectionButton();
            this.onToggleDirection();
            return;
        }

        // Direct CW/CCW shortcuts for keyboard comfort (A = CCW, D = CW)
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
        const h = Math.max(250, Math.floor(rect.height));
        this.els.canvas.width = Math.floor(w * dpr);
        this.els.canvas.height = Math.floor(h * dpr);
        this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    };

    private readonly frameLoop = (now: number): void => {
        if (!this.isOpen) return;
        const dt = Math.min(0.05, Math.max(0, (now - this.lastFrameMs) / 1000));
        this.lastFrameMs = now;

        const flow = this.coreSnapshot?.cyclingFlow;
        if (flow) {
            this.renderAngle = (this.renderAngle + flow.angularVelocity * dt) % (Math.PI * 2);
            if (this.renderAngle < 0) this.renderAngle += Math.PI * 2;
            this.renderBreathPhase = (this.renderBreathPhase + dt * (this.renderBreathBpm / 60)) % 1;

            // Smooth local prediction of vertical pressure bar between server ticks
            if (this.lastSentPressure) {
                this.renderPressure = Math.min(1, this.renderPressure + 0.62 * dt);
            } else {
                this.renderPressure = Math.max(0, this.renderPressure - 0.34 * dt);
            }
            this.updatePressureGauge(this.renderPressure, flow.targetPressureMin, flow.targetPressureMax);

            // Update horizontal breath beat bar inside Breath button
            const beatProximity = 1 - Math.min(this.renderBreathPhase, 1 - this.renderBreathPhase) * 2;
            this.els.breathMeterFill.style.width = `${Math.round(beatProximity * 100)}%`;
            this.els.breathMeterFill.classList.toggle("on-beat", beatProximity >= 0.72);
        }

        if (this.breathFlashAlpha > 0) {
            this.breathFlashAlpha = Math.max(0, this.breathFlashAlpha - dt * 2.6);
        }

        if (flow && (flow.isManualActive || Math.abs(flow.angularVelocity) > 0.1)) {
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
        const h = Math.max(250, rect.height);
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
        this.drawGuideTrack(ctx, cx, cy, maxOrbitR);
        this.drawBreathMetronome(ctx, cx, cy, maxOrbitR);
        this.drawCores(ctx, cx, cy, maxOrbitR, core?.cores ?? [], aspectRgb);
        this.drawMadraStream(ctx, cx, cy, maxOrbitR, aspectRgb);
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
        const alphaBase = 0.22 + (strainPct / 100) * 0.25;

        for (const r of [0.28, 0.56, 0.88]) {
            ctx.strokeStyle = `rgba(${channelRgb}, ${alphaBase.toFixed(2)})`;
            ctx.lineWidth = r === 0.56 ? 1.8 : 1.2;
            ctx.beginPath();
            ctx.arc(cx, cy, maxR * r, 0, Math.PI * 2);
            ctx.stroke();
        }

        ctx.strokeStyle = `rgba(${channelRgb}, ${(alphaBase * 0.75).toFixed(2)})`;
        ctx.lineWidth = 1.25;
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
        ctx.setLineDash([6, 5]);
        ctx.strokeStyle = "rgba(250, 204, 21, 0.55)";
        ctx.lineWidth = 2;

        const rPx = maxR * guide.targetRadius;
        ctx.beginPath();
        ctx.arc(cx, cy, rPx, 0, Math.PI * 2);
        ctx.stroke();

        if (guide.secondaryRadius) {
            ctx.strokeStyle = "rgba(250, 204, 21, 0.35)";
            ctx.beginPath();
            ctx.arc(cx, cy, maxR * guide.secondaryRadius, 0, Math.PI * 2);
            ctx.stroke();
        }

        ctx.setLineDash([]);
        ctx.fillStyle = "rgba(250, 204, 21, 0.85)";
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
            : "rgba(148, 163, 184, 0.28)";
        ctx.lineWidth = isBeatWindow ? 2.6 : 1.3;
        ctx.beginPath();
        ctx.arc(cx, cy, targetBeatR, 0, Math.PI * 2);
        ctx.stroke();

        ctx.strokeStyle = isBeatWindow
            ? "rgba(74, 222, 128, 0.80)"
            : "rgba(56, 189, 248, 0.32)";
        ctx.lineWidth = 2;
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

            const orbR = c.isActive ? Math.max(12, maxR * 0.14) : Math.max(9, maxR * 0.10);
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
                this.coreHitCircles.push({ coreId: c.coreId, x: ox, y: oy, r: orbR + 6 });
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

                ctx.strokeStyle = `rgba(${aspectRgb}, ${(frac * (0.35 + quality * 0.45)).toFixed(2)})`;
                ctx.lineWidth = 2 + frac * (4 + quality * 4);
                ctx.lineCap = "round";
                ctx.beginPath();
                ctx.moveTo(x1, y1);
                ctx.lineTo(x2, y2);
                ctx.stroke();
            }
        }

        const px = cx + Math.cos(this.renderAngle) * maxR * this.renderRadius;
        const py = cy + Math.sin(this.renderAngle) * maxR * this.renderRadius;
        const nodeR = 6 + quality * 4.5;

        const orbGlow = ctx.createRadialGradient(px, py, 1, px, py, nodeR * 2.4);
        orbGlow.addColorStop(0, "rgba(255, 255, 255, 0.95)");
        orbGlow.addColorStop(0.45, `rgba(${aspectRgb}, 0.85)`);
        orbGlow.addColorStop(1, `rgba(${aspectRgb}, 0)`);
        ctx.fillStyle = orbGlow;
        ctx.beginPath();
        ctx.arc(px, py, nodeR * 2.4, 0, Math.PI * 2);
        ctx.fill();

        ctx.restore();
    }
}
