import {
    adminActivateTuningPreset,
    adminCreateTuningPreset,
    adminDeleteAuraSource,
    adminDeleteTuningPreset,
    adminGetAuraSources,
    adminGetNpcState,
    adminGetSettings,
    adminGetSkillTuning,
    adminGetTuning,
    adminResetNpcDefaults,
    adminResetTuningPreset,
    adminSetGuardThreshold,
    adminSetWorldTimeOfDay,
    adminSpawnAuraField,
    adminUpdateNpcTemplate,
    adminUpdateShopStock,
    adminUpdateSkillTuning,
    adminUpdateTickRate,
    adminUpdateTuning,
    getAccountById,
    loginAccount
} from "./api.js";
import {
    AccountDto,
    GameTuningDto,
    NpcAdminStateDto,
    NpcTemplateTuningDto,
    ServerStatusSnapshot,
    ShopTuningDto,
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
    auraSources: WorldAuraSourceDto[];
    tuningPresets: TuningPresetDto[];
    activePresetId: string;
    tuningDirty: boolean;
    skillCatalog: SkillDefinitionView[];
    skillEntries: SkillTuningEntryDto[];
    selectedSkillId: string | null;
    npcState: NpcAdminStateDto | null;
}

const state: AdminState = {
    adminAccount: null,
    auraSources: [],
    tuningPresets: [],
    activePresetId: "balanced",
    tuningDirty: false,
    skillCatalog: [],
    skillEntries: [],
    selectedSkillId: null,
    npcState: null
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
        refreshAuraSources(),
        refreshNpcTools()
    ]);
}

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
            <strong>${escapeAdminHtml(t.displayName)}</strong>
            <p class="tuning-hint">${escapeAdminHtml(t.role)} · ${escapeAdminHtml(t.templateId)}</p>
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
            <p class="tuning-hint">Loot: ${escapeAdminHtml(lootSummary)}</p>
            <label class="tuning-field">Loot JSON
                <textarea data-field="lootJson" rows="2" style="width:100%;">${escapeAdminHtml(JSON.stringify(t.loot ?? []))}</textarea>
            </label>
            <button type="button" class="btn-primary btn-compact" data-save-template="${escapeAdminHtml(t.templateId)}">Save Template</button>
        `;
        adminNpcTemplateList.appendChild(card);
    }
}

function renderNpcShops(shops: ShopTuningDto[]): void {
    adminNpcShopList.innerHTML = "";
    for (const shop of shops) {
        const wrap = document.createElement("div");
        wrap.className = "craft-recipe-card";
        wrap.innerHTML = `<strong>${escapeAdminHtml(shop.name)}</strong><p class="tuning-hint">${escapeAdminHtml(shop.id)}</p>`;
        for (const line of shop.stock) {
            const row = document.createElement("div");
            row.className = "tuning-grid";
            row.style.marginTop = "0.45rem";
            row.innerHTML = `
                <label class="tuning-field">${escapeAdminHtml(line.itemDefinitionId)}
                    <span class="tuning-hint">Buy / Sell / Stock</span>
                </label>
                <input data-shop="${escapeAdminHtml(shop.id)}" data-item="${escapeAdminHtml(line.itemDefinitionId)}" data-field="buy" type="number" min="0" step="1" value="${line.buyPriceScales}" />
                <input data-shop="${escapeAdminHtml(shop.id)}" data-item="${escapeAdminHtml(line.itemDefinitionId)}" data-field="sell" type="number" min="0" step="1" value="${line.sellPriceScales}" />
                <input data-shop="${escapeAdminHtml(shop.id)}" data-item="${escapeAdminHtml(line.itemDefinitionId)}" data-field="stock" type="number" min="0" step="1" value="${line.stockQuantity}" />
                <button type="button" class="btn-secondary btn-compact" data-save-shop-line="${escapeAdminHtml(shop.id)}" data-item="${escapeAdminHtml(line.itemDefinitionId)}">Save</button>
            `;
            wrap.appendChild(row);
        }
        adminNpcShopList.appendChild(wrap);
    }
}

function escapeAdminHtml(text: string): string {
    return text
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;");
}

function readOptionalNumber(input: HTMLInputElement): number | null {
    const raw = input.value.trim();
    if (!raw) {
        return null;
    }
    const n = Number.parseFloat(raw);
    return Number.isFinite(n) ? n : null;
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
