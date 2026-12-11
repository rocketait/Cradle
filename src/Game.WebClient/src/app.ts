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
    CyclingFlowSnapshot,
    EnterWorldResult,
    PathPoint,
    PlayerCharacterDto,
    ServerStatusSnapshot,
    TechniqueBlueprint,
    TechniquePathAnalysis,
    WorldStateSnapshot
} from "./models.js";
import { CharacterPaperDollWindow } from "./characterWindow.js";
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
let rejoinInFlight: Promise<boolean> | null = null;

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
        castToast: byId<HTMLElement>("hud-cast-toast"),
        buildToggleButton: byId<HTMLButtonElement>("btn-toggle-build"),
        buildBar: byId<HTMLElement>("hud-build-bar"),
        buildZDownButton: byId<HTMLButtonElement>("btn-build-z-down"),
        buildZUpButton: byId<HTMLButtonElement>("btn-build-z-up"),
        buildZMatchButton: byId<HTMLButtonElement>("btn-build-z-match"),
        buildDoneButton: byId<HTMLButtonElement>("btn-build-done"),
        buildZLabel: byId<HTMLElement>("build-z-label"),
        buildBrushPalette: byId<HTMLElement>("build-brush-palette")
    },
    sendMovementInput,
    sendCoreAction,
    triggerBreakthrough,
    castTechnique,
    selectCore,
    setCoreTargetRatio,
    setWorldTile
);
const worldLeaveButton = byId<HTMLButtonElement>("world-leave-btn");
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
    (isOpen) => worldCanvas.setInputPaused(isOpen)
);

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
        characterWindow.setCharacterIdentity(result.character.name, result.character.stage);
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
        const selfEntity = snapshot.entities.find((e) => e.characterId === snapshot.selfCharacterId);
        characterWindow.applyCoreSnapshot(snapshot.selfCore, selfEntity?.stage);
    });

    hubConnection.onreconnecting(() => {
        setBadge(signalrBadge, "Reconnecting...", "warn");
    });

    hubConnection.onreconnected(() => {
        setBadge(signalrBadge, "Online", "ok");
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

openCharacterButton.addEventListener("click", () => {
    characterWindow.toggle();
});

window.addEventListener("keydown", (event) => {
    if (state.screen !== "world" || characterWindow.opened) {
        return;
    }
    const target = event.target as HTMLElement | null;
    if (target && (target.tagName === "INPUT" || target.tagName === "TEXTAREA" || target.tagName === "SELECT")) {
        return;
    }
    if (event.key.toLowerCase() === "c" && !event.repeat) {
        event.preventDefault();
        characterWindow.open();
    }
});

void bootClient();
