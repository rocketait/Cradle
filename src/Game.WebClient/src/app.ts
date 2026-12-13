import {
    createCharacter,
    deleteCharacter,
    getAccountById,
    getAffiliations,
    getCharacters,
    getSacredValleyZones,
    loginAccount,
    registerAccount
} from "./api.js";
import {
    AccountDto,
    AffiliationDto,
    BreakthroughResult,
    CharacterInventorySnapshot,
    CoreOperationResult,
    CyclingFlowSnapshot,
    EnterWorldResult,
    EquippedItemActionSnapshot,
    InventoryActionResult,
    PathPoint,
    PlayerCharacterDto,
    SacredValleyZoneDto,
    ServerStatusSnapshot,
    SkillTreeSnapshot,
    CraftBookSnapshot,
    NpcInteractResult,
    QuestLogEntrySnapshot,
    TechniqueBlueprint,
    TechniquePathAnalysis,
    RuneBookSnapshot,
    WorldStateSnapshot
} from "./models.js";
import { CharacterPaperDollWindow } from "./characterWindow.js";
import { EquipmentPanel } from "./equipmentPanel.js";
import { InventoryWindow } from "./inventoryWindow.js";
import { SkillsWindow } from "./skillsWindow.js";
import { CraftWindow } from "./craftWindow.js";
import { RuneWindow } from "./runeWindow.js";
import { WorldCanvasRenderer } from "./worldCanvas.js";
import {
    estimateJsonBytes,
    flushNetLogForQualityChange,
    installNetLogConsoleApi,
    isNetLogEnabled,
    logPingProbe,
    logWorldStateReceive,
    noteSendInput,
    onNetLogChanged,
    setNetLogUploadHandler,
    toggleNetLog
} from "./netLog.js";

type ClientScreen = "login" | "character-select" | "character-create" | "world";

const SESSION_ACCOUNT_KEY = "cradleRpg.accountId";
const VISIBLE_STAGES = ["Foundation", "Copper", "Iron", "Jade"] as const;

interface ClientState {
    screen: ClientScreen;
    currentAccount: AccountDto | null;
    characters: PlayerCharacterDto[];
    activeCharacter: PlayerCharacterDto | null;
}

const state: ClientState = {
    screen: "login",
    currentAccount: null,
    characters: [],
    activeCharacter: null
};

let hubConnection: signalR.HubConnection | null = null;
let rejoinInFlight: Promise<boolean> | null = null;

function byId<T extends HTMLElement>(id: string): T {
    const element = document.getElementById(id);
    if (!element) {
        throw new Error(`Missing required DOM element #${id}`);
    }
    return element as T;
}

// Header & Network Status elements
const signalrBadge = byId<HTMLSpanElement>("signalr-badge");
const headerPingBadge = byId<HTMLSpanElement>("header-ping-badge");
const headerAdminLink = byId<HTMLAnchorElement>("header-admin-link");
const connectionBanner = byId<HTMLElement>("connection-banner");
const connectionBannerText = byId<HTMLElement>("connection-banner-text");
const retryConnectionButton = byId<HTMLButtonElement>("btn-retry-connection");
const hudNetworkPill = byId<HTMLElement>("hud-network-pill");
const hudNetworkText = byId<HTMLElement>("hud-network-text");
const hudNetQualitySelect = byId<HTMLSelectElement>("hud-net-quality");
const NET_QUALITY_STORAGE_KEY = "cradle_net_quality";
type ClientNetQualityName = "High" | "Mid" | "Low";

function readStoredNetQuality(): ClientNetQualityName {
    const raw = (localStorage.getItem(NET_QUALITY_STORAGE_KEY) || "Mid").trim();
    if (raw === "High" || raw === "Low" || raw === "Mid") {
        return raw;
    }
    return "Mid";
}

let preferredNetQuality: ClientNetQualityName = readStoredNetQuality();
hudNetQualitySelect.value = preferredNetQuality;

async function pushNetQualityToServer(quality: ClientNetQualityName = preferredNetQuality): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    try {
        const applied = await hubConnection.invoke<string>("SetNetQuality", quality);
        if (applied === "High" || applied === "Mid" || applied === "Low") {
            preferredNetQuality = applied;
            hudNetQualitySelect.value = applied;
            localStorage.setItem(NET_QUALITY_STORAGE_KEY, applied);
        }
    } catch {
        // Preference stays local until the next successful push.
    }
}

hudNetQualitySelect.addEventListener("change", () => {
    const next = hudNetQualitySelect.value;
    if (next !== "High" && next !== "Mid" && next !== "Low") {
        hudNetQualitySelect.value = preferredNetQuality;
        return;
    }
    if (next === preferredNetQuality) {
        return;
    }
    const previous = preferredNetQuality;
    preferredNetQuality = next;
    localStorage.setItem(NET_QUALITY_STORAGE_KEY, next);
    // Flush prior preset's samples before they rotate out of the ring buffer.
    void (async () => {
        await flushNetLogForQualityChange(previous);
        await pushNetQualityToServer(next);
    })();
});

installNetLogConsoleApi();
const hudNetLogToggle = byId<HTMLButtonElement>("btn-toggle-net-log");

function syncNetLogToggleUi(): void {
    const on = isNetLogEnabled();
    hudNetLogToggle.setAttribute("aria-pressed", on ? "true" : "false");
    hudNetLogToggle.classList.toggle("active", on);
    hudNetLogToggle.textContent = on ? "Log ON" : "Log";
    hudNetLogToggle.title = on
        ? "Net diagnostics ON — console samples. Click OFF to upload dump to server (logs/net-client)."
        : "Enable net diagnostics (console). Turning OFF uploads the dump to the server for review.";
}

setNetLogUploadHandler(async (dump, meta) => {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to realm." };
    }
    const qualityTag = meta?.netQuality ?? preferredNetQuality;
    const result = await hubConnection.invoke<{
        success: boolean;
        message: string;
        fileName?: string | null;
        relativePath?: string | null;
        fullPath?: string | null;
        fetchUrl?: string | null;
    }>("UploadNetLog", dump, qualityTag);
    return result;
});

hudNetLogToggle.addEventListener("click", () => {
    void toggleNetLog().then(() => syncNetLogToggleUi());
});
onNetLogChanged(() => syncNetLogToggleUi());
syncNetLogToggleUi();

// Live Network Telemetry (Ping RTT, Jitter, Dropped Packets/Ticks, & Server Stall/Offline Detection)
type ConnectionPhase = "connecting" | "online" | "reconnecting" | "offline";

interface PingProbeRecord {
    atMs: number;
    ok: boolean;
    rttMs: number;
}

interface TickGapRecord {
    atMs: number;
    expected: number;
    missed: number;
}

const netStats = {
    phase: "connecting" as ConnectionPhase,
    pingMs: null as number | null,
    jitterMs: 0,
    packetLossPct: 0,
    lastStatusAt: 0,
    lastWorldStateAt: 0,
    lastWorldTick: null as number | null,
    consecutivePingFailures: 0,
    probes: [] as PingProbeRecord[],
    tickGaps: [] as TickGapRecord[],
    pingInFlight: false,
    retryTimer: null as number | null,
    monitorStarted: false
};

function resetWorldNetCounters(): void {
    netStats.lastWorldStateAt = performance.now();
    netStats.lastWorldTick = null;
    netStats.tickGaps = [];
}

function recordWorldSnapshotArrival(serverTick: number, netSendStride = 1): void {
    const now = performance.now();
    netStats.lastWorldStateAt = now;
    netStats.lastStatusAt = now;

    if (netStats.lastWorldTick !== null) {
        const delta = serverTick - netStats.lastWorldTick;
        // Ignore delta <= 0 (duplicate immediate reply snapshots on same tick) and huge jumps after reconnect.
        if (delta >= 1 && delta <= 120) {
            const stride = Math.max(1, Math.round(netSendStride) || 1);
            // Intentional 10 Hz / idle 5 Hz broadcasts advance ServerTick by `stride` — not packet loss.
            const steps = Math.max(1, Math.round(delta / stride));
            netStats.tickGaps.push({
                atMs: now,
                expected: steps,
                missed: Math.max(0, steps - 1)
            });
        }
    }
    netStats.lastWorldTick = serverTick;
    pruneAndComputeNetworkHealth(now);
}

function pruneAndComputeNetworkHealth(now: number): void {
    const tickWindowCutoff = now - 6000;
    while (netStats.tickGaps.length > 0 && netStats.tickGaps[0].atMs < tickWindowCutoff) {
        netStats.tickGaps.shift();
    }

    const probeWindowCutoff = now - 22000;
    while (netStats.probes.length > 0 && netStats.probes[0].atMs < probeWindowCutoff) {
        netStats.probes.shift();
    }

    // Compute ping RTT + jitter from successful probes in the rolling window.
    const okProbes = netStats.probes.filter((p) => p.ok);
    if (okProbes.length > 0) {
        const latest = okProbes[okProbes.length - 1];
        netStats.pingMs = latest.rttMs;
        if (okProbes.length >= 2) {
            let diffSum = 0;
            for (let i = 1; i < okProbes.length; i++) {
                diffSum += Math.abs(okProbes[i].rttMs - okProbes[i - 1].rttMs);
            }
            netStats.jitterMs = Math.round(diffSum / (okProbes.length - 1));
        } else {
            netStats.jitterMs = 0;
        }
    }

    // Combine probe timeouts and skipped world tick snapshots into a single clean packet-loss %.
    const probeFailed = netStats.probes.filter((p) => !p.ok).length;
    const probeLossPct = netStats.probes.length > 0 ? (probeFailed / netStats.probes.length) * 100 : 0;

    let tickExpected = 0;
    let tickMissed = 0;
    for (const g of netStats.tickGaps) {
        tickExpected += g.expected;
        tickMissed += g.missed;
    }
    const tickLossPct = tickExpected >= 10 ? (tickMissed / tickExpected) * 100 : 0;
    netStats.packetLossPct = Math.round(Math.max(probeLossPct, tickLossPct));

    renderNetworkUi(now);
}

function renderNetworkUi(now = performance.now()): void {
    const browserOffline = typeof navigator !== "undefined" && navigator.onLine === false;
    const worldStallMs =
        state.screen === "world" && netStats.lastWorldStateAt > 0
            ? now - netStats.lastWorldStateAt
            : 0;
    const statusStallMs =
        netStats.phase === "online" && netStats.lastStatusAt > 0
            ? now - netStats.lastStatusAt
            : 0;

    const isHardOffline = browserOffline || netStats.phase === "offline";
    const isReconnecting = netStats.phase === "reconnecting";
    const isConnecting = netStats.phase === "connecting";
    const isServerUnresponsive =
        netStats.phase === "online" &&
        (netStats.consecutivePingFailures >= 2 || worldStallMs >= 2500 || statusStallMs >= 4500);
    const isStalledPacketFeed =
        netStats.phase === "online" &&
        !isServerUnresponsive &&
        (worldStallMs >= 750 || netStats.consecutivePingFailures === 1);

    const ping = netStats.pingMs;
    const loss = netStats.packetLossPct;
    const jitter = netStats.jitterMs;

    const hasSevereIssue = isHardOffline || isServerUnresponsive || loss >= 10 || (ping !== null && ping >= 240);
    const hasModerateIssue =
        isReconnecting ||
        isConnecting ||
        isStalledPacketFeed ||
        loss >= 2 ||
        jitter >= 45 ||
        (ping !== null && ping >= 100);

    // 1. Update Login/Header Realm & Ping Badges
    if (isHardOffline) {
        setBadge(signalrBadge, browserOffline ? "No Internet" : "Offline", "err");
        setBadge(headerPingBadge, "Offline", "err");
    } else if (isReconnecting) {
        setBadge(signalrBadge, "Reconnecting...", "warn");
        setBadge(headerPingBadge, "Retry...", "warn");
    } else if (isConnecting) {
        setBadge(signalrBadge, "Connecting...", "warn");
        setBadge(headerPingBadge, "-- ms", "warn");
    } else if (isServerUnresponsive) {
        setBadge(signalrBadge, "Unresponsive", "err");
        setBadge(headerPingBadge, "Timeout", "err");
    } else {
        setBadge(signalrBadge, "Online", "ok");
        const pingLabel = ping !== null ? `${ping} ms` : "-- ms";
        const pingClass = hasSevereIssue ? "err" : hasModerateIssue ? "warn" : "ok";
        setBadge(headerPingBadge, loss >= 2 ? `${pingLabel} (${loss}% loss)` : pingLabel, pingClass);
    }

    // 2. Update Always-Visible In-World Compact Network Pill (Desktop & Mobile!)
    const pillClass = hasSevereIssue ? "net-pill net-bad" : hasModerateIssue ? "net-pill net-warn" : "net-pill net-good";
    hudNetworkPill.className = pillClass;

    if (isHardOffline) {
        hudNetworkText.textContent = "Offline";
    } else if (isReconnecting) {
        hudNetworkText.textContent = "Reconnecting";
    } else if (isConnecting) {
        hudNetworkText.textContent = "Connecting";
    } else if (isServerUnresponsive) {
        hudNetworkText.textContent = "No Reply";
    } else if (isStalledPacketFeed) {
        hudNetworkText.textContent = `Lag ${(worldStallMs / 1000).toFixed(1)}s`;
    } else {
        const pingStr = ping !== null ? `${ping} ms` : "-- ms";
        const lossBit = loss >= 2 ? ` · ${loss}%` : "";
        hudNetworkText.textContent = `${preferredNetQuality.charAt(0)} · ${pingStr}${lossBit}`;
    }

    hudNetworkPill.title =
        `Net: ${preferredNetQuality}` +
        ` • Status: ${isHardOffline ? "Offline" : isServerUnresponsive ? "Server Unresponsive" : netStats.phase}` +
        ` • Ping: ${ping !== null ? `${ping} ms` : "--"}` +
        ` • Jitter: ${jitter} ms` +
        ` • Packet Loss: ${loss}%`;

    // 3. Update Prominent Global Connection / Packet Loss Alert Banner
    if (isHardOffline) {
        connectionBanner.className = "connection-banner banner-err";
        connectionBannerText.textContent = browserOffline
            ? "Device offline — check your Wi-Fi or cellular connection."
            : "Server offline or unreachable — retrying automatically...";
        retryConnectionButton.classList.remove("hidden");
    } else if (isReconnecting) {
        connectionBanner.className = "connection-banner banner-warn";
        connectionBannerText.textContent = "Connection lost — reconnecting to realm...";
        retryConnectionButton.classList.add("hidden");
    } else if (isServerUnresponsive) {
        connectionBanner.className = "connection-banner banner-err";
        const sec = (Math.max(worldStallMs, statusStallMs) / 1000).toFixed(1);
        connectionBannerText.textContent = `Server not responding (${sec}s) — possible outage or dropped connection.`;
        retryConnectionButton.classList.remove("hidden");
    } else if (isStalledPacketFeed) {
        connectionBanner.className = "connection-banner banner-warn";
        connectionBannerText.textContent =
            worldStallMs >= 750
                ? `Network stall (${(worldStallMs / 1000).toFixed(1)}s without world updates) — packet loss detected.`
                : "Ping timeout detected — checking connection stability...";
        retryConnectionButton.classList.add("hidden");
    } else if (netStats.phase === "online" && (loss >= 5 || (ping !== null && ping >= 200))) {
        connectionBanner.className = loss >= 10 || (ping !== null && ping >= 260)
            ? "connection-banner banner-err"
            : "connection-banner banner-warn";
        const parts: string[] = [];
        if (ping !== null && ping >= 150) parts.push(`high ping ${ping} ms`);
        if (loss >= 5) parts.push(`${loss}% dropped packets`);
        if (jitter >= 45) parts.push(`${jitter} ms jitter`);
        connectionBannerText.textContent = `Network issues detected: ${parts.join(" • ")}`;
        retryConnectionButton.classList.add("hidden");
    } else {
        connectionBanner.classList.add("hidden");
    }
}

async function runPingProbe(): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected" || netStats.pingInFlight) {
        return;
    }

    netStats.pingInFlight = true;
    const sentAt = performance.now();
    const sentRounded = Math.round(sentAt);

    let timeoutHandle: number | null = null;
    try {
        const timeoutPromise = new Promise<never>((_, reject) => {
            timeoutHandle = window.setTimeout(() => reject(new Error("Ping timeout")), 2500);
        });
        await Promise.race([hubConnection.invoke<number>("Ping", sentRounded), timeoutPromise]);
        const rtt = Math.max(1, Math.round(performance.now() - sentAt));
        netStats.consecutivePingFailures = 0;
        netStats.probes.push({ atMs: performance.now(), ok: true, rttMs: rtt });
        logPingProbe(rtt, true);
    } catch {
        netStats.consecutivePingFailures++;
        netStats.probes.push({ atMs: performance.now(), ok: false, rttMs: 2500 });
        logPingProbe(2500, false);
    } finally {
        if (timeoutHandle !== null) {
            window.clearTimeout(timeoutHandle);
        }
        netStats.pingInFlight = false;
        pruneAndComputeNetworkHealth(performance.now());
    }
}

function startNetworkMonitorLoops(): void {
    if (netStats.monitorStarted) {
        return;
    }
    netStats.monitorStarted = true;

    window.setInterval(() => {
        void runPingProbe();
    }, 2000);

    window.setInterval(() => {
        pruneAndComputeNetworkHealth(performance.now());
    }, 500);

    window.addEventListener("offline", () => renderNetworkUi());
    window.addEventListener("online", () => {
        renderNetworkUi();
        if (netStats.phase === "offline") {
            void manualRetryConnection();
        }
    });
}

function scheduleOfflineAutoRetry(): void {
    if (netStats.retryTimer !== null) {
        return;
    }
    netStats.retryTimer = window.setTimeout(() => {
        netStats.retryTimer = null;
        if (netStats.phase === "offline") {
            void manualRetryConnection();
        }
    }, 5000);
}

async function manualRetryConnection(): Promise<void> {
    if (netStats.retryTimer !== null) {
        window.clearTimeout(netStats.retryTimer);
        netStats.retryTimer = null;
    }

    if (hubConnection && hubConnection.state === "Connected") {
        netStats.phase = "online";
        netStats.consecutivePingFailures = 0;
        void runPingProbe();
        renderNetworkUi();
        return;
    }

    netStats.phase = "reconnecting";
    renderNetworkUi();

    if (hubConnection) {
        try {
            await hubConnection.stop();
        } catch {
            // Ignore stop errors before fresh start.
        }
        hubConnection = null;
    }

    const connected = await startSignalR();
    if (connected && state.screen === "world" && state.activeCharacter) {
        await ensureActiveWorldSession();
    }
}

// Screen containers
const loginView = byId<HTMLElement>("login-view");
const characterSelectView = byId<HTMLElement>("character-select-view");
const characterCreateView = byId<HTMLElement>("character-create-view");
const worldView = byId<HTMLElement>("world-view");

// Login Page elements
const loginForm = byId<HTMLFormElement>("login-form");
const loginNameInput = byId<HTMLInputElement>("login-name-input");
const registerAccountButton = byId<HTMLButtonElement>("register-account-btn");
const loginMessage = byId<HTMLParagraphElement>("login-message");

// Character Select elements
const activeAccountName = byId<HTMLElement>("active-account-name");
const activeAccountLegacy = byId<HTMLSpanElement>("active-account-legacy");
const activeAccountAdminBadge = byId<HTMLSpanElement>("active-account-admin-badge");
const rosterAdminLink = byId<HTMLAnchorElement>("roster-admin-link");
const openCreateCharButton = byId<HTMLButtonElement>("open-create-char-btn");
const signOutButton = byId<HTMLButtonElement>("sign-out-btn");
const rosterMessage = byId<HTMLParagraphElement>("roster-message");
const characterRoster = byId<HTMLElement>("character-roster");

// Character Creation elements
const createCharacterForm = byId<HTMLFormElement>("create-character-form");
const createCharNameInput = byId<HTMLInputElement>("create-char-name-input");
const createCharClanSelect = byId<HTMLSelectElement>("create-char-clan-select");
const createCharMessage = byId<HTMLParagraphElement>("create-char-message");
const backToRosterButton = byId<HTMLButtonElement>("back-to-roster-btn");
const cancelCreateCharButton = byId<HTMLButtonElement>("cancel-create-char-btn");
let cachedAffiliations: { clans: AffiliationDto[]; schools: AffiliationDto[] } | null = null;
let cachedZones: SacredValleyZoneDto[] = [];
const hudWorldClock = byId<HTMLElement>("hud-world-clock");

// World Canvas & HUD controls
function sendMovementInput(
    moveX: number,
    moveY: number,
    facingX?: number,
    facingY?: number
): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    const hasFacing =
        typeof facingX === "number" &&
        typeof facingY === "number" &&
        Number.isFinite(facingX) &&
        Number.isFinite(facingY);
    noteSendInput();
    void hubConnection
        .invoke(
            "SendInput",
            moveX,
            moveY,
            hasFacing ? facingX : 0,
            hasFacing ? facingY : 0,
            hasFacing
        )
        .catch(() => {
            // Ignore transient send errors during reconnect/disconnect.
        });
}

function sendCoreAction(action: "None" | "Cycle" | "Focus"): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    void hubConnection.invoke("SetCoreAction", action).catch(() => {
        // Ignore transient send errors during reconnect/disconnect.
    });
}

function triggerBreakthrough(): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    void hubConnection
        .invoke<BreakthroughResult>("TriggerBreakthrough")
        .then((result) => {
            if (result.success && result.character) {
                state.activeCharacter = result.character;
            }
        })
        .catch(() => {
            // Ignore transient send errors.
        });
}

async function ensureActiveWorldSession(): Promise<boolean> {
    if (!hubConnection || hubConnection.state !== "Connected" || state.screen !== "world" || !state.activeCharacter) {
        return false;
    }

    if (rejoinInFlight) {
        return rejoinInFlight;
    }

    const characterId = state.activeCharacter.id;
    rejoinInFlight = (async () => {
        try {
            const result = await hubConnection!.invoke<EnterWorldResult>("EnterWorld", characterId);
            if (result.success && result.character) {
                state.activeCharacter = result.character;
                await pushNetQualityToServer(preferredNetQuality);
                characterWindow.syncAfterReconnect();
                return true;
            }
            return false;
        } catch {
            return false;
        } finally {
            rejoinInFlight = null;
        }
    })();

    return rejoinInFlight;
}

function selectCore(coreId: string): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        worldCanvas.showToast("Reconnecting to realm...", true);
        return;
    }

    void (async () => {
        try {
            let res = await hubConnection!.invoke<CoreOperationResult>("SelectCore", coreId);
            if (!res.success && res.message.toLowerCase().includes("no active character session")) {
                const rejoined = await ensureActiveWorldSession();
                if (rejoined) {
                    res = await hubConnection!.invoke<CoreOperationResult>("SelectCore", coreId);
                }
            }
            if (!res.success && res.message) {
                worldCanvas.showToast(res.message, true);
            }
        } catch (err) {
            worldCanvas.showToast(`Core switch failed: ${(err as Error).message}`, true);
        }
    })();
}

function setCyclingTechnique(techniqueId: string, targetPurifyAspect: string | null): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    void hubConnection
        .invoke<CoreOperationResult>("SetCyclingTechnique", techniqueId, targetPurifyAspect)
        .catch(() => {
            // Ignore transient send errors.
        });
}

function splitCore(): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    void hubConnection
        .invoke<CoreOperationResult>("SplitCore")
        .then((result) => {
            if (result.success && result.character) {
                state.activeCharacter = result.character;
            }
        })
        .catch(() => {
            // Ignore transient send errors.
        });
}

async function setCoreTargetRatio(targetMix: Record<string, number> | null): Promise<CoreOperationResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", character: null };
    }

    try {
        return await hubConnection.invoke<CoreOperationResult>("SetCoreTargetRatio", targetMix);
    } catch (err) {
        return { success: false, message: (err as Error).message, character: null };
    }
}

async function setWorldTile(tileX: number, tileY: number, z: number, tileType: string): Promise<CoreOperationResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", character: null };
    }

    try {
        return await hubConnection.invoke<CoreOperationResult>("SetWorldTile", tileX, tileY, z, tileType);
    } catch (err) {
        return { success: false, message: (err as Error).message, character: null };
    }
}

async function sculptTerrain(vertexX: number, vertexY: number, mode: string, targetZ: number): Promise<CoreOperationResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", character: null };
    }

    try {
        return await hubConnection.invoke<CoreOperationResult>("SculptTerrain", vertexX, vertexY, mode, targetZ);
    } catch (err) {
        return { success: false, message: (err as Error).message, character: null };
    }
}

async function buildWorldTile(tileX: number, tileY: number, z: number, tileType: string): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>("BuildWorldTile", tileX, tileY, z, tileType);
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function repairStructure(tileX: number, tileY: number, z: number): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>("RepairStructure", tileX, tileY, z);
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

const worldCanvas = new WorldCanvasRenderer(
    byId<HTMLCanvasElement>("world-canvas"),
    {
        hudBottomBar: byId<HTMLElement>("hud-bottom-bar"),
        hudDebugDetails: byId<HTMLElement>("hud-debug-details"),
        toggleHudInfoButton: byId<HTMLButtonElement>("btn-toggle-hud-info"),
        characterName: byId<HTMLElement>("hud-character-name"),
        coreAspectBadge: byId<HTMLElement>("hud-core-aspect-badge"),
        copperSightToggleButton: byId<HTMLButtonElement>("btn-toggle-copper-sight"),
        elevationBadge: byId<HTMLElement>("hud-elevation-badge"),
        zoneLabel: byId<HTMLElement>("hud-zone-label"),
        stagePips: byId<HTMLElement>("hud-stage-pips"),
        coreSwitcher: byId<HTMLElement>("hud-core-switcher"),
        healthText: byId<HTMLElement>("hud-health-text"),
        healthFill: byId<HTMLElement>("hud-health-fill"),
        hungerText: byId<HTMLElement>("hud-hunger-text"),
        hungerFill: byId<HTMLElement>("hud-hunger-fill"),
        thirstText: byId<HTMLElement>("hud-thirst-text"),
        thirstFill: byId<HTMLElement>("hud-thirst-fill"),
        madraText: byId<HTMLElement>("hud-madra-text"),
        madraFill: byId<HTMLElement>("hud-madra-fill"),
        madraSwingMark: byId<HTMLElement>("hud-madra-swing-mark"),
        madraOverfillMark: byId<HTMLElement>("hud-madra-overfill-mark"),
        densityText: byId<HTMLElement>("hud-density-text"),
        densityFill: byId<HTMLElement>("hud-density-fill"),
        heatText: byId<HTMLElement>("hud-heat-text"),
        heatFill: byId<HTMLElement>("hud-heat-fill"),
        attunementRow: byId<HTMLElement>("hud-attunement-row"),
        attunementLabel: byId<HTMLElement>("hud-attunement-label"),
        attunementText: byId<HTMLElement>("hud-attunement-text"),
        attunementFill: byId<HTMLElement>("hud-attunement-fill"),
        cyclingDesc: byId<HTMLElement>("hud-cycling-desc"),
        goalText: byId<HTMLElement>("hud-goal-text"),
        toggleGoalButton: byId<HTMLButtonElement>("btn-toggle-goal"),
        goalEditor: byId<HTMLElement>("hud-goal-editor"),
        goalPrimarySelect: byId<HTMLSelectElement>("goal-primary-select"),
        goalSecondarySelect: byId<HTMLSelectElement>("goal-secondary-select"),
        goalRatioSliderRow: byId<HTMLElement>("goal-ratio-slider-row"),
        goalRatioSlider: byId<HTMLInputElement>("goal-ratio-slider"),
        goalRatioPreview: byId<HTMLElement>("goal-ratio-preview"),
        saveGoalButton: byId<HTMLButtonElement>("btn-save-goal"),
        clearGoalButton: byId<HTMLButtonElement>("btn-clear-goal"),
        goalErrorText: byId<HTMLElement>("goal-error-text"),
        resonanceText: byId<HTMLElement>("hud-resonance-text"),
        swingText: byId<HTMLElement>("hud-swing-text"),
        coordsLabel: byId<HTMLElement>("hud-coords-label"),
        chunkLabel: byId<HTMLElement>("hud-chunk-label"),
        nearbyLabel: byId<HTMLElement>("hud-nearby-label"),
        fpsLabel: byId<HTMLElement>("hud-fps-label"),
        joystickBase: byId<HTMLElement>("touch-joystick"),
        joystickKnob: byId<HTMLElement>("touch-joystick-knob"),
        cycleButton: byId<HTMLButtonElement>("btn-cycle"),
        focusButton: byId<HTMLButtonElement>("btn-focus"),
        breakthroughButton: byId<HTMLButtonElement>("btn-breakthrough"),
        techniqueHotbar: byId<HTMLElement>("hud-technique-bar"),
        enforcerBanner: byId<HTMLElement>("hud-enforcer-banner"),
        actionTimer: byId<HTMLElement>("hud-action-timer"),
        actionTimerFill: byId<HTMLElement>("hud-action-timer-fill"),
        castToast: byId<HTMLElement>("hud-cast-toast"),
        buildToggleButton: byId<HTMLButtonElement>("btn-toggle-build"),
        buildBar: byId<HTMLElement>("hud-build-bar"),
        buildZDownButton: byId<HTMLButtonElement>("btn-build-z-down"),
        buildZUpButton: byId<HTMLButtonElement>("btn-build-z-up"),
        buildZMatchButton: byId<HTMLButtonElement>("btn-build-z-match"),
        buildDoneButton: byId<HTMLButtonElement>("btn-build-done"),
        buildZLabel: byId<HTMLElement>("build-z-label"),
        buildBrushPalette: byId<HTMLElement>("build-brush-palette"),
        inspectCard: byId<HTMLElement>("hud-inspect-card"),
        inspectTitle: byId<HTMLElement>("inspect-title"),
        inspectBadge: byId<HTMLElement>("inspect-badge"),
        inspectBody: byId<HTMLElement>("inspect-body"),
        inspectCloseButton: byId<HTMLButtonElement>("btn-close-inspect")
    },
    sendMovementInput,
    sendCoreAction,
    triggerBreakthrough,
    castTechnique,
    selectCore,
    setCoreTargetRatio,
    setWorldTile,
    sculptTerrain
);
const worldLeaveButton = byId<HTMLButtonElement>("world-leave-btn");
const hudTravelSelect = byId<HTMLSelectElement>("hud-travel-select");
const btnTravelZone = byId<HTMLButtonElement>("btn-travel-zone");
/** Avoid rebuilding the travel select every world tick — mobile Safari thrash/flash. */
let travelOptionsZoneId: string | null = null;

function refreshTravelOptions(currentZoneId: string | null | undefined, force = false): void {
    const zoneId = currentZoneId || "";
    if (!force && zoneId === travelOptionsZoneId && hudTravelSelect.options.length > 0) {
        return;
    }

    const previousValue = hudTravelSelect.value;
    const current = cachedZones.find((z) => z.zoneId === zoneId);
    const connected = new Set(current?.connectedZoneIds ?? []);
    hudTravelSelect.replaceChildren();
    const placeholder = document.createElement("option");
    placeholder.value = "";
    placeholder.textContent = current ? `From ${current.displayName}…` : "Connected zones…";
    hudTravelSelect.appendChild(placeholder);

    for (const zone of cachedZones) {
        if (zone.zoneId === zoneId) {
            continue;
        }
        if (current && !connected.has(zone.zoneId)) {
            continue;
        }
        const opt = document.createElement("option");
        opt.value = zone.zoneId;
        opt.textContent = `${zone.displayName} (${zone.kind})`;
        hudTravelSelect.appendChild(opt);
    }

    travelOptionsZoneId = zoneId;
    if (previousValue && [...hudTravelSelect.options].some((o) => o.value === previousValue)) {
        hudTravelSelect.value = previousValue;
    }
}

async function handleTravelZone(): Promise<void> {
    const zoneId = hudTravelSelect.value;
    if (!zoneId || !hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    try {
        const result = await hubConnection.invoke<{ success: boolean; message: string; character?: PlayerCharacterDto | null }>(
            "TravelToZone",
            zoneId
        );
        if (!result?.success) {
            setFeedback(rosterMessage, result?.message || "Travel failed.", true);
            return;
        }
        if (result.character) {
            state.activeCharacter = result.character;
            refreshTravelOptions(result.character.zoneId);
        }
    } catch (error) {
        setFeedback(rosterMessage, (error as Error).message, true);
    }
}

btnTravelZone.addEventListener("click", () => {
    void handleTravelZone();
});
const openCharacterButton = byId<HTMLButtonElement>("btn-open-character");
const hudTickRateBadge = byId<HTMLSpanElement>("hud-tick-rate-badge");

function sendCyclingControl(pressure: boolean, flowDirection: number, radialDir: number): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    void hubConnection.invoke("SendCyclingControl", pressure, flowDirection, radialDir).catch(() => {
        // Ignore transient send errors.
    });
}

function toggleCyclingDirection(): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    void hubConnection
        .invoke<CyclingFlowSnapshot | null>("ToggleCyclingDirection")
        .then((flow) => characterWindow.syncDirectionFeedback(flow))
        .catch(() => {
            // Ignore transient send errors.
        });
}

function sendBreathPulse(): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    void hubConnection
        .invoke<CyclingFlowSnapshot | null>("TriggerBreathPulse")
        .then((flow) => characterWindow.flashBreathFeedback(flow))
        .catch(() => {
            // Ignore transient send errors.
        });
}

function stopManualCycling(): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    void hubConnection.invoke("StopManualCycling").catch(() => {
        // Ignore transient send errors.
    });
}

function setPaperDollMode(techniqueMode: boolean): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    void hubConnection.invoke("SetPaperDollMode", techniqueMode).catch(() => {
        // Ignore transient send errors.
    });
}

async function setTechniquePath(points: PathPoint[], customName: string | null): Promise<TechniquePathAnalysis | null> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return null;
    }
    try {
        return await hubConnection.invoke<TechniquePathAnalysis | null>("SetTechniquePath", points, customName);
    } catch {
        return null;
    }
}

function clearTechniquePath(): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    void hubConnection.invoke("ClearTechniquePath").catch(() => {
        // Ignore transient send errors.
    });
}

async function fetchTechniqueBlueprints(): Promise<TechniqueBlueprint[]> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return [];
    }
    try {
        let list = await hubConnection.invoke<TechniqueBlueprint[]>("GetTechniqueBlueprints");
        if ((!list || list.length === 0) && state.screen === "world" && state.activeCharacter) {
            const rejoined = await ensureActiveWorldSession();
            if (rejoined) {
                list = await hubConnection.invoke<TechniqueBlueprint[]>("GetTechniqueBlueprints");
            }
        }
        return list ?? [];
    } catch {
        return [];
    }
}

function deleteTechnique(techniqueId: string): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    void hubConnection.invoke<CoreOperationResult>("DeleteTechnique", techniqueId).catch(() => {
        // Ignore transient send errors.
    });
}

async function castTechnique(techniqueId: string): Promise<CoreOperationResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", character: null };
    }
    try {
        return await hubConnection.invoke<CoreOperationResult>("CastTechnique", techniqueId);
    } catch (err) {
        return { success: false, message: (err as Error).message, character: null };
    }
}

const characterWindow = new CharacterPaperDollWindow(
    {
        modal: byId<HTMLElement>("character-modal"),
        closeButton: byId<HTMLButtonElement>("btn-close-character"),
        btnModeCycling: byId<HTMLButtonElement>("btn-mode-cycling"),
        btnModeTechniques: byId<HTMLButtonElement>("btn-mode-techniques"),
        burnBanner: byId<HTMLElement>("char-burn-banner"),
        cyclingModePanel: byId<HTMLElement>("cycling-mode-panel"),
        techniqueModePanel: byId<HTMLElement>("technique-mode-panel"),
        paperDollTip: byId<HTMLElement>("paper-doll-tip"),
        titleName: byId<HTMLElement>("char-modal-name"),
        titleStage: byId<HTMLElement>("char-modal-stage"),
        titleAspect: byId<HTMLElement>("char-modal-aspect"),
        splitCoreButton: byId<HTMLButtonElement>("btn-split-core"),
        canvas: byId<HTMLCanvasElement>("paper-doll-canvas"),
        detectedPatternLabel: byId<HTMLElement>("cyc-detected-pattern"),
        flowQualityLabel: byId<HTMLElement>("cyc-flow-quality"),
        breathRatingLabel: byId<HTMLElement>("cyc-breath-rating"),
        loopsLabel: byId<HTMLElement>("cyc-loops-count"),
        madraMiniLabel: byId<HTMLElement>("cyc-madra-mini"),
        densityMiniLabel: byId<HTMLElement>("cyc-density-mini"),
        strainMiniLabel: byId<HTMLElement>("cyc-strain-mini"),
        regenMiniLabel: byId<HTMLElement>("cyc-regen-mini"),
        guideSelect: byId<HTMLSelectElement>("cyc-guide-select"),
        purifyAspectSelect: byId<HTMLSelectElement>("cyc-purify-aspect-select"),
        guideHint: byId<HTMLElement>("cyc-guide-hint"),
        breathMeterFill: byId<HTMLElement>("cyc-breath-meter-fill"),
        breathBpmLabel: byId<HTMLElement>("cyc-breath-bpm-label"),
        pressureZone: byId<HTMLElement>("cyc-pressure-zone"),
        pressureFill: byId<HTMLElement>("cyc-pressure-fill"),
        pressurePctLabel: byId<HTMLElement>("cyc-pressure-pct"),
        dirLabel: byId<HTMLElement>("cyc-dir-label"),
        btnPressure: byId<HTMLButtonElement>("cyc-btn-pressure"),
        btnToggleDir: byId<HTMLButtonElement>("cyc-btn-toggle-dir"),
        btnExpand: byId<HTMLButtonElement>("cyc-btn-expand"),
        btnContract: byId<HTMLButtonElement>("cyc-btn-contract"),
        btnBreath: byId<HTMLButtonElement>("cyc-btn-breath"),
        techWeaveCard: byId<HTMLElement>("technique-mode-panel").querySelector(".tech-weave-card") as HTMLElement,
        techClassifiedLabel: byId<HTMLElement>("tech-classified-label"),
        techResonanceBadge: byId<HTMLElement>("tech-resonance-badge"),
        techWeaveFill: byId<HTMLElement>("tech-weave-fill"),
        techStatusText: byId<HTMLElement>("tech-status-text"),
        techNameInput: byId<HTMLInputElement>("tech-name-input"),
        btnClearTechPath: byId<HTMLButtonElement>("btn-clear-tech-path"),
        techBlueprintSelect: byId<HTMLSelectElement>("tech-blueprint-select"),
        btnLoadBlueprint: byId<HTMLButtonElement>("btn-load-blueprint"),
        techBlueprintDesc: byId<HTMLElement>("tech-blueprint-desc"),
        techBoundHeading: byId<HTMLElement>("tech-bound-heading"),
        techBoundList: byId<HTMLElement>("tech-bound-list")
    },
    sendCyclingControl,
    toggleCyclingDirection,
    sendBreathPulse,
    stopManualCycling,
    selectCore,
    splitCore,
    setCyclingTechnique,
    setPaperDollMode,
    setTechniquePath,
    clearTechniquePath,
    fetchTechniqueBlueprints,
    deleteTechnique,
    (isOpen) => {
        worldCanvas.setInputPaused(
            isOpen || inventoryWindow.opened || skillsWindow.opened || craftWindow.opened
        );
        if (isOpen) {
            void equipmentPanel.refresh();
        } else {
            equipmentPanel.closePicker();
        }
    }
);

async function fetchInventory(): Promise<CharacterInventorySnapshot | null> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return null;
    }
    try {
        return await hubConnection.invoke<CharacterInventorySnapshot | null>("GetInventory");
    } catch {
        return null;
    }
}

async function transferInventoryItem(
    sourceContainerId: string,
    itemId: string,
    destContainerId: string,
    quantity: number
): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>(
            "TransferInventoryItem",
            sourceContainerId,
            itemId,
            destContainerId,
            quantity
        );
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function useInventoryItem(containerId: string, itemId: string): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        const result = await hubConnection.invoke<InventoryActionResult>("UseInventoryItem", containerId, itemId);
        if (result.success && /\(([0-9]+(?:\.[0-9]+)?)s\)/i.test(result.message)) {
            worldCanvas.beginActionTimerFromMessage(result.message, "Working…");
        }
        return result;
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function useEquippedItemAction(action: EquippedItemActionSnapshot): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        const result = await hubConnection.invoke<InventoryActionResult>(
            "UseItemAction",
            action.containerId,
            action.itemId,
            action.actionId
        );
        if (result.success && (/\(([0-9]+(?:\.[0-9]+)?)s\)/i.test(result.message) ||
            ["Repair", "Dig", "Flatten", "Raise", "Build", "Mine", "Till", "Harvest", "Butcher"].includes(action.kind))) {
            const fallback =
                action.kind === "Repair" ? "Repairing…" :
                action.kind === "Dig" ? "Digging…" :
                action.kind === "Flatten" ? "Flattening…" :
                action.kind === "Raise" ? "Raising…" :
                action.kind === "Build" ? "Building…" :
                action.kind === "Mine" ? "Mining…" :
                action.kind === "Till" ? "Tilling…" :
                action.kind === "Harvest" ? "Harvesting…" :
                action.kind === "Butcher" ? "Butchering…" :
                "Working…";
            worldCanvas.beginActionTimerFromMessage(result.message, fallback);
        }
        return result;
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function equipInventoryItem(sourceContainerId: string, itemId: string): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>("EquipItem", sourceContainerId, itemId);
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function unequipInventoryItem(itemId: string): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>("UnequipItem", itemId, null);
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function dropInventoryItem(
    sourceContainerId: string,
    itemId: string,
    quantity: number
): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>(
            "DropInventoryItem",
            sourceContainerId,
            itemId,
            quantity
        );
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function pickupWorldItem(
    groundContainerId: string,
    preferredDestContainerId?: string | null
): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>(
            "PickupWorldItem",
            groundContainerId,
            preferredDestContainerId ?? null
        );
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function toggleContainerEquip(containerId: string): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>("ToggleContainerEquip", containerId);
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function toggleContainerFollow(containerId: string): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>("ToggleContainerFollow", containerId);
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

const openInventoryButton = byId<HTMLButtonElement>("btn-open-inventory");

const inventoryWindow = new InventoryWindow(
    {
        modal: byId<HTMLElement>("inventory-modal"),
        closeButton: byId<HTMLButtonElement>("btn-close-inventory"),
        refreshButton: byId<HTMLButtonElement>("btn-refresh-inventory"),
        craftButton: byId<HTMLButtonElement>("btn-inventory-craft"),
        encumbranceBanner: byId<HTMLElement>("inv-encumbrance-banner"),
        containerTabs: byId<HTMLElement>("inv-container-tabs"),
        containerMetaCard: byId<HTMLElement>("inv-container-meta"),
        itemList: byId<HTMLElement>("inv-item-list"),
        feedback: byId<HTMLParagraphElement>("inv-feedback")
    },
    {
        fetchInventory,
        transferItem: transferInventoryItem,
        useItem: useInventoryItem,
        equipItem: equipInventoryItem,
        unequipItem: unequipInventoryItem,
        dropItem: dropInventoryItem,
        pickupGroundItem: pickupWorldItem,
        toggleEquip: toggleContainerEquip,
        toggleFollow: toggleContainerFollow,
        openCraftBook: () => openCraftBookFromInventory(),
        openCraftAtStation: (station) => openCraftFromStation(station),
        onOpenChanged: (isOpen) =>
            worldCanvas.setInputPaused(
                isOpen || characterWindow.opened || skillsWindow.opened || craftWindow.opened
            )
    }
);

async function fetchSkillTree(): Promise<SkillTreeSnapshot | null> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return null;
    }
    try {
        return await hubConnection.invoke<SkillTreeSnapshot | null>("GetSkillTree");
    } catch {
        return null;
    }
}

async function fetchCraftBook(): Promise<CraftBookSnapshot | null> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return null;
    }
    try {
        return await hubConnection.invoke<CraftBookSnapshot | null>("GetCraftBook");
    } catch {
        return null;
    }
}

async function craftRecipe(recipeId: string): Promise<InventoryActionResult> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", inventory: null };
    }
    try {
        return await hubConnection.invoke<InventoryActionResult>("CraftRecipe", recipeId);
    } catch (err) {
        return { success: false, message: (err as Error).message, inventory: null };
    }
}

async function fetchRuneBook(): Promise<RuneBookSnapshot | null> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return null;
    }
    try {
        return await hubConnection.invoke<RuneBookSnapshot | null>("GetRuneBook");
    } catch {
        return null;
    }
}

async function practiceRune(
    runeId: string,
    points: { x: number; y: number }[]
): Promise<{ success: boolean; message: string; score: number; discovered: boolean }> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return { success: false, message: "Not connected to server.", score: 0, discovered: false };
    }
    try {
        return await hubConnection.invoke("PracticeRune", runeId, points);
    } catch (err) {
        return { success: false, message: (err as Error).message, score: 0, discovered: false };
    }
}

const openSkillsButton = byId<HTMLButtonElement>("btn-open-skills");
const openCraftButton = byId<HTMLButtonElement>("btn-open-craft");
const openRunesButton = byId<HTMLButtonElement>("btn-open-runes");
const openQuestsButton = byId<HTMLButtonElement>("btn-open-quests");
const npcModal = byId<HTMLElement>("npc-modal");
const npcModalTitle = byId<HTMLElement>("npc-modal-title");
const npcModalRole = byId<HTMLElement>("npc-modal-role");
const npcGreeting = byId<HTMLParagraphElement>("npc-greeting");
const npcQuestSection = byId<HTMLElement>("npc-quest-section");
const npcShopSection = byId<HTMLElement>("npc-shop-section");
const npcGiftSection = byId<HTMLElement>("npc-gift-section");
const btnCloseNpc = byId<HTMLButtonElement>("btn-close-npc");
const btnNpcGiftWood = byId<HTMLButtonElement>("btn-npc-gift-wood");
const questModal = byId<HTMLElement>("quest-modal");
const questList = byId<HTMLElement>("quest-list");
const questFeedback = byId<HTMLParagraphElement>("quest-feedback");
const btnCloseQuests = byId<HTMLButtonElement>("btn-close-quests");
const btnRefreshQuests = byId<HTMLButtonElement>("btn-refresh-quests");

let activeNpcId: string | null = null;
let npcModalOpen = false;
let questModalOpen = false;

function anyOverlayOpen(): boolean {
    return (
        characterWindow.opened ||
        inventoryWindow.opened ||
        skillsWindow.opened ||
        craftWindow.opened ||
        npcModalOpen ||
        questModalOpen
    );
}

function refreshInputPause(): void {
    worldCanvas.setInputPaused(anyOverlayOpen());
}

function closeNpcModal(): void {
    npcModal.classList.add("hidden");
    npcModalOpen = false;
    activeNpcId = null;
    refreshInputPause();
}

function closeQuestModal(): void {
    questModal.classList.add("hidden");
    questModalOpen = false;
    refreshInputPause();
}

function escapeNpcHtml(text: string): string {
    return text
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;");
}

async function learnFromNpc(npcId: string, teachKind: string, teachId: string): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    try {
        const result = await hubConnection.invoke<NpcInteractResult>("LearnFromNpc", npcId, teachKind, teachId);
        worldCanvas.showToast(result.message, !result.success);
        if (result.success) {
            await talkToNpc(npcId);
            if (state.activeCharacter) {
                // Refresh discovery mirrors after teacher unlock.
                const chars = await getCharacters(state.currentAccount!.id);
                const fresh = chars.find((c) => c.id === state.activeCharacter!.id);
                if (fresh) {
                    state.activeCharacter = fresh;
                    characterWindow.setDiscoveredKnowledge(
                        fresh.discoveredCyclingIdsJson ?? "[]",
                        !!state.currentAccount?.isAdmin
                    );
                }
            }
        }
    } catch (error) {
        worldCanvas.showToast((error as Error).message, true);
    }
}

async function talkToNpc(npcId: string): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    try {
        const result = await hubConnection.invoke<NpcInteractResult>("TalkToNpc", npcId);
        if (!result.success) {
            worldCanvas.showToast(result.message, true);
            return;
        }
        activeNpcId = result.npcId ?? npcId;
        npcModalTitle.textContent = result.npcName ?? "NPC";
        npcModalRole.textContent = result.role ?? "Villager";
        npcGreeting.textContent = result.message;
        npcQuestSection.innerHTML = "";
        npcShopSection.innerHTML = "";

        const available = result.availableQuests ?? [];
        const active = result.activeQuests ?? [];
        if (available.length > 0 || active.length > 0) {
            const title = document.createElement("h3");
            title.textContent = "Tasks";
            title.style.margin = "0.4rem 0";
            npcQuestSection.appendChild(title);
        }
        for (const q of available) {
            const row = document.createElement("div");
            row.className = "craft-recipe-card";
            row.innerHTML = `<strong>${escapeNpcHtml(q.title)}</strong><p>${escapeNpcHtml(q.description)}</p>`;
            const accept = document.createElement("button");
            accept.type = "button";
            accept.className = "btn-primary btn-compact";
            accept.textContent = "Accept";
            accept.addEventListener("click", () => void acceptNpcQuest(npcId, q.questId));
            row.appendChild(accept);
            npcQuestSection.appendChild(row);
        }
        for (const q of active) {
            const row = document.createElement("div");
            row.className = "craft-recipe-card";
            row.innerHTML = `<strong>${escapeNpcHtml(q.title)}</strong><p>${escapeNpcHtml(String(q.progress))} / ${escapeNpcHtml(String(q.requiredCount))}</p>`;
            const turnIn = document.createElement("button");
            turnIn.type = "button";
            turnIn.className = "btn-secondary btn-compact";
            turnIn.textContent = "Turn In";
            turnIn.addEventListener("click", () => void turnInNpcQuest(npcId, q.questId));
            row.appendChild(turnIn);
            npcQuestSection.appendChild(row);
        }

        const teachOffers = result.teachOffers ?? [];
        if (teachOffers.length > 0) {
            const title = document.createElement("h3");
            title.textContent = "Learn";
            title.style.margin = "0.4rem 0";
            npcQuestSection.appendChild(title);
            for (const offer of teachOffers) {
                const row = document.createElement("div");
                row.className = "craft-recipe-card";
                row.innerHTML = `<strong>${escapeNpcHtml(offer.label)}</strong><p>${escapeNpcHtml(offer.summary)}</p>`;
                const learn = document.createElement("button");
                learn.type = "button";
                learn.className = offer.alreadyKnown ? "btn-secondary btn-compact" : "btn-primary btn-compact";
                learn.textContent = offer.alreadyKnown ? "Known" : "Learn";
                learn.disabled = offer.alreadyKnown;
                learn.addEventListener("click", () => void learnFromNpc(npcId, offer.kind, offer.id));
                row.appendChild(learn);
                npcQuestSection.appendChild(row);
            }
        }

        const offers = result.shopOffers ?? [];
        if (result.offersShop && offers.length > 0) {
            const title = document.createElement("h3");
            title.textContent = "Shop (Lowgrade Scales)";
            title.style.margin = "0.4rem 0";
            npcShopSection.appendChild(title);
            for (const offer of offers) {
                const row = document.createElement("div");
                row.className = "craft-recipe-card";
                row.innerHTML = `<strong>${escapeNpcHtml(offer.itemName)}</strong><p>Buy ${offer.buyPriceScales} / Sell ${offer.sellPriceScales} · Stock ${offer.stockRemaining}</p>`;
                const buy = document.createElement("button");
                buy.type = "button";
                buy.className = "btn-primary btn-compact";
                buy.textContent = "Buy 1";
                buy.disabled = offer.stockRemaining <= 0;
                buy.addEventListener("click", () => void shopBuy(npcId, offer.itemDefinitionId, 1));
                const sell = document.createElement("button");
                sell.type = "button";
                sell.className = "btn-secondary btn-compact";
                sell.textContent = "Sell 1";
                sell.style.marginLeft = "0.35rem";
                sell.addEventListener("click", () => void shopSell(npcId, offer.itemDefinitionId, 1));
                row.appendChild(buy);
                row.appendChild(sell);
                npcShopSection.appendChild(row);
            }
        }

        // Silent gift path for Elder Mira invisible kindling (no quest spoiler text).
        const showGift = (result.role ?? "").toLowerCase() === "villager";
        npcGiftSection.classList.toggle("hidden", !showGift);

        npcModal.classList.remove("hidden");
        npcModalOpen = true;
        refreshInputPause();
    } catch (err) {
        worldCanvas.showToast((err as Error).message, true);
    }
}

async function acceptNpcQuest(npcId: string, questId: string): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    const result = await hubConnection.invoke<NpcInteractResult>("AcceptNpcQuest", npcId, questId);
    npcGreeting.textContent = result.message;
    if (result.success) {
        await talkToNpc(npcId);
    }
}

async function turnInNpcQuest(npcId: string, questId: string): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    const result = await hubConnection.invoke<NpcInteractResult>("TurnInNpcQuest", npcId, questId);
    npcGreeting.textContent = result.message;
    if (result.success) {
        await talkToNpc(npcId);
    }
}

async function shopBuy(npcId: string, itemDefinitionId: string, quantity: number): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    const result = await hubConnection.invoke<InventoryActionResult>("ShopBuy", npcId, itemDefinitionId, quantity);
    npcGreeting.textContent = result.message;
    if (result.success) {
        await talkToNpc(npcId);
    }
}

async function shopSell(npcId: string, itemDefinitionId: string, quantity: number): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    const result = await hubConnection.invoke<InventoryActionResult>("ShopSell", npcId, itemDefinitionId, quantity);
    npcGreeting.textContent = result.message;
    if (result.success) {
        await talkToNpc(npcId);
    }
}

async function refreshQuestLog(): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        questFeedback.textContent = "Not connected.";
        return;
    }
    try {
        const entries = await hubConnection.invoke<QuestLogEntrySnapshot[]>("GetQuestLog");
        questList.innerHTML = "";
        if (!entries || entries.length === 0) {
            questFeedback.textContent = "No known quests yet.";
            return;
        }
        questFeedback.textContent = `${entries.length} known task(s).`;
        for (const q of entries) {
            const row = document.createElement("div");
            row.className = "craft-recipe-card";
            row.innerHTML = `<strong>${escapeNpcHtml(q.title)}</strong>
                <p>${escapeNpcHtml(q.description)}</p>
                <p>${escapeNpcHtml(q.status)} · ${q.progress}/${q.requiredCount}${q.giverName ? ` · ${escapeNpcHtml(q.giverName)}` : ""}</p>`;
            questList.appendChild(row);
        }
    } catch (err) {
        questFeedback.textContent = (err as Error).message;
    }
}

function openQuestModal(): void {
    if (characterWindow.opened) characterWindow.close();
    if (inventoryWindow.opened) inventoryWindow.close();
    if (skillsWindow.opened) skillsWindow.close();
    if (craftWindow.opened) craftWindow.close();
    closeNpcModal();
    questModal.classList.remove("hidden");
    questModalOpen = true;
    refreshInputPause();
    void refreshQuestLog();
}

const skillsWindow = new SkillsWindow(
    {
        modal: byId<HTMLElement>("skills-modal"),
        closeButton: byId<HTMLButtonElement>("btn-close-skills"),
        refreshButton: byId<HTMLButtonElement>("btn-refresh-skills"),
        treeRoot: byId<HTMLElement>("skills-tree"),
        feedback: byId<HTMLParagraphElement>("skills-feedback")
    },
    {
        fetchSkillTree,
        onOpenChanged: (isOpen) =>
            worldCanvas.setInputPaused(
                isOpen || characterWindow.opened || inventoryWindow.opened || craftWindow.opened
            )
    }
);

const craftWindow = new CraftWindow(
    {
        modal: byId<HTMLElement>("craft-modal"),
        title: byId<HTMLElement>("craft-modal-title"),
        subtitle: byId<HTMLElement>("craft-modal-subtitle"),
        closeButton: byId<HTMLButtonElement>("btn-close-craft"),
        refreshButton: byId<HTMLButtonElement>("btn-refresh-craft"),
        listRoot: byId<HTMLElement>("craft-list"),
        feedback: byId<HTMLParagraphElement>("craft-feedback")
    },
    {
        fetchCraftBook,
        craftRecipe,
        onOpenChanged: (isOpen) =>
            worldCanvas.setInputPaused(
                isOpen ||
                    characterWindow.opened ||
                    inventoryWindow.opened ||
                    skillsWindow.opened ||
                    runeWindow.opened
            )
    }
);

const runeWindow = new RuneWindow(
    {
        modal: byId<HTMLElement>("rune-modal"),
        closeButton: byId<HTMLButtonElement>("btn-close-runes"),
        refreshButton: byId<HTMLButtonElement>("btn-refresh-runes"),
        listRoot: byId<HTMLElement>("rune-list"),
        canvas: byId<HTMLCanvasElement>("rune-canvas"),
        feedback: byId<HTMLParagraphElement>("rune-feedback"),
        practiceButton: byId<HTMLButtonElement>("btn-practice-rune"),
        clearButton: byId<HTMLButtonElement>("btn-clear-rune"),
        selectedLabel: byId<HTMLElement>("rune-selected-label")
    },
    {
        fetchRuneBook,
        practiceRune,
        onOpenChanged: (isOpen) =>
            worldCanvas.setInputPaused(
                isOpen ||
                    characterWindow.opened ||
                    inventoryWindow.opened ||
                    skillsWindow.opened ||
                    craftWindow.opened
            )
    }
);

function openCraftFromStation(station: { containerId: string; containerType: string; name: string }): void {
    if (characterWindow.opened) {
        characterWindow.close();
    }
    if (inventoryWindow.opened) {
        inventoryWindow.close();
    }
    if (skillsWindow.opened) {
        skillsWindow.close();
    }
    void craftWindow.openAtStation(station.containerType, station.name);
}

function openCraftBookFromInventory(): void {
    if (characterWindow.opened) {
        characterWindow.close();
    }
    if (skillsWindow.opened) {
        skillsWindow.close();
    }
    if (inventoryWindow.opened) {
        inventoryWindow.close();
    }
    void craftWindow.openWindow();
}

worldCanvas.setTalkToNpcHandler((npcId) => {
    if (characterWindow.opened) {
        characterWindow.close();
    }
    if (skillsWindow.opened) {
        skillsWindow.close();
    }
    if (craftWindow.opened) {
        craftWindow.close();
    }
    if (inventoryWindow.opened) {
        inventoryWindow.close();
    }
    closeQuestModal();
    void talkToNpc(npcId);
});

btnCloseNpc.addEventListener("click", () => closeNpcModal());
btnCloseQuests.addEventListener("click", () => closeQuestModal());
btnRefreshQuests.addEventListener("click", () => void refreshQuestLog());
btnNpcGiftWood.addEventListener("click", () => {
    if (!activeNpcId || !hubConnection || hubConnection.state !== "Connected") {
        return;
    }
    void hubConnection
        .invoke<NpcInteractResult>("OfferGiftToNpc", activeNpcId, "cut-wood", 5)
        .then((result) => {
            npcGreeting.textContent = result.message;
            if (result.success && activeNpcId) {
                void talkToNpc(activeNpcId);
            }
        });
});
openQuestsButton.addEventListener("click", () => openQuestModal());

worldCanvas.setOpenInventoryHandler((containerId) => {
    if (characterWindow.opened) {
        characterWindow.close();
    }
    if (skillsWindow.opened) {
        skillsWindow.close();
    }
    if (craftWindow.opened) {
        craftWindow.close();
    }
    closeNpcModal();
    closeQuestModal();
    void inventoryWindow.open(containerId);
});

worldCanvas.setOpenCraftStationHandler(openCraftFromStation);

const equipmentPanel = new EquipmentPanel(
    {
        slotButtons: Array.from(document.querySelectorAll<HTMLButtonElement>("#character-modal [data-equip-slot]")),
        picker: byId<HTMLElement>("equip-picker")
    },
    {
        fetchInventory,
        equipItem: equipInventoryItem,
        unequipItem: unequipInventoryItem
    }
);

worldCanvas.setUseEquippedActionHandler(useEquippedItemAction);

worldCanvas.setPickupWorldItemHandler(async (containerId) => {
    const res = await pickupWorldItem(containerId, null);
    worldCanvas.showToast(res.message, !res.success);
    if (inventoryWindow.opened) {
        await inventoryWindow.refresh();
    }
});

worldCanvas.setToggleContainerFollowHandler(async (containerId) => {
    const res = await toggleContainerFollow(containerId);
    if (inventoryWindow.opened) {
        await inventoryWindow.refresh();
    }
    return res;
});

worldCanvas.setRepairStructureHandler(async (tileX, tileY, z) => {
    const res = await repairStructure(tileX, tileY, z);
    if (inventoryWindow.opened) {
        await inventoryWindow.refresh();
    }
    return res;
});

worldCanvas.setBuildWorldTileHandler(async (tileX, tileY, z, tileType) => {
    const res = await buildWorldTile(tileX, tileY, z, tileType);
    if (inventoryWindow.opened) {
        await inventoryWindow.refresh();
    }
    return res;
});

function escapeHtml(text: string): string {
    return text
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}

function setBadge(element: HTMLSpanElement, text: string, variant: "ok" | "warn" | "err"): void {
    element.textContent = text;
    element.className = `badge badge-${variant}`;
}

function setFeedback(element: HTMLParagraphElement, message: string, isError = false): void {
    element.textContent = message;
    element.className = isError ? "feedback feedback-error" : "feedback";
}

function formatLastSeen(isoDate: string): string {
    const date = new Date(isoDate);
    if (Number.isNaN(date.getTime())) {
        return "New";
    }
    return date.toLocaleString(undefined, {
        month: "short",
        day: "numeric",
        hour: "numeric",
        minute: "2-digit"
    });
}

function renderStagePipsHtml(currentStage: string): string {
    const currentIndex = Math.max(
        0,
        VISIBLE_STAGES.findIndex((s) => s.toLowerCase() === currentStage.toLowerCase())
    );

    return VISIBLE_STAGES.map((stage, idx) => {
        const cls = idx < currentIndex ? "pip reached" : idx === currentIndex ? "pip active" : "pip";
        return `<span class="${cls}">${stage}</span>`;
    }).join("");
}

function updateAdminLinksVisibility(): void {
    const isAdmin = state.currentAccount?.isAdmin === true;
    headerAdminLink.classList.toggle("hidden", !isAdmin);
    rosterAdminLink.classList.toggle("hidden", !isAdmin);
    activeAccountAdminBadge.classList.toggle("hidden", !isAdmin);
    worldCanvas.setAdminPermissions(isAdmin);
}

function navigateTo(screen: ClientScreen): void {
    if (state.screen === "world" && screen !== "world") {
        characterWindow.close();
        worldCanvas.unmount();
    }

    state.screen = screen;

    loginView.classList.toggle("hidden", screen !== "login");
    characterSelectView.classList.toggle("hidden", screen !== "character-select");
    characterCreateView.classList.toggle("hidden", screen !== "character-create");
    worldView.classList.toggle("hidden", screen !== "world");
    document.body.classList.toggle("in-world", screen === "world");

    if (screen === "character-create") {
        setFeedback(createCharMessage, "");
        createCharNameInput.value = "";
        createCharNameInput.focus();
    }
}

// --- Screen 1: Player Login ---

async function enterAccountSession(account: AccountDto): Promise<void> {
    state.currentAccount = account;
    sessionStorage.setItem(SESSION_ACCOUNT_KEY, account.id);

    activeAccountName.textContent = account.displayName;
    activeAccountLegacy.textContent = `Legacy: ${account.highestStageReached}`;
    updateAdminLinksVisibility();

    setFeedback(loginMessage, "");
    setFeedback(rosterMessage, "");

    navigateTo("character-select");
    await refreshCharacters();
}

function signOut(): void {
    state.currentAccount = null;
    state.characters = [];
    state.activeCharacter = null;
    sessionStorage.removeItem(SESSION_ACCOUNT_KEY);
    updateAdminLinksVisibility();
    loginNameInput.value = "";
    setFeedback(loginMessage, "Signed out.");
    navigateTo("login");
}

async function handleSignInSubmit(): Promise<void> {
    const name = loginNameInput.value.trim();
    if (!name) {
        setFeedback(loginMessage, "Enter your account name to sign in.", true);
        return;
    }

    try {
        const account = await loginAccount(name);
        await enterAccountSession(account);
    } catch (error) {
        setFeedback(loginMessage, (error as Error).message, true);
    }
}

async function handleRegisterAccount(): Promise<void> {
    const name = loginNameInput.value.trim();
    if (!name) {
        setFeedback(loginMessage, "Enter an account name first to register.", true);
        loginNameInput.focus();
        return;
    }

    try {
        const created = await registerAccount(name);
        loginNameInput.value = "";
        await enterAccountSession(created);
    } catch (error) {
        setFeedback(loginMessage, (error as Error).message, true);
    }
}

// --- Screen 2 & 3: Character Select & Creation ---

async function refreshCharacters(): Promise<void> {
    if (!state.currentAccount) {
        return;
    }

    try {
        state.characters = await getCharacters(state.currentAccount.id);
        renderCharacterRoster();
    } catch (error) {
        setFeedback(rosterMessage, (error as Error).message, true);
    }
}

function renderCharacterRoster(): void {
    characterRoster.innerHTML = "";

    for (const character of state.characters) {
        const initial = escapeHtml((character.name.trim()[0] ?? "?").toUpperCase());
        const card = document.createElement("article");
        card.className = "character-card";
        card.innerHTML = `
            <div class="char-card-top">
                <div class="char-crest">${initial}</div>
                <div class="char-card-title">
                    <h3>${escapeHtml(character.name)}</h3>
                    <div class="stage-pips">${renderStagePipsHtml(character.stage)}</div>
                </div>
            </div>

            <div class="char-details">
                <div>
                    <span class="char-detail-label">Zone</span>
                    <span class="char-detail-value">${escapeHtml(character.zoneId)}</span>
                </div>
                <div>
                    <span class="char-detail-label">Position</span>
                    <span class="char-detail-value">(${character.x.toFixed(1)}, ${character.y.toFixed(1)})</span>
                </div>
                <div>
                    <span class="char-detail-label">Last Seen</span>
                    <span class="char-detail-value">${escapeHtml(formatLastSeen(character.lastSeenAt))}</span>
                </div>
                <div>
                    <span class="char-detail-label">Core</span>
                    <span class="char-detail-value">${escapeHtml(character.coreAspect)} (${Math.round(character.coreDensity)}%)</span>
                </div>
                <div>
                    <span class="char-detail-label">Affiliation</span>
                    <span class="char-detail-value">${escapeHtml(character.clanId ?? "clanless")}${character.schoolId ? ` · ${escapeHtml(character.schoolId)}` : ""}</span>
                </div>
            </div>

            <div class="char-card-actions">
                <button type="button" class="btn-primary" data-action="enter">Enter World</button>
                <button type="button" class="btn-danger-outline" data-action="delete">Delete</button>
            </div>
        `;

        card.querySelector<HTMLButtonElement>('[data-action="enter"]')?.addEventListener("click", () => {
            void handleEnterWorld(character.id);
        });

        card.querySelector<HTMLButtonElement>('[data-action="delete"]')?.addEventListener("click", () => {
            void handleDeleteCharacter(character);
        });

        characterRoster.appendChild(card);
    }

    const createSlot = document.createElement("button");
    createSlot.type = "button";
    createSlot.className = "create-slot-card";
    createSlot.innerHTML = `
        <span class="create-slot-plus">+</span>
        <strong>Create New Character</strong>
        <span class="meta">Foundation · Pure Madra · learn Paths from valley teachers</span>
    `;
    createSlot.addEventListener("click", () => {
        navigateTo("character-create");
    });
    characterRoster.appendChild(createSlot);
}

async function ensureAffiliationsLoaded(): Promise<void> {
    if (!cachedAffiliations) {
        cachedAffiliations = await getAffiliations();
    }
    if (cachedZones.length === 0) {
        cachedZones = await getSacredValleyZones();
    }
}

function formatWorldClock(hours: number | undefined | null): string {
    const h = ((hours ?? 9) % 24 + 24) % 24;
    const hh = Math.floor(h);
    const mm = Math.floor((h - hh) * 60);
    const label =
        h >= 5 && h < 8 ? "Dawn" :
        h >= 8 && h < 17 ? "Day" :
        h >= 17 && h < 20 ? "Dusk" :
        "Night";
    return `${label} ${String(hh).padStart(2, "0")}:${String(mm).padStart(2, "0")}`;
}

async function handleCreateCharacterSubmit(): Promise<void> {
    if (!state.currentAccount) {
        navigateTo("login");
        return;
    }

    const name = createCharNameInput.value.trim();
    if (!name) {
        setFeedback(createCharMessage, "Enter a character name.", true);
        return;
    }

    try {
        // Players always start clanless Pure in the basin; Paths come from teachers.
        const clanId = createCharClanSelect.value || "wei";
        const created = await createCharacter(state.currentAccount.id, name, clanId, null);
        createCharNameInput.value = "";
        createCharClanSelect.value = "wei";
        setFeedback(rosterMessage, `Created "${created.name}" in ${created.zoneId}. Seek teachers for Paths.`);
        navigateTo("character-select");
        await refreshCharacters();
    } catch (error) {
        setFeedback(createCharMessage, (error as Error).message, true);
    }
}

async function handleDeleteCharacter(character: PlayerCharacterDto): Promise<void> {
    const confirmed = window.confirm(
        `Delete character "${character.name}"? This cannot be undone.`
    );
    if (!confirmed) {
        return;
    }

    try {
        await deleteCharacter(character.id);
        setFeedback(rosterMessage, `Deleted character "${character.name}".`);
        await refreshCharacters();
    } catch (error) {
        setFeedback(rosterMessage, (error as Error).message, true);
    }
}

// --- Screen 4: World Canvas ---

async function handleEnterWorld(characterId: string): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        setFeedback(rosterMessage, "Wait for realm connection before entering the world.", true);
        return;
    }

    try {
        const result = await hubConnection.invoke<EnterWorldResult>("EnterWorld", characterId);
        if (!result.success || !result.character) {
            setFeedback(rosterMessage, result.message || "Failed to enter world.", true);
            return;
        }

        state.activeCharacter = result.character;
        resetWorldNetCounters();
        navigateTo("world");
        characterWindow.setCharacterIdentity(result.character.name, result.character.stage);
        characterWindow.setDiscoveredKnowledge(
            result.character.discoveredCyclingIdsJson ?? "[]",
            !!state.currentAccount?.isAdmin
        );
        worldCanvas.mount(result.character);
        await pushNetQualityToServer(preferredNetQuality);
        renderNetworkUi();
        hudWorldClock.textContent = formatWorldClock(9);
        try {
            await ensureAffiliationsLoaded();
            refreshTravelOptions(result.character.zoneId);
        } catch {
            // Travel list is optional chrome; don't block enter.
        }
    } catch (error) {
        setFeedback(rosterMessage, `EnterWorld error: ${(error as Error).message}`, true);
    }
}

async function handleLeaveWorld(): Promise<void> {
    const departedName = state.activeCharacter?.name ?? "character";

    if (hubConnection && hubConnection.state === "Connected") {
        try {
            await hubConnection.invoke("LeaveWorld");
        } catch (error) {
            setFeedback(rosterMessage, `LeaveWorld error: ${(error as Error).message}`, true);
        }
    }

    state.activeCharacter = null;
    inventoryWindow.close();
    netStats.lastWorldStateAt = 0;
    netStats.lastWorldTick = null;
    netStats.tickGaps = [];

    if (state.currentAccount) {
        navigateTo("character-select");
        setFeedback(rosterMessage, `Returned to character select (${departedName}).`);
        await refreshCharacters();
    } else {
        navigateTo("login");
    }
    renderNetworkUi();
}

// --- SignalR Connection & Boot ---

async function startSignalR(): Promise<boolean> {
    startNetworkMonitorLoops();

    if (typeof signalR === "undefined") {
        netStats.phase = "offline";
        setBadge(signalrBadge, "Client Error", "err");
        renderNetworkUi();
        return false;
    }

    netStats.phase = "connecting";
    renderNetworkUi();

    hubConnection = new signalR.HubConnectionBuilder()
        .withUrl("/gamehub")
        .withAutomaticReconnect([0, 1500, 3000, 5000, 8000, 12000])
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    hubConnection.on<ServerStatusSnapshot>("ReceiveServerStatus", (snapshot) => {
        netStats.lastStatusAt = performance.now();
        worldCanvas.setServerTick(snapshot.currentTick);
        hudTickRateBadge.textContent = `Live ${snapshot.tickRate} tps`;
    });

    hubConnection.on<WorldStateSnapshot>("ReceiveWorldState", (snapshot) => {
        const t0 = performance.now();
        const approxBytes = isNetLogEnabled() ? estimateJsonBytes(snapshot) : -1;
        recordWorldSnapshotArrival(snapshot.serverTick, snapshot.netSendStride ?? 1);
        worldCanvas.applyWorldSnapshot(snapshot);
        // Pure tile drips omit HUD. Hot packets that also continue a drip still refresh clock/core.
        // Drips always ship empty entities; hot opens always include at least the local entity.
        const tileOnlyDrip =
            !!snapshot.tileStream &&
            (!Array.isArray(snapshot.entities) || snapshot.entities.length === 0);
        if (!tileOnlyDrip) {
            const selfEntity = snapshot.entities.find((e) => e.characterId === snapshot.selfCharacterId);
            // null/omitted selfCore = unchanged — do not wipe the character HUD.
            if (snapshot.selfCore) {
                characterWindow.applyCoreSnapshot(snapshot.selfCore, selfEntity?.stage);
            }
            const hours = snapshot.worldTimeOfDayHours ?? 9;
            hudWorldClock.textContent = formatWorldClock(hours);
            document.body.classList.toggle(
                "valley-night",
                (hours % 24) >= 20 || (hours % 24) < 5
            );
        }
        // Zone only changes on enter/travel — never rebuild the select on every tick.
        if (snapshot.zoneId && snapshot.zoneId !== travelOptionsZoneId) {
            refreshTravelOptions(snapshot.zoneId);
        }
        logWorldStateReceive(
            snapshot,
            preferredNetQuality,
            performance.now() - t0,
            approxBytes
        );
    });

    hubConnection.onreconnecting(() => {
        netStats.phase = "reconnecting";
        renderNetworkUi();
    });

    hubConnection.onreconnected(() => {
        netStats.phase = "online";
        netStats.consecutivePingFailures = 0;
        netStats.lastStatusAt = performance.now();
        resetWorldNetCounters();
        void runPingProbe();
        renderNetworkUi();

        if (state.screen === "world" && state.activeCharacter) {
            void ensureActiveWorldSession().then((rejoined) => {
                if (!rejoined && state.screen === "world") {
                    state.activeCharacter = null;
                    navigateTo(state.currentAccount ? "character-select" : "login");
                    setFeedback(rosterMessage, "Realm reconnected — please re-enter the world.", true);
                }
            });
        }
    });

    hubConnection.onclose(() => {
        netStats.phase = "offline";
        renderNetworkUi();
        scheduleOfflineAutoRetry();
    });

    try {
        await hubConnection.start();
        netStats.phase = "online";
        netStats.consecutivePingFailures = 0;
        netStats.lastStatusAt = performance.now();
        void runPingProbe();
        renderNetworkUi();
        return true;
    } catch (error) {
        netStats.phase = "offline";
        renderNetworkUi();
        setFeedback(loginMessage, `Realm connection failed: ${(error as Error).message}`, true);
        scheduleOfflineAutoRetry();
        return false;
    }
}

async function bootClient(): Promise<void> {
    void startSignalR();

    const savedAccountId = sessionStorage.getItem(SESSION_ACCOUNT_KEY);
    if (savedAccountId) {
        try {
            const account = await getAccountById(savedAccountId);
            await enterAccountSession(account);
            return;
        } catch {
            sessionStorage.removeItem(SESSION_ACCOUNT_KEY);
        }
    }

    navigateTo("login");
}

// --- Event Bindings ---

loginForm.addEventListener("submit", (event) => {
    event.preventDefault();
    void handleSignInSubmit();
});

registerAccountButton.addEventListener("click", () => {
    void handleRegisterAccount();
});

openCreateCharButton.addEventListener("click", () => {
    navigateTo("character-create");
});

signOutButton.addEventListener("click", () => {
    signOut();
});

createCharacterForm.addEventListener("submit", (event) => {
    event.preventDefault();
    void handleCreateCharacterSubmit();
});

backToRosterButton.addEventListener("click", () => {
    navigateTo("character-select");
});

cancelCreateCharButton.addEventListener("click", () => {
    navigateTo("character-select");
});

worldLeaveButton.addEventListener("click", () => {
    void handleLeaveWorld();
});

openCharacterButton.addEventListener("click", () => {
    if (inventoryWindow.opened) {
        inventoryWindow.close();
    }
    if (skillsWindow.opened) {
        skillsWindow.close();
    }
    if (craftWindow.opened) {
        craftWindow.close();
    }
    characterWindow.toggle();
});

openInventoryButton.addEventListener("click", () => {
    if (characterWindow.opened) {
        characterWindow.close();
    }
    if (skillsWindow.opened) {
        skillsWindow.close();
    }
    if (craftWindow.opened) {
        craftWindow.close();
    }
    inventoryWindow.toggle();
});

openSkillsButton.addEventListener("click", () => {
    if (characterWindow.opened) {
        characterWindow.close();
    }
    if (inventoryWindow.opened) {
        inventoryWindow.close();
    }
    if (craftWindow.opened) {
        craftWindow.close();
    }
    skillsWindow.toggle();
});

openCraftButton.addEventListener("click", () => {
    if (characterWindow.opened) {
        characterWindow.close();
    }
    if (inventoryWindow.opened) {
        inventoryWindow.close();
    }
    if (skillsWindow.opened) {
        skillsWindow.close();
    }
    if (runeWindow.opened) {
        runeWindow.close();
    }
    closeNpcModal();
    closeQuestModal();
    craftWindow.toggle();
});

openRunesButton.addEventListener("click", () => {
    if (characterWindow.opened) {
        characterWindow.close();
    }
    if (inventoryWindow.opened) {
        inventoryWindow.close();
    }
    if (skillsWindow.opened) {
        skillsWindow.close();
    }
    if (craftWindow.opened) {
        craftWindow.close();
    }
    closeNpcModal();
    closeQuestModal();
    runeWindow.toggle();
});

retryConnectionButton.addEventListener("click", () => {
    void manualRetryConnection();
});

window.addEventListener("keydown", (event) => {
    if (state.screen !== "world") {
        return;
    }
    if (event.key === "j" || event.key === "J") {
        if (!(event.target instanceof HTMLInputElement || event.target instanceof HTMLTextAreaElement)) {
            event.preventDefault();
            openQuestModal();
            return;
        }
    }
    if (
        event.key === "Escape" &&
        (inventoryWindow.opened ||
            skillsWindow.opened ||
            craftWindow.opened ||
            runeWindow.opened ||
            npcModalOpen ||
            questModalOpen)
    ) {
        event.preventDefault();
        if (npcModalOpen) {
            closeNpcModal();
        }
        if (questModalOpen) {
            closeQuestModal();
        }
        if (inventoryWindow.opened) {
            inventoryWindow.close();
        }
        if (skillsWindow.opened) {
            skillsWindow.close();
        }
        if (craftWindow.opened) {
            craftWindow.close();
        }
        if (runeWindow.opened) {
            runeWindow.close();
        }
        return;
    }
    if (characterWindow.opened || skillsWindow.opened || craftWindow.opened || runeWindow.opened) {
        if (skillsWindow.opened && event.key.toLowerCase() === "k" && !event.repeat) {
            event.preventDefault();
            skillsWindow.close();
        }
        if (craftWindow.opened && event.key.toLowerCase() === "r" && !event.repeat) {
            event.preventDefault();
            craftWindow.close();
        }
        if (runeWindow.opened && event.key.toLowerCase() === "u" && !event.repeat) {
            event.preventDefault();
            runeWindow.close();
        }
        if (characterWindow.opened) {
            return;
        }
    }
    const target = event.target as HTMLElement | null;
    if (target && (target.tagName === "INPUT" || target.tagName === "TEXTAREA" || target.tagName === "SELECT")) {
        return;
    }
    const key = event.key.toLowerCase();
    if (key === "c" && !event.repeat) {
        event.preventDefault();
        if (inventoryWindow.opened) {
            inventoryWindow.close();
        }
        if (skillsWindow.opened) {
            skillsWindow.close();
        }
        if (craftWindow.opened) {
            craftWindow.close();
        }
        characterWindow.open();
    } else if (key === "i" && !event.repeat) {
        event.preventDefault();
        if (skillsWindow.opened) {
            skillsWindow.close();
        }
        if (craftWindow.opened) {
            craftWindow.close();
        }
        inventoryWindow.toggle();
    } else if (key === "k" && !event.repeat) {
        event.preventDefault();
        if (characterWindow.opened) {
            characterWindow.close();
        }
        if (inventoryWindow.opened) {
            inventoryWindow.close();
        }
        if (craftWindow.opened) {
            craftWindow.close();
        }
        skillsWindow.toggle();
    } else if (key === "r" && !event.repeat) {
        event.preventDefault();
        if (characterWindow.opened) {
            characterWindow.close();
        }
        if (inventoryWindow.opened) {
            inventoryWindow.close();
        }
        if (skillsWindow.opened) {
            skillsWindow.close();
        }
        if (runeWindow.opened) {
            runeWindow.close();
        }
        craftWindow.toggle();
    } else if (key === "u" && !event.repeat) {
        event.preventDefault();
        if (characterWindow.opened) {
            characterWindow.close();
        }
        if (inventoryWindow.opened) {
            inventoryWindow.close();
        }
        if (skillsWindow.opened) {
            skillsWindow.close();
        }
        if (craftWindow.opened) {
            craftWindow.close();
        }
        runeWindow.toggle();
    }
});

void bootClient();
