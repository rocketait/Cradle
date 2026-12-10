import {
    PlayerCharacterDto,
    WorldEntityView,
    WorldStateSnapshot
} from "./models.js";

/**
 * Spatial grid constants matching Game.Core.Spatial.ChunkCoord (16x16 units per chunk).
 */
const PIXELS_PER_UNIT = 48;
const CHUNK_SIZE_UNITS = 16;
const INTERPOLATION_SPEED = 18; // smooth 60 fps lerp toward 20 tps authoritative server positions
const SNAP_DISTANCE_SQ = 64;    // snap immediately if server teleports > 8 units
const INPUT_SEND_MIN_INTERVAL_MS = 45; // cap analog joystick updates to ~22 Hz

const VISIBLE_STAGES = ["Foundation", "Copper", "Iron", "Jade"] as const;

export interface WorldHudElements {
    characterName: HTMLElement;
    zoneLabel: HTMLElement;
    stagePips: HTMLElement;
    coordsLabel: HTMLElement;
    chunkLabel: HTMLElement;
    nearbyLabel: HTMLElement;
    fpsLabel: HTMLElement;
    joystickBase: HTMLElement;
    joystickKnob: HTMLElement;
}

export type InputChangeCallback = (moveX: number, moveY: number) => void;

/**
 * Authoritative multiplayer HTML5 2D Canvas renderer with client-side linear interpolation,
 * 3x3 spatial chunk visualization, keyboard (WASD/Arrows), and mobile touch joystick controls.
 */
export class WorldCanvasRenderer {
    private readonly canvas: HTMLCanvasElement;
    private readonly ctx: CanvasRenderingContext2D;
    private readonly hud: WorldHudElements;
    private readonly onInputChanged: InputChangeCallback;

    private localCharacterId: string | null = null;
    private readonly entities = new Map<string, WorldEntityView>();

    private cameraX = 0;
    private cameraY = 0;
    private viewportWidth = 0;
    private viewportHeight = 0;

    private readonly pressedKeys = new Set<string>();
    private touchPointerId: number | null = null;
    private touchMoveX = 0;
    private touchMoveY = 0;

    private lastSentMoveX = 0;
    private lastSentMoveY = 0;
    private lastInputSentAt = 0;

    private resizeObserver: ResizeObserver | null = null;
    private rafId: number | null = null;
    private lastFrameTime = 0;
    private fpsFrames = 0;
    private fpsWindowStart = 0;
    private latestServerTick = 0;
    private isMounted = false;

    constructor(
        canvas: HTMLCanvasElement,
        hud: WorldHudElements,
        onInputChanged: InputChangeCallback
    ) {
        this.canvas = canvas;
        const context = canvas.getContext("2d");
        if (!context) {
            throw new Error("Unable to acquire 2D canvas rendering context.");
        }
        this.ctx = context;
        this.hud = hud;
        this.onInputChanged = onInputChanged;
    }

    public mount(character: PlayerCharacterDto): void {
        this.unmount();

        this.isMounted = true;
        this.localCharacterId = character.id;
        this.entities.clear();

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
            isLocal: true
        });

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

        if (this.isMounted && (this.lastSentMoveX !== 0 || this.lastSentMoveY !== 0)) {
            this.lastSentMoveX = 0;
            this.lastSentMoveY = 0;
            this.onInputChanged(0, 0);
        }

        window.removeEventListener("resize", this.handleResize);
        window.removeEventListener("keydown", this.handleKeyDown);
        window.removeEventListener("keyup", this.handleKeyUp);
        window.removeEventListener("blur", this.handleWindowBlur);

        this.hud.joystickBase.removeEventListener("pointerdown", this.handleJoystickDown);
        window.removeEventListener("pointermove", this.handleJoystickMove);
        window.removeEventListener("pointerup", this.handleJoystickUp);
        window.removeEventListener("pointercancel", this.handleJoystickUp);

        if (this.resizeObserver) {
            this.resizeObserver.disconnect();
            this.resizeObserver = null;
        }

        this.pressedKeys.clear();
        this.resetTouchStick();
        this.entities.clear();
        this.localCharacterId = null;
        this.isMounted = false;
    }

    public setServerTick(tick: number): void {
        this.latestServerTick = tick;
    }

    /**
     * Applies an authoritative 20 tps <see cref="WorldStateSnapshot"/> received over SignalR.
     * Existing entities smoothly interpolate toward their updated target coordinates.
     */
    public applyWorldSnapshot(snapshot: WorldStateSnapshot): void {
        if (!this.isMounted) {
            return;
        }

        this.latestServerTick = snapshot.serverTick;
        this.localCharacterId = snapshot.selfCharacterId;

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
                    isLocal
                });
            }
        }

        // Remove players who left our 3x3 chunk neighborhood or disconnected.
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
        const target = event.target as HTMLElement | null;
        if (target && (target.tagName === "INPUT" || target.tagName === "TEXTAREA")) {
            return;
        }

        const key = event.key.toLowerCase();
        if (this.isMovementKey(key)) {
            event.preventDefault();
            if (!this.pressedKeys.has(key)) {
                this.pressedKeys.add(key);
                this.emitCombinedInput(true);
            }
        }
    };

    private readonly handleKeyUp = (event: KeyboardEvent): void => {
        const key = event.key.toLowerCase();
        if (this.pressedKeys.delete(key)) {
            this.emitCombinedInput(true);
        }
    };

    private readonly handleWindowBlur = (): void => {
        this.pressedKeys.clear();
        this.resetTouchStick();
        this.emitCombinedInput(true);
    };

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

        // Apply small center deadzone so resting thumb doesn't drift.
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

        // Quantize lightly to avoid spamming identical micro-changes from touch jitter.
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
        this.drawOriginMarker(ctx, w, h);

        // Draw remote players first so the local player always renders cleanly on top.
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

        this.drawCornerWatermark(ctx, w, h);
    }

    private worldToScreenX(worldX: number, width: number): number {
        return width * 0.5 + (worldX - this.cameraX) * PIXELS_PER_UNIT;
    }

    private worldToScreenY(worldY: number, height: number): number {
        return height * 0.5 + (worldY - this.cameraY) * PIXELS_PER_UNIT;
    }

    private drawGridAndChunks(ctx: CanvasRenderingContext2D, width: number, height: number): void {
        const halfUnitsX = width / (2 * PIXELS_PER_UNIT) + 1;
        const halfUnitsY = height / (2 * PIXELS_PER_UNIT) + 1;

        const minX = Math.floor(this.cameraX - halfUnitsX);
        const maxX = Math.ceil(this.cameraX + halfUnitsX);
        const minY = Math.floor(this.cameraY - halfUnitsY);
        const maxY = Math.ceil(this.cameraY + halfUnitsY);

        // 1. Subtle 1-unit tile grid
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

        // 2. Highlight active 3x3 spatial chunk neighborhood around the local player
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
                    ctx.fillStyle = "rgba(56, 189, 248, 0.05)";
                    ctx.fillRect(left, top, sizePx, sizePx);
                } else if (isNeighborChunk) {
                    ctx.fillStyle = "rgba(34, 197, 94, 0.02)";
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

        // 3. Crisp chunk boundary lines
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

        // Outer ambient halo
        const glowRgb = entity.isLocal ? "56, 189, 248" : "34, 197, 94";
        const glow = ctx.createRadialGradient(sx, sy, radius * 0.4, sx, sy, radius * 2.1);
        glow.addColorStop(0, `rgba(${glowRgb}, 0.35)`);
        glow.addColorStop(1, `rgba(${glowRgb}, 0)`);
        ctx.fillStyle = glow;
        ctx.beginPath();
        ctx.arc(sx, sy, radius * 2.1, 0, Math.PI * 2);
        ctx.fill();

        // Facing indicator nub
        const tipX = sx + entity.facingX * (radius + 7);
        const tipY = sy + entity.facingY * (radius + 7);
        ctx.strokeStyle = "#e6edf3";
        ctx.lineWidth = 2.5;
        ctx.beginPath();
        ctx.moveTo(sx, sy);
        ctx.lineTo(tipX, tipY);
        ctx.stroke();

        // Player body circle
        ctx.fillStyle = entity.isLocal ? "#38bdf8" : "#22c55e";
        ctx.strokeStyle = "#e6edf3";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.arc(sx, sy, radius, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();

        // Nameplate & stage tag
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
        if (!localPlayer) {
            return;
        }

        this.hud.coordsLabel.textContent =
            `(${localPlayer.targetX.toFixed(2)}, ${localPlayer.targetY.toFixed(2)})`;
        this.hud.chunkLabel.textContent = `(${localPlayer.chunkX}, ${localPlayer.chunkY})`;
        this.hud.nearbyLabel.textContent = this.entities.size.toString();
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
