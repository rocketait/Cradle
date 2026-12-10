import { PlayerCharacterDto, WorldEntityView } from "./models.js";

/**
 * Spatial grid constants matching the Cradle RPG architecture plan
 * (continuous world coordinates subdivided into fixed-size spatial chunks).
 */
const PIXELS_PER_UNIT = 48;
const CHUNK_SIZE_UNITS = 16;
const LOCAL_PREVIEW_MOVE_SPEED = 5.5; // world units / second (client-only preview)

const VISIBLE_STAGES = ["Foundation", "Copper", "Iron", "Jade"] as const;

export interface WorldHudElements {
    characterName: HTMLElement;
    zoneLabel: HTMLElement;
    stagePips: HTMLElement;
    coordsLabel: HTMLElement;
    chunkLabel: HTMLElement;
    fpsLabel: HTMLElement;
}

/**
 * Self-contained HTML5 2D Canvas renderer for the Build 1.5 client-only prototype.
 * Renders a chunked world grid, camera centered on the active character, and local WASD preview movement.
 * Designed so authoritative server snapshots can replace local movement in Build 2 without rewriting rendering.
 */
export class WorldCanvasRenderer {
    private readonly canvas: HTMLCanvasElement;
    private readonly ctx: CanvasRenderingContext2D;
    private readonly hud: WorldHudElements;

    private player: WorldEntityView | null = null;
    private spawnX = 0;
    private spawnY = 0;

    private cameraX = 0;
    private cameraY = 0;
    private viewportWidth = 0;
    private viewportHeight = 0;

    private readonly pressedKeys = new Set<string>();
    private resizeObserver: ResizeObserver | null = null;
    private rafId: number | null = null;
    private lastFrameTime = 0;
    private fpsFrames = 0;
    private fpsWindowStart = 0;
    private latestServerTick = 0;

    constructor(canvas: HTMLCanvasElement, hud: WorldHudElements) {
        this.canvas = canvas;
        const context = canvas.getContext("2d");
        if (!context) {
            throw new Error("Unable to acquire 2D canvas rendering context.");
        }
        this.ctx = context;
        this.hud = hud;
    }

    public mount(character: PlayerCharacterDto): void {
        this.unmount();

        this.spawnX = character.x;
        this.spawnY = character.y;
        this.player = {
            id: character.id,
            name: character.name,
            stage: character.stage,
            zoneId: character.zoneId,
            x: character.x,
            y: character.y,
            facingX: 0,
            facingY: 1,
            isLocal: true
        };

        this.cameraX = this.player.x;
        this.cameraY = this.player.y;

        this.renderStaticHud();
        this.handleResize();

        window.addEventListener("resize", this.handleResize);
        window.addEventListener("keydown", this.handleKeyDown);
        window.addEventListener("keyup", this.handleKeyUp);
        window.addEventListener("blur", this.handleWindowBlur);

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

        window.removeEventListener("resize", this.handleResize);
        window.removeEventListener("keydown", this.handleKeyDown);
        window.removeEventListener("keyup", this.handleKeyUp);
        window.removeEventListener("blur", this.handleWindowBlur);

        if (this.resizeObserver) {
            this.resizeObserver.disconnect();
            this.resizeObserver = null;
        }

        this.pressedKeys.clear();
        this.player = null;
    }

    public resetToSpawn(): void {
        if (!this.player) {
            return;
        }

        this.player.x = this.spawnX;
        this.player.y = this.spawnY;
        this.cameraX = this.spawnX;
        this.cameraY = this.spawnY;
        this.updateDynamicHud();
    }

    public setServerTick(tick: number): void {
        this.latestServerTick = tick;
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
            this.pressedKeys.add(key);
        }
    };

    private readonly handleKeyUp = (event: KeyboardEvent): void => {
        this.pressedKeys.delete(event.key.toLowerCase());
    };

    private readonly handleWindowBlur = (): void => {
        this.pressedKeys.clear();
    };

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

        this.updateLocalPreview(dt);
        this.drawFrame();
        this.updateFps(now);

        this.rafId = requestAnimationFrame(this.frameLoop);
    };

    private updateLocalPreview(dt: number): void {
        if (!this.player) {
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
            const length = Math.hypot(moveX, moveY);
            moveX /= length;
            moveY /= length;

            this.player.x += moveX * LOCAL_PREVIEW_MOVE_SPEED * dt;
            this.player.y += moveY * LOCAL_PREVIEW_MOVE_SPEED * dt;
            this.player.facingX = moveX;
            this.player.facingY = moveY;
        }

        // Smooth camera follow so panning feels fluid at 60 fps.
        const followFactor = 1 - Math.exp(-10 * dt);
        this.cameraX += (this.player.x - this.cameraX) * followFactor;
        this.cameraY += (this.player.y - this.cameraY) * followFactor;

        this.updateDynamicHud();
    }

    private drawFrame(): void {
        const ctx = this.ctx;
        const w = this.viewportWidth;
        const h = this.viewportHeight;

        // Background: deep Starting Valley twilight slate
        ctx.fillStyle = "#0b1117";
        ctx.fillRect(0, 0, w, h);

        this.drawGridAndChunks(ctx, w, h);
        this.drawOriginMarker(ctx, w, h);

        if (this.player) {
            this.drawEntity(ctx, w, h, this.player);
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

        // 2. Highlight active 3x3 spatial chunk neighborhood around the player
        const playerChunkX = this.player ? Math.floor(this.player.x / CHUNK_SIZE_UNITS) : 0;
        const playerChunkY = this.player ? Math.floor(this.player.y / CHUNK_SIZE_UNITS) : 0;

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

                // Chunk coordinate watermark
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

        // Small shrine / origin ring at (0, 0)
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
        const sx = this.worldToScreenX(entity.x, width);
        const sy = this.worldToScreenY(entity.y, height);
        const radius = 15;

        ctx.save();

        // Outer ambient halo
        const glow = ctx.createRadialGradient(sx, sy, radius * 0.4, sx, sy, radius * 2.1);
        glow.addColorStop(0, "rgba(56, 189, 248, 0.35)");
        glow.addColorStop(1, "rgba(56, 189, 248, 0)");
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
            `Client Canvas Prototype • Server Heartbeat Tick #${this.latestServerTick.toLocaleString()}`,
            width - 14,
            height - 12
        );
        ctx.restore();
    }

    private renderStaticHud(): void {
        if (!this.player) {
            return;
        }

        this.hud.characterName.textContent = this.player.name;
        this.hud.zoneLabel.textContent = this.player.zoneId;

        // Diegetic 4-pip stage track (Foundation -> Copper -> Iron -> Jade)
        const currentIndex = Math.max(
            0,
            VISIBLE_STAGES.findIndex((s) => s.toLowerCase() === this.player!.stage.toLowerCase())
        );

        this.hud.stagePips.innerHTML = VISIBLE_STAGES.map((stage, idx) => {
            const stateClass =
                idx < currentIndex ? "pip reached" : idx === currentIndex ? "pip active" : "pip";
            return `<span class="${stateClass}" title="${stage}">${stage}</span>`;
        }).join("");
    }

    private updateDynamicHud(): void {
        if (!this.player) {
            return;
        }

        const chunkX = Math.floor(this.player.x / CHUNK_SIZE_UNITS);
        const chunkY = Math.floor(this.player.y / CHUNK_SIZE_UNITS);

        this.hud.coordsLabel.textContent = `(${this.player.x.toFixed(2)}, ${this.player.y.toFixed(2)})`;
        this.hud.chunkLabel.textContent = `(${chunkX}, ${chunkY})`;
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
