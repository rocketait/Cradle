import {
    adminCreateAccount,
    adminDeleteAccount,
    adminDeleteCharacter,
    adminGetAccounts,
    adminGetCharacters,
    adminGetSessions,
    adminGrantItem,
    adminSetAdminStatus,
    adminSplitCore,
    adminUpdateCultivation,
    AdminCultivationUpdatePayload,
    getAccountById,
    loginAccount
} from "./api.js";
import {
    AccountDto,
    ActiveSessionDto,
    PlayerCharacterDto,
    PlayerCoreDto,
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

const AURA_ASPECTS = ["Pure", "Fire", "Earth", "Wind", "Water", "Force", "Life", "Sword", "Light", "Dreams", "Venom", "Heat"] as const;

const GRANT_PRESETS: Array<{ id: string; label: string; quantity: number }> = [
    { id: "wooden-bucket", label: "Wooden Bucket", quantity: 1 },
    { id: "twin-iron-daggers", label: "Twin Iron Daggers", quantity: 1 },
    { id: "iron-greatsword", label: "Iron Greatsword", quantity: 1 },
    { id: "iron-cleaver", label: "Iron Cleaver", quantity: 1 },
    { id: "condensed-stone", label: "Condensed Stone ×10", quantity: 10 },
    { id: "rough-stone", label: "Rough Stone ×10", quantity: 10 },
    { id: "cut-wood", label: "Cut Wood ×10", quantity: 10 },
    { id: "dirt", label: "Dirt ×20", quantity: 20 },
    { id: "iron-hammer", label: "Iron Hammer", quantity: 1 }
];

interface AdminPlayersState {
    adminAccount: AccountDto | null;
    accounts: AccountDto[];
    sessions: ActiveSessionDto[];
    inspectedAccountId: string | null;
    inspectedCharacters: PlayerCharacterDto[];
    searchQuery: string;
    lastActivePlayerCount: number;
}

const state: AdminPlayersState = {
    adminAccount: null,
    accounts: [],
    sessions: [],
    inspectedAccountId: null,
    inspectedCharacters: [],
    searchQuery: "",
    lastActivePlayerCount: -1
};

const MAX_CORES = 3;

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

const sessionCountLabel = byId<HTMLSpanElement>("session-count-label");
const refreshSessionsBtn = byId<HTMLButtonElement>("refresh-sessions-btn");
const adminSessionsList = byId<HTMLUListElement>("admin-sessions-list");

const accountCountLabel = byId<HTMLSpanElement>("account-count-label");
const adminCreateAccountForm = byId<HTMLFormElement>("admin-create-account-form");
const adminNewAccountInput = byId<HTMLInputElement>("admin-new-account-input");
const adminNewAccountIsAdmin = byId<HTMLInputElement>("admin-new-account-isadmin");
const adminAccountSearch = byId<HTMLInputElement>("admin-account-search");
const adminAccountsMessage = byId<HTMLParagraphElement>("admin-accounts-message");
const adminAccountsList = byId<HTMLUListElement>("admin-accounts-list");

const inspectedAccountLabel = byId<HTMLSpanElement>("inspected-account-label");
const adminCharactersMessage = byId<HTMLParagraphElement>("admin-characters-message");
const adminCharactersList = byId<HTMLUListElement>("admin-characters-list");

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

function formatTimestamp(iso: string): string {
    const date = new Date(iso);
    if (Number.isNaN(date.getTime())) {
        return iso;
    }
    return date.toLocaleString();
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
    await Promise.all([refreshSessions(), refreshAccounts()]);
    if (state.inspectedAccountId) {
        await inspectAccount(state.inspectedAccountId);
    }
}

function parseAspectMix(json: string | null | undefined, fallback: string): { primary: string; secondary: string; secondaryWeight: number } {
    try {
        const parsed = JSON.parse(json || "{}") as Record<string, number>;
        const entries = Object.entries(parsed)
            .filter(([, w]) => typeof w === "number" && w > 0)
            .sort((a, b) => b[1] - a[1]);
        if (entries.length === 0) {
            return { primary: fallback, secondary: "", secondaryWeight: 0.4 };
        }
        const [primary, primaryW] = entries[0];
        if (entries.length === 1) {
            return { primary, secondary: "", secondaryWeight: 0.4 };
        }
        const [secondary, secondaryW] = entries[1];
        const total = primaryW + secondaryW;
        return {
            primary,
            secondary,
            secondaryWeight: total > 0 ? Math.round((secondaryW / total) * 100) / 100 : 0.4
        };
    } catch {
        return { primary: fallback, secondary: "", secondaryWeight: 0.4 };
    }
}

function resolveCores(character: PlayerCharacterDto): PlayerCoreDto[] {
    if (character.cores && character.cores.length > 0) {
        return [...character.cores].sort((a, b) => a.coreIndex - b.coreIndex);
    }

    return [
        {
            id: character.activeCoreId ?? character.id,
            characterId: character.id,
            coreIndex: 0,
            name: "Primary Core",
            aspectCompositionJson: JSON.stringify({ [character.coreAspect]: 1 }),
            activeCyclingTechnique: "",
            madraCurrent: character.madraCurrent,
            madraMax: character.madraMax,
            coreDensity: character.coreDensity
        }
    ];
}

function isActiveCore(character: PlayerCharacterDto, core: PlayerCoreDto): boolean {
    if (character.activeCoreId) {
        return character.activeCoreId === core.id;
    }
    return core.coreIndex === 0;
}

async function refreshSessions(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        state.sessions = await adminGetSessions(state.adminAccount.id);
        renderSessions();
    } catch (error) {
        setFeedback(adminGlobalMessage, (error as Error).message, true);
    }
}

function renderSessions(): void {
    sessionCountLabel.textContent = state.sessions.length.toString();
    adminSessionsList.innerHTML = "";

    if (state.sessions.length === 0) {
        adminSessionsList.innerHTML = `<li class="empty-item">No players are currently in-world.</li>`;
        return;
    }

    for (const session of state.sessions) {
        const li = document.createElement("li");
        li.className = "list-item";
        li.innerHTML = `
            <div class="item-main">
                <strong>${escapeHtml(session.characterName)}</strong>
                <span class="meta">
                    Zone: ${escapeHtml(session.zoneId)} &bull;
                    Pos: (${session.x.toFixed(1)}, ${session.y.toFixed(1)}) &bull;
                    Entered: ${escapeHtml(formatTimestamp(session.enteredAtUtc))}
                </span>
            </div>
            <div class="item-actions">
                <button type="button" class="btn-secondary" data-action="inspect-owner">Inspect Account</button>
            </div>
        `;

        li.querySelector<HTMLButtonElement>('[data-action="inspect-owner"]')?.addEventListener("click", () => {
            void inspectAccount(session.accountId);
        });

        adminSessionsList.appendChild(li);
    }
}

async function refreshAccounts(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        state.accounts = await adminGetAccounts(state.adminAccount.id);
        renderAccounts();
    } catch (error) {
        setFeedback(adminAccountsMessage, (error as Error).message, true);
    }
}

function renderAccounts(): void {
    const query = state.searchQuery.trim().toLowerCase();
    const filtered = query
        ? state.accounts.filter((a) => a.displayName.toLowerCase().includes(query))
        : state.accounts;

    accountCountLabel.textContent = state.accounts.length.toString();
    adminAccountsList.innerHTML = "";

    if (filtered.length === 0) {
        adminAccountsList.innerHTML = `<li class="empty-item">No matching accounts found.</li>`;
        return;
    }

    for (const account of filtered) {
        const isSelf = state.adminAccount?.id === account.id;
        const isSelected = state.inspectedAccountId === account.id;
        const roleBadge = account.isAdmin
            ? `<span class="badge badge-admin">Admin</span>`
            : `<span class="badge badge-muted">Player</span>`;

        const li = document.createElement("li");
        li.className = isSelected ? "list-item selected" : "list-item";
        li.innerHTML = `
            <div class="item-main">
                <div class="row-title">
                    <strong>${escapeHtml(account.displayName)}</strong>
                    ${roleBadge}
                    ${isSelf ? `<span class="badge badge-ok">You</span>` : ""}
                </div>
                <span class="meta">
                    Legacy: ${escapeHtml(account.highestStageReached)} &bull;
                    Created: ${escapeHtml(formatTimestamp(account.createdAt))}
                </span>
            </div>
            <div class="item-actions">
                <button type="button" class="btn-secondary" data-action="inspect">Characters</button>
                <button
                    type="button"
                    class="${account.isAdmin ? "btn-secondary" : "btn-primary"}"
                    data-action="toggle-admin"
                    ${isSelf ? 'disabled title="Cannot revoke your own admin permissions"' : ""}
                >
                    ${account.isAdmin ? "Revoke Admin" : "Make Admin"}
                </button>
                <button
                    type="button"
                    class="btn-danger-outline"
                    data-action="delete"
                    ${isSelf ? 'disabled title="Cannot delete your currently signed-in admin account"' : ""}
                >
                    Delete
                </button>
            </div>
        `;

        li.addEventListener("click", () => {
            void inspectAccount(account.id);
        });

        li.querySelector<HTMLButtonElement>('[data-action="inspect"]')?.addEventListener("click", (event) => {
            event.stopPropagation();
            void inspectAccount(account.id);
        });

        li.querySelector<HTMLButtonElement>('[data-action="toggle-admin"]')?.addEventListener("click", (event) => {
            event.stopPropagation();
            void handleToggleAdmin(account);
        });

        li.querySelector<HTMLButtonElement>('[data-action="delete"]')?.addEventListener("click", (event) => {
            event.stopPropagation();
            void handleDeleteAccount(account);
        });

        adminAccountsList.appendChild(li);
    }
}

async function inspectAccount(accountId: string): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    state.inspectedAccountId = accountId;
    renderAccounts();

    const account = state.accounts.find((a) => a.id === accountId);
    inspectedAccountLabel.textContent = account ? account.displayName : accountId;
    setFeedback(adminCharactersMessage, "");

    try {
        state.inspectedCharacters = await adminGetCharacters(state.adminAccount.id, accountId);
        renderInspectedCharacters();
    } catch (error) {
        setFeedback(adminCharactersMessage, (error as Error).message, true);
    }
}

function aspectOptionsHtml(selected: string, includeBlank = false): string {
    const blank = includeBlank
        ? `<option value="" ${selected ? "" : "selected"}>None</option>`
        : "";
    const options = AURA_ASPECTS.map(
        (a) => `<option value="${a}" ${a === selected ? "selected" : ""}>${a}</option>`
    ).join("");
    return blank + options;
}

function renderInspectedCharacters(): void {
    adminCharactersList.innerHTML = "";

    if (!state.inspectedAccountId) {
        adminCharactersList.innerHTML =
            `<li class="empty-item">Select an account on the left to inspect or manage its characters.</li>`;
        return;
    }

    if (state.inspectedCharacters.length === 0) {
        adminCharactersList.innerHTML =
            `<li class="empty-item">This account has no characters.</li>`;
        return;
    }

    for (const character of state.inspectedCharacters) {
        const cores = resolveCores(character);
        const stageCeiling = character.stage === "Copper" ? 200 : 100;
        const canSplit = cores.length < MAX_CORES;
        const grantOptions = GRANT_PRESETS.map(
            (g) => `<option value="${g.id}" data-qty="${g.quantity}">${escapeHtml(g.label)}</option>`
        ).join("");

        const coreCards = cores
            .map((core) => {
                const mix = parseAspectMix(core.aspectCompositionJson, character.coreAspect);
                const active = isActiveCore(character, core);
                return `
                <div class="admin-core-card" data-core-id="${escapeHtml(core.id)}">
                    <div class="admin-core-card-head">
                        <strong>#${core.coreIndex} ${escapeHtml(core.name || "Core")}</strong>
                        ${active ? `<span class="badge badge-ok">Active</span>` : ""}
                        ${
                            active
                                ? ""
                                : `<button type="button" class="btn-secondary btn-compact" data-action="activate-core">Activate</button>`
                        }
                    </div>
                    <div class="admin-core-grid">
                        <label class="admin-field">
                            <span>Primary</span>
                            <select class="compact-select" data-field="aspect">${aspectOptionsHtml(mix.primary)}</select>
                        </label>
                        <label class="admin-field">
                            <span>Secondary</span>
                            <select class="compact-select" data-field="secondary">${aspectOptionsHtml(mix.secondary, true)}</select>
                        </label>
                        <label class="admin-field">
                            <span>2nd wt</span>
                            <input class="compact-input" data-field="secondaryWeight" type="number" min="0.15" max="0.5" step="any" value="${mix.secondaryWeight}" />
                        </label>
                        <label class="admin-field">
                            <span>Density</span>
                            <input class="compact-input" data-field="density" type="number" min="0" max="${stageCeiling}" step="any" value="${core.coreDensity.toFixed(1)}" />
                        </label>
                        <label class="admin-field">
                            <span>Madra</span>
                            <input class="compact-input" data-field="madraCurrent" type="number" step="any" value="${core.madraCurrent.toFixed(1)}" />
                        </label>
                        <label class="admin-field">
                            <span>MadraMax</span>
                            <input class="compact-input" data-field="madraMax" type="number" min="1" step="any" value="${core.madraMax.toFixed(1)}" />
                        </label>
                    </div>
                    <div class="admin-core-actions">
                        <button type="button" class="btn-secondary btn-compact" data-action="fill-density">Max dens</button>
                        <button type="button" class="btn-secondary btn-compact" data-action="fill-madra">Fill madra</button>
                        <button type="button" class="btn-primary btn-compact" data-action="apply-core">Apply core</button>
                    </div>
                </div>`;
            })
            .join("");

        const li = document.createElement("li");
        li.className = "list-item list-item-column admin-char-card";
        li.innerHTML = `
            <div class="char-inspect-top">
                <div class="item-main">
                    <strong>${escapeHtml(character.name)}</strong>
                    <span class="meta">
                        ${escapeHtml(character.zoneId)}
                        (${character.x.toFixed(1)}, ${character.y.toFixed(1)}, z${(character.z ?? 0).toFixed(2)})
                    </span>
                </div>
                <button type="button" class="btn-danger-outline btn-compact" data-action="delete-char">Delete</button>
            </div>

            <div class="admin-body-grid">
                <label class="admin-field">
                    <span>Stage</span>
                    <select class="compact-select" data-field="stage">
                        <option value="Foundation" ${character.stage === "Foundation" ? "selected" : ""}>Foundation</option>
                        <option value="Copper" ${character.stage === "Copper" ? "selected" : ""}>Copper</option>
                    </select>
                </label>
                <label class="admin-field">
                    <span>HP</span>
                    <input class="compact-input" data-field="health" type="number" min="0" step="any" value="${(character.health ?? character.maxHealth ?? 100).toFixed(1)}" />
                </label>
                <label class="admin-field">
                    <span>Heat</span>
                    <input class="compact-input" data-field="channelHeat" type="number" min="0" max="100" step="any" value="${character.channelHeat.toFixed(1)}" />
                </label>
                <label class="admin-field">
                    <span>X</span>
                    <input class="compact-input" data-field="x" type="number" step="any" value="${character.x.toFixed(2)}" />
                </label>
                <label class="admin-field">
                    <span>Y</span>
                    <input class="compact-input" data-field="y" type="number" step="any" value="${character.y.toFixed(2)}" />
                </label>
                <label class="admin-field">
                    <span>Z</span>
                    <input class="compact-input" data-field="z" type="number" step="any" value="${(character.z ?? 0).toFixed(3)}" />
                </label>
                <label class="admin-field">
                    <span>Clan (admin)</span>
                    <select class="compact-select" data-field="clanId">
                        <option value="clanless" ${(character.clanId ?? "clanless") === "clanless" ? "selected" : ""}>Clanless</option>
                        <option value="wei" ${character.clanId === "wei" ? "selected" : ""}>Wei</option>
                        <option value="li" ${character.clanId === "li" ? "selected" : ""}>Li</option>
                        <option value="kazan" ${character.clanId === "kazan" ? "selected" : ""}>Kazan</option>
                    </select>
                </label>
                <label class="admin-field">
                    <span>School (admin)</span>
                    <select class="compact-select" data-field="schoolId">
                        <option value="" ${!character.schoolId ? "selected" : ""}>None</option>
                        <option value="heavens-glory" ${character.schoolId === "heavens-glory" ? "selected" : ""}>Heaven's Glory</option>
                        <option value="golden-sword" ${character.schoolId === "golden-sword" ? "selected" : ""}>Golden Sword</option>
                        <option value="fallen-leaf" ${character.schoolId === "fallen-leaf" ? "selected" : ""}>Fallen Leaf</option>
                        <option value="holy-wind" ${character.schoolId === "holy-wind" ? "selected" : ""}>Holy Wind</option>
                    </select>
                </label>
            </div>

            <div class="admin-inline-actions">
                <button type="button" class="btn-secondary btn-compact" data-action="fill-health">Fill HP</button>
                <button type="button" class="btn-secondary btn-compact" data-action="clear-burn">Clear burn</button>
                <button type="button" class="btn-primary btn-compact" data-action="apply-body">Apply body</button>
            </div>

            <div class="admin-cores-header">
                <strong>Cores ${cores.length}/${MAX_CORES}</strong>
                <button type="button" class="btn-primary btn-compact" data-action="split-core" ${canSplit ? "" : "disabled"}>
                    ${canSplit ? "Add / Split Core" : "Max cores"}
                </button>
            </div>
            <div class="admin-cores-stack">${coreCards}</div>

            <div class="admin-grant-row">
                <select class="compact-select" data-field="grantItem">${grantOptions}</select>
                <button type="button" class="btn-secondary btn-compact" data-action="grant-selected">Grant</button>
            </div>
        `;

        li.querySelector<HTMLButtonElement>('[data-action="delete-char"]')?.addEventListener("click", () => {
            void handleDeleteCharacter(character);
        });

        li.querySelector<HTMLButtonElement>('[data-action="apply-body"]')?.addEventListener("click", () => {
            void handleUpdateCultivation(character, readBodyForm(li));
        });

        li.querySelector<HTMLButtonElement>('[data-action="fill-health"]')?.addEventListener("click", () => {
            const payload = readBodyForm(li);
            payload.fillHealth = true;
            void handleUpdateCultivation(character, payload);
        });

        li.querySelector<HTMLButtonElement>('[data-action="clear-burn"]')?.addEventListener("click", () => {
            const payload = readBodyForm(li);
            payload.clearChannelBurn = true;
            payload.channelHeat = 0;
            void handleUpdateCultivation(character, payload);
        });

        li.querySelector<HTMLButtonElement>('[data-action="split-core"]')?.addEventListener("click", () => {
            void handleSplitCore(character);
        });

        li.querySelector<HTMLButtonElement>('[data-action="grant-selected"]')?.addEventListener("click", () => {
            const select = li.querySelector<HTMLSelectElement>('[data-field="grantItem"]');
            if (!select) {
                return;
            }
            const option = select.selectedOptions[0];
            const qty = Number.parseInt(option?.dataset.qty ?? "1", 10);
            void handleGrantItem(character, select.value, qty);
        });

        li.querySelectorAll<HTMLElement>(".admin-core-card").forEach((card) => {
            const coreId = card.dataset.coreId;
            if (!coreId) {
                return;
            }

            card.querySelector<HTMLButtonElement>('[data-action="apply-core"]')?.addEventListener("click", () => {
                void handleUpdateCultivation(character, {
                    ...readCoreForm(card, coreId),
                    stage: li.querySelector<HTMLSelectElement>('[data-field="stage"]')?.value
                });
            });

            card.querySelector<HTMLButtonElement>('[data-action="fill-density"]')?.addEventListener("click", () => {
                const stage = li.querySelector<HTMLSelectElement>('[data-field="stage"]')?.value ?? character.stage;
                void handleUpdateCultivation(character, {
                    ...readCoreForm(card, coreId),
                    stage,
                    coreDensity: stage === "Copper" ? 200 : 100
                });
            });

            card.querySelector<HTMLButtonElement>('[data-action="fill-madra"]')?.addEventListener("click", () => {
                void handleUpdateCultivation(character, {
                    ...readCoreForm(card, coreId),
                    fillMadra: true
                });
            });

            card.querySelector<HTMLButtonElement>('[data-action="activate-core"]')?.addEventListener("click", () => {
                void handleUpdateCultivation(character, {
                    coreId,
                    activateCore: true
                });
            });
        });

        adminCharactersList.appendChild(li);
    }
}

function readNumber(root: HTMLElement, field: string): number | undefined {
    const raw = root.querySelector<HTMLInputElement>(`[data-field="${field}"]`)?.value.trim() ?? "";
    if (!raw) {
        return undefined;
    }
    const n = Number.parseFloat(raw);
    return Number.isFinite(n) ? n : undefined;
}

function readBodyForm(li: HTMLElement): AdminCultivationUpdatePayload {
    const schoolId = li.querySelector<HTMLSelectElement>('[data-field="schoolId"]')?.value ?? "";
    return {
        stage: li.querySelector<HTMLSelectElement>('[data-field="stage"]')?.value,
        health: readNumber(li, "health"),
        channelHeat: readNumber(li, "channelHeat"),
        x: readNumber(li, "x"),
        y: readNumber(li, "y"),
        z: readNumber(li, "z"),
        clanId: li.querySelector<HTMLSelectElement>('[data-field="clanId"]')?.value ?? "clanless",
        schoolId: schoolId || null,
        clearSchool: !schoolId
    };
}

function readCoreForm(card: HTMLElement, coreId: string): AdminCultivationUpdatePayload {
    const coreAspect = card.querySelector<HTMLSelectElement>('[data-field="aspect"]')?.value;
    const secondaryRaw = card.querySelector<HTMLSelectElement>('[data-field="secondary"]')?.value ?? "";
    const secondaryAspect = secondaryRaw || null;
    return {
        coreId,
        coreAspect,
        secondaryAspect,
        secondaryWeight: secondaryAspect ? readNumber(card, "secondaryWeight") : undefined,
        coreDensity: readNumber(card, "density"),
        madraCurrent: readNumber(card, "madraCurrent"),
        madraMax: readNumber(card, "madraMax")
    };
}

async function handleUpdateCultivation(
    character: PlayerCharacterDto,
    payload: AdminCultivationUpdatePayload
): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        const updated = await adminUpdateCultivation(state.adminAccount.id, character.id, payload);
        const coreCount = updated.cores?.length ?? 1;
        setFeedback(
            adminCharactersMessage,
            `Updated ${updated.name}: ${updated.stage} / ${updated.coreAspect} · ${coreCount} core(s) · HP ${(updated.health ?? 0).toFixed(0)}/${(updated.maxHealth ?? 0).toFixed(0)}.`
        );
        if (state.inspectedAccountId) {
            await inspectAccount(state.inspectedAccountId);
        }
        await refreshSessions();
    } catch (error) {
        setFeedback(adminCharactersMessage, (error as Error).message, true);
    }
}

async function handleSplitCore(character: PlayerCharacterDto): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        const result = await adminSplitCore(state.adminAccount.id, character.id);
        setFeedback(adminCharactersMessage, result.message);
        if (state.inspectedAccountId) {
            await inspectAccount(state.inspectedAccountId);
        }
        await refreshSessions();
    } catch (error) {
        setFeedback(adminCharactersMessage, (error as Error).message, true);
    }
}

async function handleGrantItem(character: PlayerCharacterDto, itemDefinitionId: string, quantity: number): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        const result = await adminGrantItem(state.adminAccount.id, character.id, {
            itemDefinitionId,
            quantity
        });
        setFeedback(adminCharactersMessage, result.message || `Granted ${quantity}× ${itemDefinitionId} to ${character.name}.`);
    } catch (error) {
        setFeedback(adminCharactersMessage, (error as Error).message, true);
    }
}

async function handleToggleAdmin(account: AccountDto): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    const nextIsAdmin = !account.isAdmin;
    const actionLabel = nextIsAdmin ? "grant Admin permissions to" : "revoke Admin permissions from";
    if (!window.confirm(`Are you sure you want to ${actionLabel} "${account.displayName}"?`)) {
        return;
    }

    try {
        const updated = await adminSetAdminStatus(state.adminAccount.id, account.id, nextIsAdmin);
        setFeedback(
            adminAccountsMessage,
            updated.isAdmin
                ? `Granted Admin permissions to "${updated.displayName}".`
                : `Revoked Admin permissions from "${updated.displayName}".`
        );
        await refreshAccounts();
    } catch (error) {
        setFeedback(adminAccountsMessage, (error as Error).message, true);
    }
}

async function handleDeleteAccount(account: AccountDto): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    const confirmed = window.confirm(
        `Delete account "${account.displayName}" and ALL of its characters? This cannot be undone.`
    );
    if (!confirmed) {
        return;
    }

    try {
        await adminDeleteAccount(state.adminAccount.id, account.id);

        if (state.inspectedAccountId === account.id) {
            state.inspectedAccountId = null;
            state.inspectedCharacters = [];
            inspectedAccountLabel.textContent = "None Selected";
            renderInspectedCharacters();
        }

        setFeedback(adminAccountsMessage, `Deleted account "${account.displayName}".`);
        await Promise.all([refreshAccounts(), refreshSessions()]);
    } catch (error) {
        setFeedback(adminAccountsMessage, (error as Error).message, true);
    }
}

async function handleDeleteCharacter(character: PlayerCharacterDto): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    if (!window.confirm(`Delete character "${character.name}"? This cannot be undone.`)) {
        return;
    }

    try {
        await adminDeleteCharacter(state.adminAccount.id, character.id);
        setFeedback(adminCharactersMessage, `Deleted character "${character.name}".`);
        if (state.inspectedAccountId) {
            await inspectAccount(state.inspectedAccountId);
        }
        await refreshSessions();
    } catch (error) {
        setFeedback(adminCharactersMessage, (error as Error).message, true);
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

    if (state.adminAccount && snapshot.activePlayerCount !== state.lastActivePlayerCount) {
        state.lastActivePlayerCount = snapshot.activePlayerCount;
        void refreshSessions();
    }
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

refreshSessionsBtn.addEventListener("click", () => {
    void refreshSessions();
});

adminCreateAccountForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    if (!state.adminAccount) {
        return;
    }

    const name = adminNewAccountInput.value.trim();
    if (!name) {
        setFeedback(adminAccountsMessage, "Enter a display name.", true);
        return;
    }

    try {
        const created = await adminCreateAccount(
            state.adminAccount.id,
            name,
            adminNewAccountIsAdmin.checked
        );
        adminNewAccountInput.value = "";
        adminNewAccountIsAdmin.checked = false;
        setFeedback(
            adminAccountsMessage,
            `Created ${created.isAdmin ? "Admin" : "Player"} account "${created.displayName}".`
        );
        await refreshAccounts();
    } catch (error) {
        setFeedback(adminAccountsMessage, (error as Error).message, true);
    }
});

adminAccountSearch.addEventListener("input", () => {
    state.searchQuery = adminAccountSearch.value;
    renderAccounts();
});

void bootAdmin();
