import {
    adminGetNpcState,
    adminResetNpcDefaults,
    adminSetGuardThreshold,
    adminSetWorldTimeOfDay,
    adminUpdateNpcTemplate,
    adminUpdateShopStock,
    getAccountById,
    loginAccount
} from "./api.js";
import {
    AccountDto,
    NpcAdminStateDto,
    NpcTemplateTuningDto,
    ServerStatusSnapshot,
    ShopTuningDto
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

interface AdminNpcsState {
    adminAccount: AccountDto | null;
    npcState: NpcAdminStateDto | null;
}

const state: AdminNpcsState = {
    adminAccount: null,
    npcState: null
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

const adminNpcMessage = byId<HTMLParagraphElement>("admin-npc-message");
const adminNpcWorldTime = byId<HTMLElement>("admin-npc-world-time");
const adminNpcWorldTimeInput = byId<HTMLInputElement>("admin-npc-world-time-input");
const adminNpcWorldTimeSave = byId<HTMLButtonElement>("admin-npc-world-time-save");
const adminNpcTemplateList = byId<HTMLElement>("admin-npc-template-list");
const adminNpcShopList = byId<HTMLElement>("admin-npc-shop-list");
const adminGuardThresholdInput = byId<HTMLInputElement>("admin-guard-threshold");
const adminGuardThresholdSave = byId<HTMLButtonElement>("admin-guard-threshold-save");
const adminNpcRefreshBtn = byId<HTMLButtonElement>("admin-npc-refresh-btn");
const adminNpcResetBtn = byId<HTMLButtonElement>("admin-npc-reset-btn");

function escapeHtml(text: string): string {
    return text
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;");
}

function setBadge(element: HTMLSpanElement, text: string, variant: "ok" | "warn" | "err"): void {
    element.className = `badge badge-${variant}`;
    element.textContent = text;
}

function setFeedback(element: HTMLParagraphElement, message: string, isError = false): void {
    element.textContent = message;
    element.className = isError ? "feedback feedback-error" : "feedback";
}

function formatUptime(totalSeconds: number): string {
    const seconds = Math.floor(totalSeconds);
    const hrs = Math.floor(seconds / 3600);
    const mins = Math.floor((seconds % 3600) / 60);
    const secs = seconds % 60;
    return `${hrs.toString().padStart(2, "0")}:${mins.toString().padStart(2, "0")}:${secs.toString().padStart(2, "0")}`;
}

function readOptionalNumber(input: HTMLInputElement): number | null {
    const raw = input.value.trim();
    if (!raw) {
        return null;
    }
    const n = Number.parseFloat(raw);
    return Number.isFinite(n) ? n : null;
}

function showAdminLogin(message = "", isError = false): void {
    state.adminAccount = null;
    adminLoginView.classList.remove("hidden");
    adminDashboardView.classList.add("hidden");
    setFeedback(adminLoginMessage, message, isError);
}

async function enterAdminDashboard(account: AccountDto): Promise<void> {
    if (!account.isAdmin) {
        showAdminLogin(
            `Access denied: "${account.displayName}" does not have admin permissions.`,
            true
        );
        return;
    }

    state.adminAccount = account;
    sessionStorage.setItem(SESSION_ACCOUNT_KEY, account.id);
    adminIdentityName.textContent = account.displayName;

    adminLoginView.classList.add("hidden");
    adminDashboardView.classList.remove("hidden");
    setFeedback(adminGlobalMessage, "");

    await refreshAll();
}

async function refreshAll(): Promise<void> {
    await refreshNpcTools();
}

async function refreshNpcTools(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }
    try {
        const snapshot = await adminGetNpcState(state.adminAccount.id);
        applyNpcAdminState(snapshot);
        setFeedback(adminNpcMessage, "");
    } catch (error) {
        setFeedback(adminNpcMessage, (error as Error).message, true);
    }
}

function applyNpcAdminState(snapshot: NpcAdminStateDto): void {
    state.npcState = snapshot;
    adminNpcWorldTime.textContent = snapshot.worldTimeOfDayHours.toFixed(1);
    adminNpcWorldTimeInput.value = snapshot.worldTimeOfDayHours.toFixed(1);
    adminGuardThresholdInput.value = String(snapshot.guardAggroThreshold);
    renderNpcTemplates(snapshot.templates);
    renderNpcShops(snapshot.shops);
}

function renderNpcTemplates(templates: NpcTemplateTuningDto[]): void {
    adminNpcTemplateList.innerHTML = "";
    for (const t of templates) {
        const card = document.createElement("div");
        card.className = "craft-recipe-card";
        card.dataset.templateId = t.templateId;
        const lootSummary = (t.loot ?? [])
            .map((l) => `${l.itemDefinitionId} ${Math.round(l.dropChance * 100)}%`)
            .join(", ") || "none";
        card.innerHTML = `
            <strong>${escapeHtml(t.displayName)}</strong>
            <p class="tuning-hint">${escapeHtml(t.role)} · ${escapeHtml(t.templateId)}</p>
            <div class="tuning-grid">
                <label class="tuning-field">Max HP
                    <input data-field="maxHealth" type="number" inputmode="decimal" min="1" max="5000" step="any" value="${t.maxHealth}" />
                </label>
                <label class="tuning-field">Kill XP
                    <input data-field="killXp" type="number" inputmode="decimal" min="0" max="100000" step="any" value="${t.killXp}" />
                </label>
                <label class="tuning-field">AI
                    <select data-field="aiBehavior">
                        ${["Aggressive", "Flee", "CallFriend", "Retaliate"].map((a) =>
                            `<option value="${a}" ${a === t.aiBehavior ? "selected" : ""}>${a}</option>`).join("")}
                    </select>
                </label>
                <label class="tuning-field">Aggro radius
                    <input data-field="aggroRadius" type="number" inputmode="decimal" min="0.5" max="40" step="any" value="${t.aggroRadius}" />
                </label>
                <label class="tuning-field">Guard radius
                    <input data-field="guardRadius" type="number" inputmode="decimal" min="1" max="40" step="any" value="${t.guardRadius}" />
                </label>
                <label class="tuning-field">Patrol radius
                    <input data-field="patrolRadius" type="number" inputmode="decimal" min="1" max="40" step="any" value="${t.patrolRadius}" />
                </label>
                <label class="tuning-field">Eat start→end
                    <input data-field="eatStartHour" type="number" inputmode="decimal" min="0" max="24" step="any" value="${t.eatStartHour ?? ""}" placeholder="off" />
                    <input data-field="eatEndHour" type="number" inputmode="decimal" min="0" max="24" step="any" value="${t.eatEndHour ?? ""}" placeholder="off" />
                </label>
                <label class="tuning-field">Sleep start→end
                    <input data-field="sleepStartHour" type="number" inputmode="decimal" min="0" max="24" step="any" value="${t.sleepStartHour ?? ""}" placeholder="off" />
                    <input data-field="sleepEndHour" type="number" inputmode="decimal" min="0" max="24" step="any" value="${t.sleepEndHour ?? ""}" placeholder="off" />
                </label>
            </div>
            <p class="tuning-hint">Loot: ${escapeHtml(lootSummary)}</p>
            <label class="tuning-field">Loot JSON
                <textarea data-field="lootJson" rows="2" style="width:100%;">${escapeHtml(JSON.stringify(t.loot ?? []))}</textarea>
            </label>
            <button type="button" class="btn-primary btn-compact" data-save-template="${escapeHtml(t.templateId)}">Save Template</button>
        `;
        adminNpcTemplateList.appendChild(card);
    }
}

function renderNpcShops(shops: ShopTuningDto[]): void {
    adminNpcShopList.innerHTML = "";
    for (const shop of shops) {
        const wrap = document.createElement("div");
        wrap.className = "craft-recipe-card";
        wrap.innerHTML = `<strong>${escapeHtml(shop.name)}</strong><p class="tuning-hint">${escapeHtml(shop.id)}</p>`;
        for (const line of shop.stock) {
            const row = document.createElement("div");
            row.className = "tuning-grid";
            row.style.marginTop = "0.45rem";
            row.innerHTML = `
                <label class="tuning-field">${escapeHtml(line.itemDefinitionId)}
                    <span class="tuning-hint">Buy / Sell / Stock</span>
                </label>
                <input data-shop="${escapeHtml(shop.id)}" data-item="${escapeHtml(line.itemDefinitionId)}" data-field="buy" type="number" min="0" step="1" value="${line.buyPriceScales}" />
                <input data-shop="${escapeHtml(shop.id)}" data-item="${escapeHtml(line.itemDefinitionId)}" data-field="sell" type="number" min="0" step="1" value="${line.sellPriceScales}" />
                <input data-shop="${escapeHtml(shop.id)}" data-item="${escapeHtml(line.itemDefinitionId)}" data-field="stock" type="number" min="0" step="1" value="${line.stockQuantity}" />
                <button type="button" class="btn-secondary btn-compact" data-save-shop-line="${escapeHtml(shop.id)}" data-item="${escapeHtml(line.itemDefinitionId)}">Save</button>
            `;
            wrap.appendChild(row);
        }
        adminNpcShopList.appendChild(wrap);
    }
}

function updateServerStatus(snapshot: ServerStatusSnapshot): void {
    tickValue.textContent = snapshot.currentTick.toLocaleString();
    tickRateValue.textContent = `${snapshot.tickRate} tps`;
    activePlayersValue.textContent = snapshot.activePlayerCount.toString();
    uptimeValue.textContent = formatUptime(snapshot.serverUptimeSeconds);
    setBadge(
        dbBadge,
        snapshot.databaseConnected ? "Connected" : "Offline",
        snapshot.databaseConnected ? "ok" : "err"
    );
}

async function startSignalR(): Promise<void> {
    if (typeof signalR === "undefined") {
        setBadge(signalrBadge, "Client Error", "err");
        return;
    }

    setBadge(signalrBadge, "Connecting...", "warn");

    const connection = new signalR.HubConnectionBuilder()
        .withUrl("/gamehub")
        .withAutomaticReconnect()
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    connection.on<ServerStatusSnapshot>("ReceiveServerStatus", updateServerStatus);
    connection.onreconnecting(() => setBadge(signalrBadge, "Reconnecting...", "warn"));
    connection.onreconnected(() => setBadge(signalrBadge, "Connected", "ok"));
    connection.onclose(() => setBadge(signalrBadge, "Disconnected", "err"));

    try {
        await connection.start();
        setBadge(signalrBadge, "Connected", "ok");
    } catch (error) {
        setBadge(signalrBadge, "Disconnected", "err");
        setFeedback(adminGlobalMessage, `SignalR failed: ${(error as Error).message}`, true);
    }
}

async function bootAdmin(): Promise<void> {
    void startSignalR();

    const savedAccountId = sessionStorage.getItem(SESSION_ACCOUNT_KEY);
    if (savedAccountId) {
        try {
            const account = await getAccountById(savedAccountId);
            if (account.isAdmin) {
                await enterAdminDashboard(account);
                return;
            }
            showAdminLogin(
                `Signed in as "${account.displayName}", which does not have admin permissions. Sign in with an admin account below.`,
                true
            );
            return;
        } catch {
            sessionStorage.removeItem(SESSION_ACCOUNT_KEY);
        }
    }

    showAdminLogin();
}

adminLoginForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    const name = adminLoginInput.value.trim();
    if (!name) {
        setFeedback(adminLoginMessage, "Enter an admin account name.", true);
        return;
    }

    try {
        const account = await loginAccount(name);
        await enterAdminDashboard(account);
    } catch (error) {
        setFeedback(adminLoginMessage, (error as Error).message, true);
    }
});

adminSignOutBtn.addEventListener("click", () => {
    sessionStorage.removeItem(SESSION_ACCOUNT_KEY);
    adminLoginInput.value = "";
    showAdminLogin("Signed out of Admin Console.");
});

adminRefreshAllBtn.addEventListener("click", () => {
    void refreshAll();
});

adminNpcRefreshBtn.addEventListener("click", () => {
    void refreshNpcTools();
});

adminNpcResetBtn.addEventListener("click", async () => {
    if (!state.adminAccount) {
        return;
    }
    try {
        const res = await adminResetNpcDefaults(state.adminAccount.id);
        applyNpcAdminState(res.state);
        setFeedback(adminNpcMessage, res.message);
    } catch (error) {
        setFeedback(adminNpcMessage, (error as Error).message, true);
    }
});

adminGuardThresholdSave.addEventListener("click", async () => {
    if (!state.adminAccount) {
        return;
    }
    const threshold = Number.parseFloat(adminGuardThresholdInput.value);
    if (!Number.isFinite(threshold)) {
        setFeedback(adminNpcMessage, "Guard threshold must be a number.", true);
        return;
    }
    try {
        const res = await adminSetGuardThreshold(state.adminAccount.id, threshold);
        applyNpcAdminState(res.state);
        setFeedback(adminNpcMessage, res.message);
    } catch (error) {
        setFeedback(adminNpcMessage, (error as Error).message, true);
    }
});

adminNpcWorldTimeSave.addEventListener("click", async () => {
    if (!state.adminAccount) {
        return;
    }
    const hours = Number.parseFloat(adminNpcWorldTimeInput.value);
    if (!Number.isFinite(hours)) {
        setFeedback(adminNpcMessage, "World time must be a number (0–24).", true);
        return;
    }
    try {
        const res = await adminSetWorldTimeOfDay(state.adminAccount.id, hours);
        applyNpcAdminState(res.state);
        setFeedback(adminNpcMessage, res.message);
    } catch (error) {
        setFeedback(adminNpcMessage, (error as Error).message, true);
    }
});

adminNpcTemplateList.addEventListener("click", async (event) => {
    const target = event.target as HTMLElement;
    const btn = target.closest<HTMLButtonElement>("[data-save-template]");
    if (!btn || !state.adminAccount) {
        return;
    }
    const templateId = btn.dataset.saveTemplate;
    const card = btn.closest<HTMLElement>("[data-template-id]");
    if (!templateId || !card) {
        return;
    }

    const num = (field: string) => {
        const el = card.querySelector<HTMLInputElement>(`[data-field="${field}"]`);
        return el ? Number.parseFloat(el.value) : Number.NaN;
    };
    const ai = card.querySelector<HTMLSelectElement>('[data-field="aiBehavior"]')?.value ?? "Retaliate";
    const eatStart = readOptionalNumber(card.querySelector<HTMLInputElement>('[data-field="eatStartHour"]')!);
    const eatEnd = readOptionalNumber(card.querySelector<HTMLInputElement>('[data-field="eatEndHour"]')!);
    const sleepStart = readOptionalNumber(card.querySelector<HTMLInputElement>('[data-field="sleepStartHour"]')!);
    const sleepEnd = readOptionalNumber(card.querySelector<HTMLInputElement>('[data-field="sleepEndHour"]')!);
    let loot: unknown = [];
    try {
        loot = JSON.parse(card.querySelector<HTMLTextAreaElement>('[data-field="lootJson"]')?.value || "[]");
    } catch {
        setFeedback(adminNpcMessage, "Loot JSON is invalid.", true);
        return;
    }

    const payload: Record<string, unknown> = {
        maxHealth: num("maxHealth"),
        killXp: num("killXp"),
        aiBehavior: ai,
        aggroRadius: num("aggroRadius"),
        guardRadius: num("guardRadius"),
        patrolRadius: num("patrolRadius"),
        loot,
        clearEat: eatStart === null || eatEnd === null,
        clearSleep: sleepStart === null || sleepEnd === null
    };
    if (eatStart !== null) {
        payload.eatStartHour = eatStart;
    }
    if (eatEnd !== null) {
        payload.eatEndHour = eatEnd;
    }
    if (sleepStart !== null) {
        payload.sleepStartHour = sleepStart;
    }
    if (sleepEnd !== null) {
        payload.sleepEndHour = sleepEnd;
    }

    try {
        const res = await adminUpdateNpcTemplate(state.adminAccount.id, templateId, payload);
        applyNpcAdminState(res.state);
        setFeedback(adminNpcMessage, res.message);
    } catch (error) {
        setFeedback(adminNpcMessage, (error as Error).message, true);
    }
});

adminNpcShopList.addEventListener("click", async (event) => {
    const target = event.target as HTMLElement;
    const btn = target.closest<HTMLButtonElement>("[data-save-shop-line]");
    if (!btn || !state.adminAccount) {
        return;
    }
    const shopId = btn.dataset.saveShopLine;
    const itemId = btn.dataset.item;
    if (!shopId || !itemId) {
        return;
    }
    const row = btn.parentElement;
    if (!row) {
        return;
    }
    const buy = Number.parseInt(row.querySelector<HTMLInputElement>('[data-field="buy"]')?.value ?? "0", 10);
    const sell = Number.parseInt(row.querySelector<HTMLInputElement>('[data-field="sell"]')?.value ?? "0", 10);
    const stock = Number.parseInt(row.querySelector<HTMLInputElement>('[data-field="stock"]')?.value ?? "0", 10);
    try {
        const res = await adminUpdateShopStock(state.adminAccount.id, shopId, {
            itemDefinitionId: itemId,
            buyPriceScales: buy,
            sellPriceScales: sell,
            stockQuantity: stock
        });
        applyNpcAdminState(res.state);
        setFeedback(adminNpcMessage, res.message);
    } catch (error) {
        setFeedback(adminNpcMessage, (error as Error).message, true);
    }
});

void bootAdmin();
