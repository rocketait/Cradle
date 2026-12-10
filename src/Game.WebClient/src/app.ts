import { createAccount, createCharacter, getAccounts, getCharacters } from "./api.js";
import { AccountDto, EnterWorldResult, PlayerCharacterDto, ServerStatusSnapshot } from "./models.js";

interface LobbyState {
    accounts: AccountDto[];
    selectedAccountId: string | null;
    characters: PlayerCharacterDto[];
    activeCharacter: PlayerCharacterDto | null;
}

const state: LobbyState = {
    accounts: [],
    selectedAccountId: null,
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

// Top Status Bar elements
const signalrBadge = byId<HTMLSpanElement>("signalr-badge");
const tickValue = byId<HTMLSpanElement>("tick-value");
const tickRateValue = byId<HTMLSpanElement>("tick-rate-value");
const activePlayersValue = byId<HTMLSpanElement>("active-players-value");
const uptimeValue = byId<HTMLSpanElement>("uptime-value");
const dbBadge = byId<HTMLSpanElement>("db-badge");

// Account Panel elements
const accountForm = byId<HTMLFormElement>("account-form");
const accountNameInput = byId<HTMLInputElement>("account-name-input");
const accountList = byId<HTMLUListElement>("account-list");
const accountMessage = byId<HTMLParagraphElement>("account-message");

// Character Panel elements
const characterPanel = byId<HTMLElement>("character-panel");
const selectedAccountLabel = byId<HTMLSpanElement>("selected-account-label");
const characterForm = byId<HTMLFormElement>("character-form");
const characterNameInput = byId<HTMLInputElement>("character-name-input");
const characterList = byId<HTMLUListElement>("character-list");
const characterMessage = byId<HTMLParagraphElement>("character-message");
const activeSessionBanner = byId<HTMLDivElement>("active-session-banner");
const activeSessionText = byId<HTMLSpanElement>("active-session-text");
const leaveWorldButton = byId<HTMLButtonElement>("leave-world-btn");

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

function formatUptime(totalSeconds: number): string {
    const seconds = Math.floor(totalSeconds);
    const hrs = Math.floor(seconds / 3600);
    const mins = Math.floor((seconds % 3600) / 60);
    const secs = seconds % 60;
    return `${hrs.toString().padStart(2, "0")}:${mins.toString().padStart(2, "0")}:${secs.toString().padStart(2, "0")}`;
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

function renderAccounts(): void {
    accountList.innerHTML = "";

    if (state.accounts.length === 0) {
        accountList.innerHTML = `<li class="empty-item">No accounts yet. Create one above to begin.</li>`;
        return;
    }

    for (const account of state.accounts) {
        const li = document.createElement("li");
        li.className = account.id === state.selectedAccountId ? "list-item selected" : "list-item";
        li.innerHTML = `
            <div class="item-main">
                <strong>${escapeHtml(account.displayName)}</strong>
                <span class="meta">Highest Stage: ${escapeHtml(account.highestStageReached)}</span>
            </div>
            <button type="button" class="btn-secondary">Select</button>
        `;

        li.addEventListener("click", () => {
            void selectAccount(account.id);
        });

        accountList.appendChild(li);
    }
}

function renderActiveSessionBanner(): void {
    if (!state.activeCharacter) {
        activeSessionBanner.classList.add("hidden");
        return;
    }

    activeSessionBanner.classList.remove("hidden");
    activeSessionText.textContent =
        `In World: ${state.activeCharacter.name} (${state.activeCharacter.stage}) — ` +
        `${state.activeCharacter.zoneId} (${state.activeCharacter.x.toFixed(1)}, ${state.activeCharacter.y.toFixed(1)})`;
}

function renderCharacters(): void {
    const selectedAccount = state.accounts.find((a) => a.id === state.selectedAccountId);
    if (!selectedAccount) {
        characterPanel.classList.add("hidden");
        return;
    }

    characterPanel.classList.remove("hidden");
    selectedAccountLabel.textContent = selectedAccount.displayName;
    renderActiveSessionBanner();

    characterList.innerHTML = "";

    if (state.characters.length === 0) {
        characterList.innerHTML = `<li class="empty-item">No characters on this account yet. Create one above.</li>`;
        return;
    }

    for (const character of state.characters) {
        const isInWorld = state.activeCharacter?.id === character.id;
        const li = document.createElement("li");
        li.className = isInWorld ? "list-item selected" : "list-item";
        li.innerHTML = `
            <div class="item-main">
                <strong>${escapeHtml(character.name)}</strong>
                <span class="meta">
                    Stage: ${escapeHtml(character.stage)} &bull;
                    Zone: ${escapeHtml(character.zoneId)} &bull;
                    Pos: (${character.x.toFixed(1)}, ${character.y.toFixed(1)}) &bull;
                    v${character.version}
                </span>
            </div>
            <button type="button" class="${isInWorld ? "btn-danger" : "btn-primary"}">
                ${isInWorld ? "Leave World" : "Enter World"}
            </button>
        `;

        const actionButton = li.querySelector("button");
        actionButton?.addEventListener("click", () => {
            if (isInWorld) {
                void handleLeaveWorld();
            } else {
                void handleEnterWorld(character.id);
            }
        });

        characterList.appendChild(li);
    }
}

async function refreshAccounts(): Promise<void> {
    try {
        state.accounts = await getAccounts();
        renderAccounts();
    } catch (error) {
        setFeedback(accountMessage, (error as Error).message, true);
    }
}

async function selectAccount(accountId: string): Promise<void> {
    state.selectedAccountId = accountId;
    setFeedback(characterMessage, "");
    renderAccounts();

    try {
        state.characters = await getCharacters(accountId);
        renderCharacters();
    } catch (error) {
        setFeedback(characterMessage, (error as Error).message, true);
    }
}

async function handleEnterWorld(characterId: string): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        setFeedback(characterMessage, "Wait for SignalR connection before entering the world.", true);
        return;
    }

    try {
        const result = await hubConnection.invoke<EnterWorldResult>("EnterWorld", characterId);
        if (!result.success || !result.character) {
            setFeedback(characterMessage, result.message || "Failed to enter world.", true);
            return;
        }

        state.activeCharacter = result.character;
        // Refresh character row version/LastSeenAt in local list.
        const idx = state.characters.findIndex((c) => c.id === result.character!.id);
        if (idx >= 0) {
            state.characters[idx] = result.character;
        }

        setFeedback(characterMessage, result.message);
        renderCharacters();
    } catch (error) {
        setFeedback(characterMessage, `EnterWorld error: ${(error as Error).message}`, true);
    }
}

async function handleLeaveWorld(): Promise<void> {
    if (!hubConnection || hubConnection.state !== "Connected") {
        state.activeCharacter = null;
        renderCharacters();
        return;
    }

    try {
        await hubConnection.invoke("LeaveWorld");
        const departedName = state.activeCharacter?.name ?? "character";
        state.activeCharacter = null;
        setFeedback(characterMessage, `Left world (${departedName}); state flushed to SQL.`);

        if (state.selectedAccountId) {
            state.characters = await getCharacters(state.selectedAccountId);
        }
        renderCharacters();
    } catch (error) {
        setFeedback(characterMessage, `LeaveWorld error: ${(error as Error).message}`, true);
    }
}

async function startSignalR(): Promise<void> {
    if (typeof signalR === "undefined") {
        setBadge(signalrBadge, "Client Script Missing", "err");
        return;
    }

    setBadge(signalrBadge, "Connecting...", "warn");

    hubConnection = new signalR.HubConnectionBuilder()
        .withUrl("/gamehub")
        .withAutomaticReconnect()
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    hubConnection.on<ServerStatusSnapshot>("ReceiveServerStatus", updateServerStatus);

    hubConnection.onreconnecting(() => {
        setBadge(signalrBadge, "Reconnecting...", "warn");
    });

    hubConnection.onreconnected(() => {
        setBadge(signalrBadge, "Connected", "ok");
    });

    hubConnection.onclose(() => {
        setBadge(signalrBadge, "Disconnected", "err");
        state.activeCharacter = null;
        renderCharacters();
    });

    try {
        await hubConnection.start();
        setBadge(signalrBadge, "Connected", "ok");
    } catch (error) {
        setBadge(signalrBadge, "Disconnected", "err");
        setFeedback(accountMessage, `SignalR failed: ${(error as Error).message}`, true);
    }
}

// Event bindings
accountForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    const displayName = accountNameInput.value.trim();
    if (!displayName) {
        setFeedback(accountMessage, "Enter a display name.", true);
        return;
    }

    try {
        const created = await createAccount(displayName);
        accountNameInput.value = "";
        setFeedback(accountMessage, `Created account "${created.displayName}".`);
        await refreshAccounts();
        await selectAccount(created.id);
    } catch (error) {
        setFeedback(accountMessage, (error as Error).message, true);
    }
});

characterForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    if (!state.selectedAccountId) {
        return;
    }

    const name = characterNameInput.value.trim();
    if (!name) {
        setFeedback(characterMessage, "Enter a character name.", true);
        return;
    }

    try {
        const created = await createCharacter(state.selectedAccountId, name);
        characterNameInput.value = "";
        setFeedback(characterMessage, `Created "${created.name}" in ${created.zoneId}.`);
        state.characters = await getCharacters(state.selectedAccountId);
        renderCharacters();
    } catch (error) {
        setFeedback(characterMessage, (error as Error).message, true);
    }
});

leaveWorldButton.addEventListener("click", () => {
    void handleLeaveWorld();
});

// Boot the Build 1 Lobby & Heartbeat dashboard.
void refreshAccounts();
void startSignalR();
