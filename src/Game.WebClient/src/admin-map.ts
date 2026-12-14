import { adminGetChunkWorld, getAccountById, loginAccount } from "./api.js";
import { AccountDto, ChunkWorldMapDto, ServerStatusSnapshot } from "./models.js";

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
}

const state: AdminMapState = {
    adminAccount: null,
    map: null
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
const adminGlobalMessage = byId<HTMLParagraphElement>("admin-global-message");
const adminMapMessage = byId<HTMLParagraphElement>("admin-map-message");
const adminMapCanvas = byId<HTMLCanvasElement>("admin-map-canvas");
const adminMapEdgeList = byId<HTMLUListElement>("admin-map-edge-list");
const adminMapPlacementList = byId<HTMLElement>("admin-map-placement-list");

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
    adminDashboardView.classList.add("hidden");
    adminLoginView.classList.remove("hidden");
    if (message) {
        setFeedback(adminLoginMessage, message, true);
    }
}

async function refreshMap(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        state.map = await adminGetChunkWorld(state.adminAccount.id);
        renderMap();
        setFeedback(adminMapMessage, `Loaded ${state.map.placements.length} placements, ${state.map.edges.length} edge links.`);
    } catch (err) {
        setFeedback(adminMapMessage, err instanceof Error ? err.message : String(err), true);
    }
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

    // Zone AABBs
    for (const p of map.placements) {
        const x0 = toCx(p.minGX);
        const y0 = toCy(p.maxGY);
        const x1 = toCx(p.maxGX);
        const y1 = toCy(p.minGY);
        const color = ZONE_COLORS[p.zoneId] ?? "#64748b";
        ctx.fillStyle = color + "33";
        ctx.strokeStyle = color;
        ctx.lineWidth = 2;
        ctx.fillRect(x0, y0, x1 - x0, y1 - y0);
        ctx.strokeRect(x0, y0, x1 - x0, y1 - y0);
        ctx.fillStyle = "#e2e8f0";
        ctx.font = "12px ui-sans-serif, system-ui, sans-serif";
        ctx.fillText(shortZone(p.zoneId), x0 + 6, y0 + 16);
    }

    // Edge links
    ctx.strokeStyle = "#f8fafc";
    ctx.lineWidth = 3;
    for (const e of map.edges) {
        ctx.beginPath();
        ctx.moveTo(toCx(e.minGX), toCy(e.minGY));
        ctx.lineTo(toCx(e.maxGX), toCy(e.maxGY));
        ctx.stroke();
    }

    // Session dots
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
        li.textContent = `${e.label}: (${e.minGX},${e.minGY})–(${e.maxGX},${e.maxGY}) · ${shortZone(e.zoneA)} ↔ ${shortZone(e.zoneB)}`;
        adminMapEdgeList.appendChild(li);
    }

    adminMapPlacementList.innerHTML = "";
    for (const p of map.placements) {
        const row = document.createElement("div");
        row.className = "craft-row";
        row.innerHTML = `<strong>${shortZone(p.zoneId)}</strong>
            <span class="meta">origin (${p.originGX}, ${p.originGY}) flip (${p.flipScaleX}, ${p.flipScaleY})
            aabb [${p.minGX},${p.minGY}]–[${p.maxGX},${p.maxGY}]</span>`;
        adminMapPlacementList.appendChild(row);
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
