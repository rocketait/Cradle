import {
    adminActivateTuningPreset,
    adminCreateAccount,
    adminCreateTuningPreset,
    adminDeleteAccount,
    adminDeleteAuraSource,
    adminDeleteCharacter,
    adminDeleteTuningPreset,
    adminGetAccounts,
    adminGetAuraSources,
    adminGetCharacters,
    adminGetSessions,
    adminGetSettings,
    adminGetSkillTuning,
    adminGetTuning,
    adminResetTuningPreset,
    adminSetAdminStatus,
    adminSpawnAuraField,
    adminUpdateCultivation,
    adminUpdateSkillTuning,
    adminUpdateTickRate,
    adminUpdateTuning,
    getAccountById,
    loginAccount
} from "./api.js";
import {
    AccountDto,
    ActiveSessionDto,
    GameTuningDto,
    PlayerCharacterDto,
    ServerStatusSnapshot,
    SkillDefinitionView,
    SkillTuningEntryDto,
    SkillTuningStateDto,
    TuningPresetDto,
    TuningStateDto,
    WorldAuraSourceDto
} from "./models.js";

const SESSION_ACCOUNT_KEY = "cradleRpg.accountId";

interface AdminState {
    adminAccount: AccountDto | null;
    accounts: AccountDto[];
    sessions: ActiveSessionDto[];
    auraSources: WorldAuraSourceDto[];
    tuningPresets: TuningPresetDto[];
    activePresetId: string;
    tuningDirty: boolean;
    skillCatalog: SkillDefinitionView[];
    skillEntries: SkillTuningEntryDto[];
    selectedSkillId: string | null;
    inspectedAccountId: string | null;
    inspectedCharacters: PlayerCharacterDto[];
    searchQuery: string;
    lastActivePlayerCount: number;
}

const state: AdminState = {
    adminAccount: null,
    accounts: [],
    sessions: [],
    auraSources: [],
    tuningPresets: [],
    activePresetId: "balanced",
    tuningDirty: false,
    skillCatalog: [],
    skillEntries: [],
    selectedSkillId: null,
    inspectedAccountId: null,
    inspectedCharacters: [],
    searchQuery: "",
    lastActivePlayerCount: -1
};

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

// Views
const adminLoginView = byId<HTMLElement>("admin-login-view");
const adminDashboardView = byId<HTMLElement>("admin-dashboard-view");

// Login elements
const adminLoginForm = byId<HTMLFormElement>("admin-login-form");
const adminLoginInput = byId<HTMLInputElement>("admin-login-input");
const adminLoginMessage = byId<HTMLParagraphElement>("admin-login-message");

// Dashboard elements
const adminIdentityName = byId<HTMLElement>("admin-identity-name");
const adminRefreshAllBtn = byId<HTMLButtonElement>("admin-refresh-all-btn");
const adminSignOutBtn = byId<HTMLButtonElement>("admin-sign-out-btn");
const adminGlobalMessage = byId<HTMLParagraphElement>("admin-global-message");

// Sessions elements
const sessionCountLabel = byId<HTMLSpanElement>("session-count-label");
const refreshSessionsBtn = byId<HTMLButtonElement>("refresh-sessions-btn");
const adminSessionsList = byId<HTMLUListElement>("admin-sessions-list");

// Server Settings elements
const adminTickRateForm = byId<HTMLFormElement>("admin-tick-rate-form");
const adminTickRateInput = byId<HTMLInputElement>("admin-tick-rate-input");
const adminSettingsMessage = byId<HTMLParagraphElement>("admin-settings-message");

// Game Balance & Tuning elements
const adminTuningForm = byId<HTMLFormElement>("admin-tuning-form");
const adminTuningPresetsBar = byId<HTMLDivElement>("admin-tuning-presets-bar");
const adminActivePresetBadge = byId<HTMLSpanElement>("admin-active-preset-badge");
const adminTuningDirtyBadge = byId<HTMLSpanElement>("admin-tuning-dirty-badge");
const adminNewPresetNameInput = byId<HTMLInputElement>("admin-new-preset-name");
const adminSaveAsPresetBtn = byId<HTMLButtonElement>("admin-save-as-preset-btn");
const adminTuningSaveBtn = byId<HTMLButtonElement>("admin-tuning-save-btn");
const adminTuningReloadBtn = byId<HTMLButtonElement>("admin-tuning-reload-btn");
const adminTuningResetBtn = byId<HTMLButtonElement>("admin-tuning-reset-btn");
const adminTuningDeleteBtn = byId<HTMLButtonElement>("admin-tuning-delete-btn");
const adminTuningMessage = byId<HTMLParagraphElement>("admin-tuning-message");
const tuneHealthPreview = byId<HTMLParagraphElement>("tune-health-preview");
const tuneDamagePreview = byId<HTMLParagraphElement>("tune-damage-preview");

const adminSkillTuneSelect = byId<HTMLSelectElement>("admin-skill-tune-select");
const adminSkillTuneForm = byId<HTMLFormElement>("admin-skill-tune-form");
const adminSkillTuneDesc = byId<HTMLParagraphElement>("admin-skill-tune-desc");
const adminSkillTuneMessage = byId<HTMLParagraphElement>("admin-skill-tune-message");
const adminSkillTuneClearBtn = byId<HTMLButtonElement>("admin-skill-tune-clear-btn");
const adminSkillTuneReloadBtn = byId<HTMLButtonElement>("admin-skill-tune-reload-btn");
const skillTuneXp = byId<HTMLInputElement>("skill-tune-xp");
const skillTuneSpeed = byId<HTMLInputElement>("skill-tune-speed");
const skillTuneYield = byId<HTMLInputElement>("skill-tune-yield");
const skillTuneQuality = byId<HTMLInputElement>("skill-tune-quality");
const skillTuneSoftGateLevel = byId<HTMLInputElement>("skill-tune-soft-gate-level");
const skillTuneSoftGatePenalty = byId<HTMLInputElement>("skill-tune-soft-gate-penalty");
const skillTuneCast = byId<HTMLInputElement>("skill-tune-cast");

const tuningInputs: Record<keyof GameTuningDto, HTMLInputElement> = {
    playerHealthMultiplier: byId<HTMLInputElement>("tune-player-hp-mult"),
    playerHealthRegenPerSecond: byId<HTMLInputElement>("tune-player-hp-regen"),
    playerRespawnDelaySeconds: byId<HTMLInputElement>("tune-respawn-delay"),
    groundHealth: byId<HTMLInputElement>("tune-ground-hp"),
    wallHealthMultiplier: byId<HTMLInputElement>("tune-wall-hp-mult"),

    abilityDamageMultiplier: byId<HTMLInputElement>("tune-ability-dmg"),
    densityDamageExponent: byId<HTMLInputElement>("tune-density-exp"),
    densityStepPerStage: byId<HTMLInputElement>("tune-density-step"),
    weaknessMultiplierScale: byId<HTMLInputElement>("tune-weakness-scale"),

    strainMultiplier: byId<HTMLInputElement>("tune-strain-mult"),
    channelRecoveryMultiplier: byId<HTMLInputElement>("tune-channel-recovery"),
    burnLockoutSeconds: byId<HTMLInputElement>("tune-burn-lockout"),
    passiveMadraRegenMultiplier: byId<HTMLInputElement>("tune-passive-regen"),
    cyclingIntakeMultiplier: byId<HTMLInputElement>("tune-cycling-intake"),
    focusSpeedMultiplier: byId<HTMLInputElement>("tune-focus-speed"),
    madraCapExpansionMultiplier: byId<HTMLInputElement>("tune-cap-expand"),
    maxCoreCapacityCap: byId<HTMLInputElement>("tune-max-core-cap"),
    affinityShiftSpeedMultiplier: byId<HTMLInputElement>("tune-affinity-shift"),

    moveSpeedMultiplier: byId<HTMLInputElement>("tune-move-speed"),
    skillCooldownMultiplier: byId<HTMLInputElement>("tune-skill-cd"),
    skillMadraCostMultiplier: byId<HTMLInputElement>("tune-skill-cost"),
    auraRegenMultiplier: byId<HTMLInputElement>("tune-aura-regen"),

    skillXpGainMultiplier: byId<HTMLInputElement>("tune-skill-xp-gain"),
    skillXpPrimaryFlat: byId<HTMLInputElement>("tune-skill-xp-primary-flat"),
    skillXpPrimaryPercent: byId<HTMLInputElement>("tune-skill-xp-primary-pct"),
    skillXpParentFlat: byId<HTMLInputElement>("tune-skill-xp-parent-flat"),
    skillXpParentPercent: byId<HTMLInputElement>("tune-skill-xp-parent-pct"),
    skillXpCurveBase: byId<HTMLInputElement>("tune-skill-xp-curve-base"),
    skillXpCurveExponent: byId<HTMLInputElement>("tune-skill-xp-curve-exp"),
    skillMaxLevel: byId<HTMLInputElement>("tune-skill-max-level"),
    skillSpeedBonusAtCap: byId<HTMLInputElement>("tune-skill-speed-cap"),
    skillYieldBonusAtCap: byId<HTMLInputElement>("tune-skill-yield-cap"),
    skillQualityBonusAtCap: byId<HTMLInputElement>("tune-skill-quality-cap"),
    skillSoftGatePenalty: byId<HTMLInputElement>("tune-skill-soft-gate"),
    lootDropRateMultiplier: byId<HTMLInputElement>("tune-loot-drop-rate")
};

const DEFAULT_TUNING: GameTuningDto = {
    playerHealthMultiplier: 1.0,
    playerHealthRegenPerSecond: 0.5,
    playerRespawnDelaySeconds: 3.5,
    groundHealth: 300,
    wallHealthMultiplier: 1.0,
    abilityDamageMultiplier: 1.0,
    densityDamageExponent: 2.4,
    densityStepPerStage: 0.8,
    weaknessMultiplierScale: 1.0,
    strainMultiplier: 1.0,
    channelRecoveryMultiplier: 1.0,
    burnLockoutSeconds: 10.0,
    passiveMadraRegenMultiplier: 1.0,
    cyclingIntakeMultiplier: 1.0,
    focusSpeedMultiplier: 1.0,
    madraCapExpansionMultiplier: 1.0,
    maxCoreCapacityCap: 500,
    affinityShiftSpeedMultiplier: 1.0,
    moveSpeedMultiplier: 1.0,
    skillCooldownMultiplier: 1.0,
    skillMadraCostMultiplier: 1.0,
    auraRegenMultiplier: 1.0,
    skillXpGainMultiplier: 1.0,
    skillXpPrimaryFlat: 4.0,
    skillXpPrimaryPercent: 0,
    skillXpParentFlat: 0.5,
    skillXpParentPercent: 25,
    skillXpCurveBase: 20,
    skillXpCurveExponent: 1.35,
    skillMaxLevel: 100,
    skillSpeedBonusAtCap: 0.5,
    skillYieldBonusAtCap: 0.5,
    skillQualityBonusAtCap: 0.35,
    skillSoftGatePenalty: 1.35,
    lootDropRateMultiplier: 1.0
};

// Vital Aura Field Spawner elements
const adminAuraSpawnForm = byId<HTMLFormElement>("admin-aura-spawn-form");
const auraAspectSelect = byId<HTMLSelectElement>("aura-aspect-select");
const auraSecondaryAspectSelect = byId<HTMLSelectElement>("aura-secondary-aspect-select");
const auraXInput = byId<HTMLInputElement>("aura-x-input");
const auraYInput = byId<HTMLInputElement>("aura-y-input");
const auraZInput = byId<HTMLInputElement>("aura-z-input");
const auraRadiusInput = byId<HTMLInputElement>("aura-radius-input");
const auraAmountInput = byId<HTMLInputElement>("aura-amount-input");
const auraNameInput = byId<HTMLInputElement>("aura-name-input");
const auraDensityInput = byId<HTMLInputElement>("aura-density-input");
const auraRegenInput = byId<HTMLInputElement>("aura-regen-input");
const auraZoneInput = byId<HTMLInputElement>("aura-zone-input");
const adminAuraMessage = byId<HTMLParagraphElement>("admin-aura-message");
const auraSourceCountLabel = byId<HTMLSpanElement>("aura-source-count-label");
const refreshAuraSourcesBtn = byId<HTMLButtonElement>("refresh-aura-sources-btn");
const adminAuraSourcesList = byId<HTMLUListElement>("admin-aura-sources-list");

// Accounts elements
const accountCountLabel = byId<HTMLSpanElement>("account-count-label");
const adminCreateAccountForm = byId<HTMLFormElement>("admin-create-account-form");
const adminNewAccountInput = byId<HTMLInputElement>("admin-new-account-input");
const adminNewAccountIsAdmin = byId<HTMLInputElement>("admin-new-account-isadmin");
const adminAccountSearch = byId<HTMLInputElement>("admin-account-search");
const adminAccountsMessage = byId<HTMLParagraphElement>("admin-accounts-message");
const adminAccountsList = byId<HTMLUListElement>("admin-accounts-list");

// Character inspector elements
const inspectedAccountLabel = byId<HTMLSpanElement>("inspected-account-label");
const adminCharactersMessage = byId<HTMLParagraphElement>("admin-characters-message");
const adminCharactersList = byId<HTMLUListElement>("admin-characters-list");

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

function formatTimestamp(iso: string): string {
    const date = new Date(iso);
    if (Number.isNaN(date.getTime())) {
        return iso;
    }
    return date.toLocaleString(undefined, {
        month: "short",
        day: "numeric",
        hour: "numeric",
        minute: "2-digit"
    });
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
    await Promise.all([
        refreshSettings(),
        refreshTuning(),
        refreshSkillTuning(),
        refreshSessions(),
        refreshAccounts(),
        refreshAuraSources()
    ]);
    if (state.inspectedAccountId) {
        await inspectAccount(state.inspectedAccountId);
    }
}

function applySkillTuningState(snapshot: SkillTuningStateDto): void {
    state.skillCatalog = [...snapshot.catalog].sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name));
    state.skillEntries = [...snapshot.entries];
    const keepId = state.selectedSkillId && state.skillCatalog.some((s) => s.id === state.selectedSkillId)
        ? state.selectedSkillId
        : (state.skillCatalog[0]?.id ?? null);
    renderSkillTuneSelect();
    if (keepId) {
        adminSkillTuneSelect.value = keepId;
        selectSkillTune(keepId);
    }
}

function renderSkillTuneSelect(): void {
    adminSkillTuneSelect.innerHTML = "";
    for (const skill of state.skillCatalog) {
        const opt = document.createElement("option");
        opt.value = skill.id;
        opt.textContent = skill.isSacredArtsMirror ? `${skill.name} (mirror)` : skill.name;
        adminSkillTuneSelect.appendChild(opt);
    }
}

function getSkillEntry(skillId: string): SkillTuningEntryDto {
    const found = state.skillEntries.find((e) => e.skillId.toLowerCase() === skillId.toLowerCase());
    return found ?? {
        skillId,
        xpGainMultiplier: 1,
        speedBonusAtCap: null,
        yieldBonusAtCap: null,
        qualityBonusAtCap: null,
        softGateLevel: null,
        softGatePenalty: null,
        baseCastSeconds: null
    };
}

function selectSkillTune(skillId: string): void {
    state.selectedSkillId = skillId;
    const def = state.skillCatalog.find((s) => s.id === skillId);
    const entry = getSkillEntry(skillId);
    adminSkillTuneDesc.textContent = def
        ? `${def.description}${def.parentId ? ` Parent: ${def.parentId}.` : ""} Soft gate default ${def.softGateLevel}.`
        : "Select a skill to edit its XP and effect overrides.";
    skillTuneXp.value = String(entry.xpGainMultiplier ?? 1);
    skillTuneSpeed.value = entry.speedBonusAtCap == null ? "" : String(entry.speedBonusAtCap);
    skillTuneYield.value = entry.yieldBonusAtCap == null ? "" : String(entry.yieldBonusAtCap);
    skillTuneQuality.value = entry.qualityBonusAtCap == null ? "" : String(entry.qualityBonusAtCap);
    skillTuneSoftGateLevel.value = entry.softGateLevel == null ? "" : String(entry.softGateLevel);
    skillTuneSoftGatePenalty.value = entry.softGatePenalty == null ? "" : String(entry.softGatePenalty);
    skillTuneCast.value = entry.baseCastSeconds == null ? "" : String(entry.baseCastSeconds);
}

function parseOptionalNumber(input: HTMLInputElement): number | null {
    const raw = input.value.trim();
    if (!raw) {
        return null;
    }
    const n = Number.parseFloat(raw);
    return Number.isFinite(n) ? n : null;
}

function readSkillTuneForm(): SkillTuningEntryDto | null {
    if (!state.selectedSkillId) {
        return null;
    }
    const xp = Number.parseFloat(skillTuneXp.value);
    if (!Number.isFinite(xp)) {
        return null;
    }
    return {
        skillId: state.selectedSkillId,
        xpGainMultiplier: xp,
        speedBonusAtCap: parseOptionalNumber(skillTuneSpeed),
        yieldBonusAtCap: parseOptionalNumber(skillTuneYield),
        qualityBonusAtCap: parseOptionalNumber(skillTuneQuality),
        softGateLevel: parseOptionalNumber(skillTuneSoftGateLevel),
        softGatePenalty: parseOptionalNumber(skillTuneSoftGatePenalty),
        baseCastSeconds: parseOptionalNumber(skillTuneCast)
    };
}

async function refreshSkillTuning(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }
    try {
        const snapshot = await adminGetSkillTuning(state.adminAccount.id);
        applySkillTuningState(snapshot);
    } catch (error) {
        setFeedback(adminSkillTuneMessage, (error as Error).message, true);
    }
}

async function saveSkillTuningEntry(entry: SkillTuningEntryDto): Promise<void> {
    if (!state.adminAccount) {
        return;
    }
    const byId = new Map(state.skillEntries.map((e) => [e.skillId.toLowerCase(), e]));
    byId.set(entry.skillId.toLowerCase(), entry);
    // Keep one entry per catalog skill so PUT replaces the full SkillTune map cleanly.
    const entries = state.skillCatalog.map((def) =>
        byId.get(def.id.toLowerCase()) ?? {
            skillId: def.id,
            xpGainMultiplier: 1,
            speedBonusAtCap: null,
            yieldBonusAtCap: null,
            qualityBonusAtCap: null,
            softGateLevel: null,
            softGatePenalty: null,
            baseCastSeconds: null
        }
    );
    try {
        const snapshot = await adminUpdateSkillTuning(state.adminAccount.id, entries);
        applySkillTuningState(snapshot);
        const name = state.skillCatalog.find((s) => s.id === entry.skillId)?.name ?? entry.skillId;
        setFeedback(adminSkillTuneMessage, `Saved per-skill overrides for "${name}" (live + SQL).`);
    } catch (error) {
        setFeedback(adminSkillTuneMessage, (error as Error).message, true);
    }
}

async function refreshAuraSources(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        state.auraSources = await adminGetAuraSources(state.adminAccount.id);
        renderAuraSources();
    } catch (error) {
        setFeedback(adminAuraMessage, (error as Error).message, true);
    }
}

function renderAuraSources(): void {
    auraSourceCountLabel.textContent = state.auraSources.length.toString();
    adminAuraSourcesList.innerHTML = "";

    if (state.auraSources.length === 0) {
        adminAuraSourcesList.innerHTML =
            `<li class="empty-item">No SQL Vital Aura sources exist yet. Spawn one above or place aura-emitting props in the world.</li>`;
        return;
    }

    for (const src of state.auraSources) {
        const aspectLabel = src.secondaryAspect ? `${src.aspect} + ${src.secondaryAspect}` : src.aspect;
        const li = document.createElement("li");
        li.className = "list-item";
        li.innerHTML = `
            <div class="item-main">
                <div class="row-title">
                    <strong>${escapeHtml(src.name)}</strong>
                    <span class="badge badge-admin">${escapeHtml(aspectLabel)}</span>
                    <span class="badge badge-muted">${escapeHtml(src.sourceKind)}</span>
                </div>
                <span class="meta">
                    ${escapeHtml(src.zoneId)} (${src.x.toFixed(1)}, ${src.y.toFixed(1)}, Z:${src.z.toFixed(1)}) &bull;
                    r=${src.radius.toFixed(1)} &bull; Density ${src.peakDensity.toFixed(2)}x &bull;
                    Amt ${Math.round(src.peakAmount)} &bull; Regen ${src.regenPerSecond.toFixed(1)}/s
                </span>
            </div>
            <div class="item-actions">
                <button type="button" class="btn-danger-outline" data-action="delete-aura">Delete</button>
            </div>
        `;

        li.querySelector<HTMLButtonElement>('[data-action="delete-aura"]')?.addEventListener("click", async () => {
            if (!state.adminAccount) return;
            if (!window.confirm(`Delete SQL Aura Source "${src.name}" (${aspectLabel})?`)) {
                return;
            }
            try {
                await adminDeleteAuraSource(state.adminAccount.id, src.id);
                setFeedback(adminAuraMessage, `Deleted SQL Aura Source "${src.name}".`);
                await refreshAuraSources();
            } catch (error) {
                setFeedback(adminAuraMessage, (error as Error).message, true);
            }
        });

        adminAuraSourcesList.appendChild(li);
    }
}

async function refreshSettings(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        const settings = await adminGetSettings(state.adminAccount.id);
        adminTickRateInput.value = settings.tickRatePerSecond.toString();
    } catch (error) {
        setFeedback(adminSettingsMessage, (error as Error).message, true);
    }
}

function populateTuningForm(tuning: GameTuningDto): void {
    (Object.keys(tuningInputs) as Array<keyof GameTuningDto>).forEach((key) => {
        const val = tuning[key];
        tuningInputs[key].value = Number.isFinite(val) ? Number(val.toFixed(4)).toString() : DEFAULT_TUNING[key].toString();
    });
    updateTuningPreviews();
}

function readTuningForm(): GameTuningDto | null {
    const result = { ...DEFAULT_TUNING };
    for (const key of Object.keys(tuningInputs) as Array<keyof GameTuningDto>) {
        const parsed = Number.parseFloat(tuningInputs[key].value);
        if (!Number.isFinite(parsed)) {
            return null;
        }
        result[key] = parsed;
    }
    return result;
}

function readPositivePreview(input: HTMLInputElement, min: number, fallback: number): number {
    const parsed = Number.parseFloat(input.value);
    return Number.isFinite(parsed) ? Math.max(min, parsed) : fallback;
}

function updateTuningPreviews(): void {
    const hpMult = readPositivePreview(tuningInputs.playerHealthMultiplier, 0.05, 1);
    const wallMult = readPositivePreview(tuningInputs.wallHealthMultiplier, 0.05, 1);
    const groundHp = readPositivePreview(tuningInputs.groundHealth, 1, 300);

    const fHp = Math.round(100 * hpMult);
    const cHp = Math.round(140 * hpMult);
    const iHp = Math.round(200 * hpMult);
    const jHp = Math.round(280 * hpMult);
    const stoneHp = Math.round(400 * wallMult);
    const woodHp = Math.round(180 * wallMult);

    tuneHealthPreview.textContent =
        `Live HP Preview — Players: Found. ${fHp} • Copper ${cHp} • Iron ${iHp} • Jade ${jHp} | ` +
        `World: Stone Wall ${stoneHp} • Wood Wall ${woodHp} • Ground ${Math.round(groundHp)}`;

    const dmgMult = readPositivePreview(tuningInputs.abilityDamageMultiplier, 0.01, 1);
    const exp = readPositivePreview(tuningInputs.densityDamageExponent, 0.1, 2.4);
    const step = readPositivePreview(tuningInputs.densityStepPerStage, 0.05, 0.8);

    const stageFactor = (density: number): number => Math.pow(Math.max(0.1, 0.60 + (density / 100) * step), exp);
    const fFactor = stageFactor(0);
    const cFactor = stageFactor(100);
    const iFactor = stageFactor(200);
    const jFactor = stageFactor(300);
    const jadeVsCopper = cFactor > 0 ? jFactor / cFactor : 1;

    const strikerBase = 13.72 * dmgMult;
    tuneDamagePreview.textContent =
        `Stage Striker Preview (base 13.7) — ` +
        `Found.: ${(strikerBase * fFactor).toFixed(1)} (${fFactor.toFixed(2)}×) • ` +
        `Copper: ${(strikerBase * cFactor).toFixed(1)} (${cFactor.toFixed(2)}×) • ` +
        `Iron: ${(strikerBase * iFactor).toFixed(1)} (${iFactor.toFixed(2)}×) • ` +
        `Jade: ${(strikerBase * jFactor).toFixed(1)} (${jFactor.toFixed(2)}×) — ` +
        `Jade deals ${jadeVsCopper.toFixed(1)}× Copper damage`;
}

function getActivePreset(): TuningPresetDto | undefined {
    return state.tuningPresets.find((p) => p.id === state.activePresetId) ?? state.tuningPresets[0];
}

function setTuningDirty(dirty: boolean): void {
    state.tuningDirty = dirty;
    adminTuningDirtyBadge.classList.toggle("hidden", !dirty);
}

function renderTuningPresets(): void {
    adminTuningPresetsBar.innerHTML = "";
    const active = getActivePreset();
    const activeName = active?.name ?? state.activePresetId;

    adminActivePresetBadge.textContent = `Active: ${activeName}`;
    adminTuningSaveBtn.textContent = `Save & Apply to "${activeName}"`;

    const isBuiltIn = active?.isBuiltIn ?? true;
    adminTuningResetBtn.classList.toggle("hidden", !isBuiltIn);
    adminTuningResetBtn.textContent = `Reset "${activeName}"`;
    adminTuningDeleteBtn.classList.toggle("hidden", isBuiltIn);
    adminTuningDeleteBtn.textContent = `Delete "${activeName}"`;

    for (const preset of state.tuningPresets) {
        const btn = document.createElement("button");
        const isActive = preset.id === state.activePresetId;
        btn.type = "button";
        btn.className = isActive ? "btn-secondary tuning-preset-btn active" : "btn-secondary tuning-preset-btn";
        btn.textContent = isActive ? `● ${preset.name}` : preset.name;
        btn.title = preset.isBuiltIn
            ? `Switch to saved "${preset.name}" preset (edits stay saved in SQL)`
            : `Switch to custom SQL preset "${preset.name}"`;
        btn.addEventListener("click", () => {
            void activatePreset(preset);
        });
        adminTuningPresetsBar.appendChild(btn);
    }
}

function applyTuningState(snapshot: TuningStateDto): void {
    state.tuningPresets = snapshot.presets;
    state.activePresetId = snapshot.activePresetId;
    populateTuningForm(snapshot.activeTuning);
    setTuningDirty(false);
    renderTuningPresets();
}

async function activatePreset(preset: TuningPresetDto): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    if (preset.id === state.activePresetId && !state.tuningDirty) {
        return;
    }

    if (state.tuningDirty) {
        const activeName = getActivePreset()?.name ?? state.activePresetId;
        if (!window.confirm(`You have unsaved edits to "${activeName}". Switch to "${preset.name}" and discard unsaved edits?`)) {
            return;
        }
    }

    try {
        const snapshot = await adminActivateTuningPreset(state.adminAccount.id, preset.id);
        applyTuningState(snapshot);
        setFeedback(
            adminTuningMessage,
            `Switched live tuning to saved preset "${preset.name}" (loaded from SQL).`
        );
    } catch (error) {
        setFeedback(adminTuningMessage, (error as Error).message, true);
    }
}

async function refreshTuning(): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        const snapshot = await adminGetTuning(state.adminAccount.id);
        applyTuningState(snapshot);
    } catch (error) {
        setFeedback(adminTuningMessage, (error as Error).message, true);
    }
}

async function saveTuning(tuning: GameTuningDto): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        const snapshot = await adminUpdateTuning(state.adminAccount.id, tuning, state.activePresetId);
        applyTuningState(snapshot);
        const activeName = getActivePreset()?.name ?? state.activePresetId;
        setFeedback(
            adminTuningMessage,
            `Saved & applied live tuning into preset "${activeName}" in SQL (preserved when switching presets).`
        );
    } catch (error) {
        setFeedback(adminTuningMessage, (error as Error).message, true);
    }
}

async function applyTickRate(newRate: number): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    if (!Number.isInteger(newRate) || newRate < 1 || newRate > 60) {
        setFeedback(adminSettingsMessage, "Tick rate must be a whole number between 1 and 60.", true);
        return;
    }

    try {
        const updated = await adminUpdateTickRate(state.adminAccount.id, newRate);
        adminTickRateInput.value = updated.tickRatePerSecond.toString();
        setFeedback(
            adminSettingsMessage,
            `Live server tick rate updated to ${updated.tickRatePerSecond} tps (saved to SQL).`
        );
    } catch (error) {
        setFeedback(adminSettingsMessage, (error as Error).message, true);
    }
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
                <button type="button" class="btn-secondary" data-action="target-aura">Target Aura</button>
                <button type="button" class="btn-secondary" data-action="inspect-owner">Inspect Account</button>
            </div>
        `;

        li.querySelector<HTMLButtonElement>('[data-action="target-aura"]')?.addEventListener("click", () => {
            auraZoneInput.value = session.zoneId;
            auraXInput.value = session.x.toFixed(1);
            auraYInput.value = session.y.toFixed(1);
            setFeedback(
                adminAuraMessage,
                `Targeted ${session.characterName}'s live position (${session.x.toFixed(1)}, ${session.y.toFixed(1)}) in ${session.zoneId}.`
            );
        });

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

const AURA_ASPECTS = ["Pure", "Fire", "Earth", "Wind", "Water", "Force", "Life", "Sword"] as const;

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
        const aspectOptions = AURA_ASPECTS.map(
            (a) => `<option value="${a}" ${a === character.coreAspect ? "selected" : ""}>${a}</option>`
        ).join("");

        const li = document.createElement("li");
        li.className = "list-item list-item-column";
        li.innerHTML = `
            <div class="char-inspect-top">
                <div class="item-main">
                    <strong>${escapeHtml(character.name)}</strong>
                    <span class="meta">
                        Stage: ${escapeHtml(character.stage)} &bull;
                        Core: ${escapeHtml(character.coreAspect)} (${character.madraCurrent.toFixed(0)}/${character.madraMax.toFixed(0)}, density ${character.coreDensity.toFixed(0)}) &bull;
                        Zone: ${escapeHtml(character.zoneId)} (${character.x.toFixed(1)}, ${character.y.toFixed(1)})
                    </span>
                </div>
                <button type="button" class="btn-danger-outline" data-action="delete-char">Delete</button>
            </div>
            <div class="cultivation-controls">
                <select class="compact-select" data-field="stage" aria-label="Stage">
                    <option value="Foundation" ${character.stage === "Foundation" ? "selected" : ""}>Foundation</option>
                    <option value="Copper" ${character.stage === "Copper" ? "selected" : ""}>Copper (Copper Sight)</option>
                </select>
                <select class="compact-select" data-field="aspect" aria-label="Core Aspect">
                    ${aspectOptions}
                </select>
                <button type="button" class="btn-secondary" data-action="fill-density">100% Density</button>
                <button type="button" class="btn-primary" data-action="apply-cultivation">Apply</button>
            </div>
        `;

        li.querySelector<HTMLButtonElement>('[data-action="delete-char"]')?.addEventListener("click", () => {
            void handleDeleteCharacter(character);
        });

        li.querySelector<HTMLButtonElement>('[data-action="apply-cultivation"]')?.addEventListener("click", () => {
            const stage = li.querySelector<HTMLSelectElement>('[data-field="stage"]')?.value;
            const coreAspect = li.querySelector<HTMLSelectElement>('[data-field="aspect"]')?.value;
            void handleUpdateCultivation(character, { stage, coreAspect });
        });

        li.querySelector<HTMLButtonElement>('[data-action="fill-density"]')?.addEventListener("click", () => {
            const selectedStage = li.querySelector<HTMLSelectElement>('[data-field="stage"]')?.value ?? character.stage;
            const stageCeiling = selectedStage === "Copper" ? 200 : 100;
            void handleUpdateCultivation(character, { stage: selectedStage, coreDensity: stageCeiling });
        });

        adminCharactersList.appendChild(li);
    }
}

async function handleUpdateCultivation(
    character: PlayerCharacterDto,
    payload: { stage?: string; coreAspect?: string; coreDensity?: number }
): Promise<void> {
    if (!state.adminAccount) {
        return;
    }

    try {
        const updated = await adminUpdateCultivation(state.adminAccount.id, character.id, payload);
        setFeedback(
            adminCharactersMessage,
            `Updated ${updated.name}: ${updated.stage} / ${updated.coreAspect} Core (density ${updated.coreDensity.toFixed(0)}).`
        );
        if (state.inspectedAccountId) {
            await inspectAccount(state.inspectedAccountId);
        }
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

// --- Event Bindings ---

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

adminTickRateForm.addEventListener("submit", (event) => {
    event.preventDefault();
    const parsed = Number.parseInt(adminTickRateInput.value, 10);
    void applyTickRate(parsed);
});

(Object.values(tuningInputs) as HTMLInputElement[]).forEach((input) => {
    input.addEventListener("input", () => {
        setTuningDirty(true);
        updateTuningPreviews();
    });
});

adminTuningForm.addEventListener("submit", (event) => {
    event.preventDefault();
    const parsed = readTuningForm();
    if (!parsed) {
        setFeedback(adminTuningMessage, "Please enter valid numeric values for all tuning fields.", true);
        return;
    }
    void saveTuning(parsed);
});

adminTuningReloadBtn.addEventListener("click", () => {
    void refreshTuning().then(() => {
        const activeName = getActivePreset()?.name ?? state.activePresetId;
        setFeedback(adminTuningMessage, `Reverted unsaved edits and reloaded "${activeName}" from SQL.`);
    });
});

adminSkillTuneSelect.addEventListener("change", () => {
    selectSkillTune(adminSkillTuneSelect.value);
});

adminSkillTuneForm.addEventListener("submit", (event) => {
    event.preventDefault();
    const parsed = readSkillTuneForm();
    if (!parsed) {
        setFeedback(adminSkillTuneMessage, "Select a skill and enter a valid XP multiplier.", true);
        return;
    }
    void saveSkillTuningEntry(parsed);
});

adminSkillTuneClearBtn.addEventListener("click", () => {
    if (!state.selectedSkillId) {
        return;
    }
    void saveSkillTuningEntry({
        skillId: state.selectedSkillId,
        xpGainMultiplier: 1,
        speedBonusAtCap: null,
        yieldBonusAtCap: null,
        qualityBonusAtCap: null,
        softGateLevel: null,
        softGatePenalty: null,
        baseCastSeconds: null
    });
});

adminSkillTuneReloadBtn.addEventListener("click", () => {
    void refreshSkillTuning().then(() => {
        setFeedback(adminSkillTuneMessage, "Reloaded per-skill tuning from SQL.");
    });
});

adminSaveAsPresetBtn.addEventListener("click", async () => {
    if (!state.adminAccount) {
        return;
    }
    const name = adminNewPresetNameInput.value.trim();
    if (!name) {
        setFeedback(adminTuningMessage, "Enter a name for the new preset first (e.g. Live Prod).", true);
        adminNewPresetNameInput.focus();
        return;
    }
    const parsed = readTuningForm();
    if (!parsed) {
        setFeedback(adminTuningMessage, "Please enter valid numeric values for all tuning fields.", true);
        return;
    }

    try {
        const snapshot = await adminCreateTuningPreset(state.adminAccount.id, name, parsed);
        adminNewPresetNameInput.value = "";
        applyTuningState(snapshot);
        const activeName = getActivePreset()?.name ?? name;
        setFeedback(adminTuningMessage, `Created & activated SQL preset "${activeName}" with your current values.`);
    } catch (error) {
        setFeedback(adminTuningMessage, (error as Error).message, true);
    }
});

adminTuningResetBtn.addEventListener("click", async () => {
    if (!state.adminAccount) {
        return;
    }
    const active = getActivePreset();
    if (!active || !active.isBuiltIn) {
        return;
    }
    if (!window.confirm(`Reset preset "${active.name}" in SQL back to its factory defaults? (Other presets are untouched.)`)) {
        return;
    }
    try {
        const snapshot = await adminResetTuningPreset(state.adminAccount.id, active.id);
        applyTuningState(snapshot);
        setFeedback(adminTuningMessage, `Reset "${active.name}" back to factory defaults in SQL.`);
    } catch (error) {
        setFeedback(adminTuningMessage, (error as Error).message, true);
    }
});

adminTuningDeleteBtn.addEventListener("click", async () => {
    if (!state.adminAccount) {
        return;
    }
    const active = getActivePreset();
    if (!active || active.isBuiltIn) {
        return;
    }
    if (!window.confirm(`Delete custom SQL preset "${active.name}"?`)) {
        return;
    }
    try {
        const snapshot = await adminDeleteTuningPreset(state.adminAccount.id, active.id);
        applyTuningState(snapshot);
        const nextName = getActivePreset()?.name ?? snapshot.activePresetId;
        setFeedback(adminTuningMessage, `Deleted preset "${active.name}" and switched active tuning to "${nextName}".`);
    } catch (error) {
        setFeedback(adminTuningMessage, (error as Error).message, true);
    }
});

document.querySelectorAll<HTMLButtonElement>("[data-tick-preset]").forEach((btn) => {
    btn.addEventListener("click", () => {
        const preset = Number.parseInt(btn.dataset.tickPreset ?? "", 10);
        if (!Number.isNaN(preset)) {
            adminTickRateInput.value = preset.toString();
            void applyTickRate(preset);
        }
    });
});

adminAuraSpawnForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    if (!state.adminAccount) {
        return;
    }

    const name = auraNameInput.value.trim();
    const aspect = auraAspectSelect.value;
    const secondaryAspect = auraSecondaryAspectSelect.value || null;
    const x = Number.parseFloat(auraXInput.value);
    const y = Number.parseFloat(auraYInput.value);
    const z = Number.parseFloat(auraZInput.value);
    const radius = Number.parseFloat(auraRadiusInput.value);
    const amountPerCell = Number.parseFloat(auraAmountInput.value);
    const density = Number.parseFloat(auraDensityInput.value);
    const regenPerSecond = Number.parseFloat(auraRegenInput.value);
    const zoneId = auraZoneInput.value.trim() || "StartingValley_Center";

    if ([x, y, z, radius, amountPerCell, density, regenPerSecond].some((v) => Number.isNaN(v))) {
        setFeedback(adminAuraMessage, "Please enter valid numeric values for position, radius, amount, density, and regen.", true);
        return;
    }

    try {
        const res = await adminSpawnAuraField(state.adminAccount.id, {
            zoneId,
            name: name || undefined,
            sourceKind: "AdminField",
            aspect,
            secondaryAspect,
            x,
            y,
            z,
            radius,
            amountPerCell,
            density,
            regenPerSecond,
            persistToSql: true
        });
        auraNameInput.value = "";
        const aspectLabel = res.secondaryAspect ? `${res.aspect} + ${res.secondaryAspect}` : res.aspect;
        setFeedback(
            adminAuraMessage,
            `Saved & spawned ${aspectLabel} Aura Source "${res.name ?? aspectLabel}" (${res.cellsInfused} cells, Density ${res.density}x, Amt ${res.amountPerCell}/cell) at (${res.x}, ${res.y}, Z:${res.z ?? 0}) in ${res.zoneId}.`
        );
        await refreshAuraSources();
    } catch (error) {
        setFeedback(adminAuraMessage, (error as Error).message, true);
    }
});

refreshAuraSourcesBtn.addEventListener("click", () => {
    void refreshAuraSources();
});

document.querySelectorAll<HTMLButtonElement>("[data-aura-density]").forEach((btn) => {
    btn.addEventListener("click", () => {
        const density = btn.dataset.auraDensity;
        if (density) {
            auraDensityInput.value = density;
        }
    });
});

void bootAdmin();
