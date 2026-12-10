import {
    createCharacter,
    deleteCharacter,
    getAccountById,
    getCharacters,
    loginAccount,
    registerAccount
} from "./api.js";
import {
    AccountDto,
    BreakthroughResult,
    CoreOperationResult,
    EnterWorldResult,
    PlayerCharacterDto,
    ServerStatusSnapshot,
    WorldStateSnapshot
} from "./models.js";
import { WorldCanvasRenderer } from "./worldCanvas.js";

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

function byId<T extends HTMLElement>(id: string): T {
    const element = document.getElementById(id);
    if (!element) {
        throw new Error(`Missing required DOM element #${id}`);
    }
    return element as T;
}

// Header elements
const signalrBadge = byId<HTMLSpanElement>("signalr-badge");
const headerAdminLink = byId<HTMLAnchorElement>("header-admin-link");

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
const createCharMessage = byId<HTMLParagraphElement>("create-char-message");
const backToRosterButton = byId<HTMLButtonElement>("back-to-roster-btn");
const cancelCreateCharButton = byId<HTMLButtonElement>("cancel-create-char-btn");

// World Canvas & HUD controls
function sendMovementInput(moveX: number, moveY: number): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    void hubConnection.invoke("SendInput", moveX, moveY).catch(() => {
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

function castStriker(): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    void hubConnection.invoke("CastStriker").catch(() => {
        // Ignore transient send errors.
    });
}

function selectCore(coreId: string): void {
    if (!hubConnection || hubConnection.state !== "Connected") {
        return;
    }

    void hubConnection.invoke<CoreOperationResult>("SelectCore", coreId).catch(() => {
        // Ignore transient send errors.
    });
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

const worldCanvas = new WorldCanvasRenderer(
    byId<HTMLCanvasElement>("world-canvas"),
    {
        characterName: byId<HTMLElement>("hud-character-name"),
        coreAspectBadge: byId<HTMLElement>("hud-core-aspect-badge"),
        copperSightBadge: byId<HTMLElement>("hud-copper-sight-badge"),
        zoneLabel: byId<HTMLElement>("hud-zone-label"),
        stagePips: byId<HTMLElement>("hud-stage-pips"),
        coreSwitcher: byId<HTMLElement>("hud-core-switcher"),
        splitCoreButton: byId<HTMLButtonElement>("btn-split-core"),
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
        cyclingSelect: byId<HTMLSelectElement>("hud-cycling-select"),
        purifyAspectSelect: byId<HTMLSelectElement>("hud-purify-aspect-select"),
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
        strikeButton: byId<HTMLButtonElement>("btn-strike"),
        cycleButton: byId<HTMLButtonElement>("btn-cycle"),
        focusButton: byId<HTMLButtonElement>("btn-focus"),
        breakthroughButton: byId<HTMLButtonElement>("btn-breakthrough")
    },
    sendMovementInput,
    sendCoreAction,
    triggerBreakthrough,
    castStriker,
    selectCore,
    setCyclingTechnique,
    splitCore,
    setCoreTargetRatio
);
const worldLeaveButton = byId<HTMLButtonElement>("world-leave-btn");
const hudTickRateBadge = byId<HTMLSpanElement>("hud-tick-rate-badge");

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
}

function navigateTo(screen: ClientScreen): void {
    if (state.screen === "world" && screen !== "world") {
        worldCanvas.unmount();
    }

    state.screen = screen;

    loginView.classList.toggle("hidden", screen !== "login");
    characterSelectView.classList.toggle("hidden", screen !== "character-select");
    characterCreateView.classList.toggle("hidden", screen !== "character-create");
    worldView.classList.toggle("hidden", screen !== "world");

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
        <span class="meta">Begin at Foundation stage in StartingValley_Center</span>
    `;
    createSlot.addEventListener("click", () => {
        navigateTo("character-create");
    });
    characterRoster.appendChild(createSlot);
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
        const created = await createCharacter(state.currentAccount.id, name);
        createCharNameInput.value = "";
        setFeedback(rosterMessage, `Created "${created.name}" in ${created.zoneId}.`);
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
        navigateTo("world");
        worldCanvas.mount(result.character);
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

    if (state.currentAccount) {
        navigateTo("character-select");
        setFeedback(rosterMessage, `Returned to character select (${departedName}).`);
        await refreshCharacters();
    } else {
        navigateTo("login");
    }
}

// --- SignalR Connection & Boot ---

async function startSignalR(): Promise<void> {
    if (typeof signalR === "undefined") {
        setBadge(signalrBadge, "Client Error", "err");
        return;
    }

    setBadge(signalrBadge, "Connecting...", "warn");

    hubConnection = new signalR.HubConnectionBuilder()
        .withUrl("/gamehub")
        .withAutomaticReconnect()
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    hubConnection.on<ServerStatusSnapshot>("ReceiveServerStatus", (snapshot) => {
        worldCanvas.setServerTick(snapshot.currentTick);
        hudTickRateBadge.textContent = `Live ${snapshot.tickRate} tps`;
    });

    hubConnection.on<WorldStateSnapshot>("ReceiveWorldState", (snapshot) => {
        worldCanvas.applyWorldSnapshot(snapshot);
    });

    hubConnection.onreconnecting(() => {
        setBadge(signalrBadge, "Reconnecting...", "warn");
    });

    hubConnection.onreconnected(() => {
        setBadge(signalrBadge, "Online", "ok");
    });

    hubConnection.onclose(() => {
        setBadge(signalrBadge, "Offline", "err");
        if (state.screen === "world") {
            state.activeCharacter = null;
            navigateTo(state.currentAccount ? "character-select" : "login");
            setFeedback(rosterMessage, "Disconnected from realm.", true);
        }
    });

    try {
        await hubConnection.start();
        setBadge(signalrBadge, "Online", "ok");
    } catch (error) {
        setBadge(signalrBadge, "Offline", "err");
        setFeedback(loginMessage, `Realm connection failed: ${(error as Error).message}`, true);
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

void bootClient();
