import {
    adminBakeChunkEdges,
    adminGetChunkWorld,
    adminNudgeChunkPlacement,
    adminPreviewChunkEdgeBake,
    adminResetChunkWorld,
    adminSetChunkEdgeWalkable,
    adminTeleportToChunkEdge,
    adminUpdateChunkEdge,
    getAccountById,
    loginAccount
} from "./api.js";
import {
    AccountDto,
    ChunkWorldMapDto,
    EdgeHeightSampleDto,
    ServerStatusSnapshot
} from "./models.js";

declare const signalR: {
    HubConnectionBuilder: new () => {
        withUrl(url: string): {
            withAutomaticReconnect(): {
                configureLogging(level: unknown): {
                    build(): {
                        on<T>(event: string, handler: (payload: T) => void): void;
                        onreconnecting(handler: () => void): void;
                        onreconnected(handler: () => void): void;
                        onclose(handler: () => void): void;
                        start(): Promise<void>;
                    };
                };
            };
        };
    };
    LogLevel: { Warning: unknown };
};

const SESSION_ACCOUNT_KEY = "cradleRpg.accountId";

interface AdminMapState {
    adminAccount: AccountDto | null;
    map: ChunkWorldMapDto | null;
    heatSamples: EdgeHeightSampleDto[];
    heatThreshold: number;
    heatMaxDelta: number;
}

const state: AdminMapState = {
    adminAccount: null,
    map: null,
    heatSamples: [],
    heatThreshold: 0.22,
    heatMaxDelta: 0
};

function byId<T extends HTMLElement>(id: string): T {
    const element = document.getElementById(id);
    if (!element) {
        throw new Error(`Missing required DOM element #${id}`);
    }
    return element as T;
}

const signalrBadge = byId<HTMLSpanElement>("signalr-badge");
const tickValue = byId<HTMLSpanElement>("tick-value");
const tickRateValue = byId<HTMLSpanElement>("tick-rate-value");
const activePlayersValue = byId<HTMLSpanElement>("active-players-value");
const uptimeValue = byId<HTMLSpanElement>("uptime-value");
const dbBadge = byId<HTMLSpanElement>("db-badge");

const adminLoginView = byId<HTMLElement>("admin-login-view");
const adminDashboardView = byId<HTMLElement>("admin-dashboard-view");
const adminLoginForm = byId<HTMLFormElement>("admin-login-form");
const adminLoginInput = byId<HTMLInputElement>("admin-login-input");
const adminLoginMessage = byId<HTMLParagraphElement>("admin-login-message");
const adminIdentityName = byId<HTMLElement>("admin-identity-name");
const adminRefreshAllBtn = byId<HTMLButtonElement>("admin-refresh-all-btn");
const adminSignOutBtn = byId<HTMLButtonElement>("admin-sign-out-btn");
const adminMapMessage = byId<HTMLParagraphElement>("admin-map-message");
const adminMapCanvas = byId<HTMLCanvasElement>("admin-map-canvas");
const adminMapEdgeList = byId<HTMLUListElement>("admin-map-edge-list");
const adminMapPlacementList = byId<HTMLElement>("admin-map-placement-list");
const adminMapZoneSelect = byId<HTMLSelectElement>("admin-map-zone-select");
const adminMapEdgeSelect = byId<HTMLSelectElement>("admin-map-edge-select");
const adminMapShiftEdges = byId<HTMLInputElement>("admin-map-shift-edges");
const adminMapBakeSelectedOnly = byId<HTMLInputElement>("admin-map-bake-selected-only");
const adminMapBakeStats = byId<HTMLParagraphElement>("admin-map-bake-stats");
const adminMapTeleportName = byId<HTMLInputElement>("admin-map-teleport-name");

const ZONE_COLORS: Record<string, string> = {
    SacredValley_Floor: "#4ade80",
    SacredValley_Wei: "#60a5fa",
    SacredValley_Li: "#f472b6",
    SacredValley_Kazan: "#fbbf24",
    StartingValley_Center: "#94a3b8",
    SacredValley_SevenYearFestival: "#e2e8f0",
    SacredValley_Border_Samara: "#fcd34d",
    SacredValley_Border_Yoma: "#86efac",
    SacredValley_Border_Greatfather: "#c4b5fd",
    SacredValley_Border_Venture: "#fdba74",
    SacredValley_HeavensGlory: "#fde68a",
    SacredValley_FallenLeaf: "#6ee7b7",
    SacredValley_HolyWind: "#a5b4fc",
    SacredValley_GoldenSword: "#fca5a5"
};

function shortZone(zoneId: string): string {
    return zoneId.replace(/^SacredValley_/, "").replace(/^StartingValley_/, "");
}

function setFeedback(el: HTMLParagraphElement, message: string, isError = false): void {
    el.textContent = message;
    el.classList.toggle("error", isError);
}

function formatUptime(seconds: number): string {
    const h = Math.floor(seconds / 3600);
    const m = Math.floor((seconds % 3600) / 60);
    const s = Math.floor(seconds % 60);
    return `${String(h).padStart(2, "0")}:${String(m).padStart(2, "0")}:${String(s).padStart(2, "0")}`;
}

function showDashboard(account: AccountDto): void {
    state.adminAccount = account;
    adminIdentityName.textContent = account.displayName;
    adminLoginView.classList.add("hidden");
    adminDashboardView.classList.remove("hidden");
}

function showLogin(message?: string): void {
    state.adminAccount = null;
    state.map = null;
    state.heatSamples = [];
    adminDashboardView.classList.add("hidden");
    adminLoginView.classList.remove("hidden");
    if (message) {
        setFeedback(adminLoginMessage, message, true);
    }
}

function selectedEdgeLabel(): string | undefined {
    const v = adminMapEdgeSelect.value;
    return v || undefined;
}

function bakeEdgeFilter(): string | undefined {
    return adminMapBakeSelectedOnly.checked ? selectedEdgeLabel() : undefined;
}

function applyMapResult(map: ChunkWorldMapDto, message?: string): void {
    state.map = map;
    fillSelectors();
    renderMap();
    if (message) {
        setFeedback(adminMapMessage, message);
    }
}

async function refreshMap(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        state.map = await adminGetChunkWorld(state.adminAccount.id);
        fillSelectors();
        renderMap();
        setFeedback(
            adminMapMessage,
            `Loaded ${state.map.placements.length} placements, ${state.map.edges.length} edge links.`
        );
    } catch (err) {
        setFeedback(adminMapMessage, err instanceof Error ? err.message : String(err), true);
    }
}

function fillSelectors(): void {
    const map = state.map;
    if (!map) {
        return;
    }

    const keepZone = adminMapZoneSelect.value;
    const keepEdge = adminMapEdgeSelect.value;
    adminMapZoneSelect.innerHTML = "";
    for (const p of map.placements) {
        const opt = document.createElement("option");
        opt.value = p.zoneId;
        opt.textContent = shortZone(p.zoneId);
        adminMapZoneSelect.appendChild(opt);
    }
    if (keepZone && map.placements.some((p) => p.zoneId === keepZone)) {
        adminMapZoneSelect.value = keepZone;
    }

    adminMapEdgeSelect.innerHTML = "";
    for (const e of map.edges) {
        const opt = document.createElement("option");
        opt.value = e.label;
        opt.textContent = `${e.label}${e.isWalkable ? "" : " (blocked)"}`;
        adminMapEdgeSelect.appendChild(opt);
    }
    if (keepEdge && map.edges.some((e) => e.label === keepEdge)) {
        adminMapEdgeSelect.value = keepEdge;
    }
}

function heatColor(deltaH: number, threshold: number): string {
    const t = Math.max(0, Math.min(1, deltaH / Math.max(threshold, 0.01)));
    const r = Math.round(40 + t * 215);
    const g = Math.round(200 - t * 160);
    const b = Math.round(80 - t * 40);
    return `rgb(${r},${g},${b})`;
}

function renderMap(): void {
    const map = state.map;
    if (!map) {
        return;
    }

    const ctx = adminMapCanvas.getContext("2d");
    if (!ctx) {
        return;
    }

    const w = adminMapCanvas.width;
    const h = adminMapCanvas.height;
    ctx.clearRect(0, 0, w, h);
    ctx.fillStyle = "#0f1419";
    ctx.fillRect(0, 0, w, h);

    let minX = Infinity;
    let minY = Infinity;
    let maxX = -Infinity;
    let maxY = -Infinity;
    for (const p of map.placements) {
        minX = Math.min(minX, p.minGX);
        minY = Math.min(minY, p.minGY);
        maxX = Math.max(maxX, p.maxGX);
        maxY = Math.max(maxY, p.maxGY);
    }
    const pad = 24;
    const span = Math.max(maxX - minX, maxY - minY, 1);
    const scale = (Math.min(w, h) - pad * 2) / span;
    const toCx = (gx: number) => pad + (gx - minX) * scale;
    const toCy = (gy: number) => h - pad - (gy - minY) * scale;

    for (const p of map.placements) {
        const color = ZONE_COLORS[p.zoneId] ?? "#64748b";
        const ring = p.polygon && p.polygon.length >= 3
            ? p.polygon
            : [
                { gx: p.minGX, gy: p.minGY },
                { gx: p.maxGX, gy: p.minGY },
                { gx: p.maxGX, gy: p.maxGY },
                { gx: p.minGX, gy: p.maxGY }
            ];
        ctx.beginPath();
        ctx.moveTo(toCx(ring[0].gx), toCy(ring[0].gy));
        for (let i = 1; i < ring.length; i++) {
            ctx.lineTo(toCx(ring[i].gx), toCy(ring[i].gy));
        }
        ctx.closePath();
        ctx.fillStyle = color + "33";
        ctx.strokeStyle = color;
        ctx.lineWidth = 2;
        ctx.fill();
        ctx.stroke();
        const labelX = toCx((p.minGX + p.maxGX) * 0.5);
        const labelY = toCy((p.minGY + p.maxGY) * 0.5);
        ctx.fillStyle = "#e2e8f0";
        ctx.font = "12px ui-sans-serif, system-ui, sans-serif";
        ctx.fillText(shortZone(p.zoneId), labelX - 18, labelY);
    }

    for (const e of map.edges) {
        ctx.strokeStyle = e.isWalkable ? "#f8fafc" : "#f87171";
        ctx.lineWidth = e.label === adminMapEdgeSelect.value ? 5 : 3;
        ctx.setLineDash(e.isWalkable ? [] : [6, 4]);
        ctx.beginPath();
        ctx.moveTo(toCx(e.minGX), toCy(e.minGY));
        ctx.lineTo(toCx(e.maxGX), toCy(e.maxGY));
        ctx.stroke();
        ctx.setLineDash([]);
    }

    for (const sample of state.heatSamples) {
        const cx = toCx(sample.gx);
        const cy = toCy(sample.gy);
        ctx.fillStyle = heatColor(sample.deltaH, state.heatThreshold);
        ctx.beginPath();
        ctx.arc(cx, cy, 4, 0, Math.PI * 2);
        ctx.fill();
    }

    ctx.fillStyle = "#ffffff";
    for (const s of map.sessions) {
        const cx = toCx(s.x);
        const cy = toCy(s.y);
        ctx.beginPath();
        ctx.arc(cx, cy, 4, 0, Math.PI * 2);
        ctx.fill();
    }

    adminMapEdgeList.innerHTML = "";
    for (const e of map.edges) {
        const li = document.createElement("li");
        li.className = e.isWalkable ? "" : "admin-map-edge-blocked";
        li.textContent = `${e.label}: (${e.minGX},${e.minGY})–(${e.maxGX},${e.maxGY}) · ${shortZone(e.zoneA)} ↔ ${shortZone(e.zoneB)} · ${e.isWalkable ? "walkable" : "blocked"}`;
        li.addEventListener("click", () => {
            adminMapEdgeSelect.value = e.label;
            renderMap();
        });
        adminMapEdgeList.appendChild(li);
    }

    adminMapPlacementList.innerHTML = "";
    for (const p of map.placements) {
        const row = document.createElement("div");
        row.className = "craft-row";
        const polyNote = p.hasPolygon && p.polygon && p.polygon.length >= 3
            ? ` · polygon ${p.polygon.length} verts`
            : " · rect";
        row.innerHTML = `<strong>${shortZone(p.zoneId)}</strong>
            <span class="meta">origin (${p.originGX}, ${p.originGY}) flip (${p.flipScaleX}, ${p.flipScaleY})
            aabb [${p.minGX},${p.minGY}]–[${p.maxGX},${p.maxGY}]${polyNote}</span>`;
        row.addEventListener("click", () => {
            adminMapZoneSelect.value = p.zoneId;
        });
        adminMapPlacementList.appendChild(row);
    }
}

async function withAdminAction(action: () => Promise<void>): Promise<void> {
    if (!state.adminAccount) {
        return;
    }
    try {
        await action();
    } catch (err) {
        setFeedback(adminMapMessage, err instanceof Error ? err.message : String(err), true);
    }
}

async function tryRestoreSession(): Promise<void> {
    const raw = sessionStorage.getItem(SESSION_ACCOUNT_KEY);
    if (!raw) {
        return;
    }

    try {
        const account = await getAccountById(raw);
        if (!account?.isAdmin) {
            sessionStorage.removeItem(SESSION_ACCOUNT_KEY);
            return;
        }
        showDashboard(account);
        await refreshMap();
    } catch {
        sessionStorage.removeItem(SESSION_ACCOUNT_KEY);
    }
}

adminLoginForm.addEventListener("submit", async (ev) => {
    ev.preventDefault();
    setFeedback(adminLoginMessage, "Signing in…");
    try {
        const account = await loginAccount(adminLoginInput.value.trim());
        if (!account.isAdmin) {
            setFeedback(adminLoginMessage, "Account is not an admin.", true);
            return;
        }
        sessionStorage.setItem(SESSION_ACCOUNT_KEY, account.id);
        showDashboard(account);
        setFeedback(adminLoginMessage, "");
        await refreshMap();
    } catch (err) {
        setFeedback(adminLoginMessage, err instanceof Error ? err.message : String(err), true);
    }
});

adminSignOutBtn.addEventListener("click", () => {
    sessionStorage.removeItem(SESSION_ACCOUNT_KEY);
    showLogin("Signed out.");
});

adminRefreshAllBtn.addEventListener("click", () => {
    void refreshMap();
});

document.querySelectorAll<HTMLButtonElement>(".admin-map-nudge").forEach((btn) => {
    btn.addEventListener("click", () => {
        void withAdminAction(async () => {
            const zoneId = adminMapZoneSelect.value;
            if (!zoneId || !state.adminAccount) {
                return;
            }
            const dx = Number(btn.dataset.dx ?? "0");
            const dy = Number(btn.dataset.dy ?? "0");
            const result = await adminNudgeChunkPlacement(state.adminAccount.id, zoneId, {
                deltaGX: dx,
                deltaGY: dy,
                shiftLinkedEdges: adminMapShiftEdges.checked
            });
            applyMapResult(result.map, result.message);
        });
    });
});

document.querySelectorAll<HTMLButtonElement>(".admin-map-edge-nudge").forEach((btn) => {
    btn.addEventListener("click", () => {
        void withAdminAction(async () => {
            const label = selectedEdgeLabel();
            if (!label || !state.adminAccount) {
                return;
            }
            const dx = Number(btn.dataset.dx ?? "0");
            const dy = Number(btn.dataset.dy ?? "0");
            const result = await adminUpdateChunkEdge(state.adminAccount.id, label, {
                deltaGX: dx,
                deltaGY: dy
            });
            applyMapResult(result.map, result.message);
        });
    });
});

byId<HTMLButtonElement>("admin-map-edge-walkable-btn").addEventListener("click", () => {
    void withAdminAction(async () => {
        const label = selectedEdgeLabel();
        if (!label || !state.adminAccount) {
            return;
        }
        const result = await adminSetChunkEdgeWalkable(state.adminAccount.id, label, true);
        applyMapResult(result.map, result.message);
    });
});

byId<HTMLButtonElement>("admin-map-edge-blocked-btn").addEventListener("click", () => {
    void withAdminAction(async () => {
        const label = selectedEdgeLabel();
        if (!label || !state.adminAccount) {
            return;
        }
        const result = await adminSetChunkEdgeWalkable(state.adminAccount.id, label, false);
        applyMapResult(result.map, result.message);
    });
});

byId<HTMLButtonElement>("admin-map-teleport-btn").addEventListener("click", () => {
    void withAdminAction(async () => {
        const label = selectedEdgeLabel();
        if (!label || !state.adminAccount) {
            return;
        }
        const name = adminMapTeleportName.value.trim();
        const result = await adminTeleportToChunkEdge(
            state.adminAccount.id,
            label,
            name || undefined
        );
        applyMapResult(result.map, result.message);
    });
});

byId<HTMLButtonElement>("admin-map-preview-btn").addEventListener("click", () => {
    void withAdminAction(async () => {
        if (!state.adminAccount) {
            return;
        }
        const preview = await adminPreviewChunkEdgeBake(state.adminAccount.id, bakeEdgeFilter());
        state.heatSamples = preview.samples;
        state.heatThreshold = preview.threshold;
        state.heatMaxDelta = preview.maxDelta;
        adminMapBakeStats.textContent =
            `Preview max |Δh|=${preview.maxDelta.toFixed(3)} (threshold ${preview.threshold.toFixed(3)}, ${preview.samples.length} samples).`;
        renderMap();
        setFeedback(adminMapMessage, "Δh heatmap updated (preview only — no terrain write).");
    });
});

byId<HTMLButtonElement>("admin-map-bake-btn").addEventListener("click", () => {
    void withAdminAction(async () => {
        if (!state.adminAccount) {
            return;
        }
        const result = await adminBakeChunkEdges(state.adminAccount.id, bakeEdgeFilter());
        state.heatSamples = result.samples;
        state.heatThreshold = result.threshold;
        state.heatMaxDelta = result.maxDelta;
        adminMapBakeStats.textContent =
            `Baked max |Δh|=${result.maxDelta.toFixed(3)} (threshold ${result.threshold.toFixed(3)}; ${result.verticesUpserted ?? 0} vertices).`;
        if (result.map) {
            applyMapResult(result.map, result.message);
        } else {
            renderMap();
            setFeedback(adminMapMessage, result.message);
        }
    });
});

byId<HTMLButtonElement>("admin-map-reset-btn").addEventListener("click", () => {
    void withAdminAction(async () => {
        if (!state.adminAccount) {
            return;
        }
        if (!window.confirm("Reset all chunk-world placement/edge edits to catalog defaults?")) {
            return;
        }
        const result = await adminResetChunkWorld(state.adminAccount.id);
        state.heatSamples = [];
        adminMapBakeStats.textContent = "Δh preview idle.";
        applyMapResult(result.map, result.message);
    });
});

adminMapEdgeSelect.addEventListener("change", () => {
    renderMap();
});

async function connectStatusHub(): Promise<void> {
    const connection = new signalR.HubConnectionBuilder()
        .withUrl("/gamehub")
        .withAutomaticReconnect()
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    connection.on("ReceiveServerStatus", (snap: ServerStatusSnapshot) => {
        tickValue.textContent = String(snap.currentTick ?? 0);
        tickRateValue.textContent = `${snap.tickRate ?? "--"} tps`;
        activePlayersValue.textContent = String(snap.activePlayerCount ?? 0);
        uptimeValue.textContent = formatUptime(snap.serverUptimeSeconds ?? 0);
        dbBadge.textContent = snap.databaseConnected === false ? "Down" : "OK";
        dbBadge.className = snap.databaseConnected === false ? "badge badge-danger" : "badge badge-ok";
        signalrBadge.textContent = "Live";
        signalrBadge.className = "badge badge-ok";
    });

    connection.onreconnecting(() => {
        signalrBadge.textContent = "Reconnecting…";
        signalrBadge.className = "badge badge-warn";
    });
    connection.onreconnected(() => {
        signalrBadge.textContent = "Live";
        signalrBadge.className = "badge badge-ok";
    });
    connection.onclose(() => {
        signalrBadge.textContent = "Offline";
        signalrBadge.className = "badge badge-danger";
    });

    try {
        await connection.start();
        signalrBadge.textContent = "Live";
        signalrBadge.className = "badge badge-ok";
    } catch {
        signalrBadge.textContent = "Offline";
        signalrBadge.className = "badge badge-danger";
    }
}

void tryRestoreSession();
void connectStatusHub();
