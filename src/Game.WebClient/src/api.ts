import {
    AccountDto,
    ActiveSessionDto,
    AffiliationsResponse,
    AuraFieldSpawnResult,
    ChunkWorldBakePreviewDto,
    ChunkWorldBakeResultDto,
    ChunkWorldMapDto,
    ChunkWorldMutateResultDto,
    GameTuningDto,
    NpcAdminStateDto,
    PlayerCharacterDto,
    SacredValleyZoneDto,
    ServerSettingsDto,
    SkillTuningEntryDto,
    SkillTuningStateDto,
    TuningStateDto,
    WorldAuraSourceDto
} from "./models.js";

async function parseError(response: Response): Promise<string> {
    let errorMessage = `Request failed (${response.status})`;
    try {
        const payload = (await response.json()) as { error?: string };
        if (payload?.error) {
            errorMessage = payload.error;
        }
    } catch {
        // Fall back to HTTP status text if body is not JSON.
    }
    return errorMessage;
}

async function parseJsonOrThrow<T>(response: Response): Promise<T> {
    if (!response.ok) {
        throw new Error(await parseError(response));
    }
    return (await response.json()) as T;
}

async function ensureOk(response: Response): Promise<void> {
    if (!response.ok) {
        throw new Error(await parseError(response));
    }
}

function adminHeaders(adminAccountId: string, includeJson = false): Record<string, string> {
    const headers: Record<string, string> = {
        "X-Account-Id": adminAccountId
    };
    if (includeJson) {
        headers["Content-Type"] = "application/json";
    }
    return headers;
}

// --- Player Client Endpoints ---

export async function loginAccount(displayName: string): Promise<AccountDto> {
    const response = await fetch("/api/auth/login", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ displayName })
    });
    return parseJsonOrThrow<AccountDto>(response);
}

export async function registerAccount(displayName: string): Promise<AccountDto> {
    const response = await fetch("/api/auth/register", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ displayName })
    });
    return parseJsonOrThrow<AccountDto>(response);
}

export async function getAccountById(accountId: string): Promise<AccountDto> {
    const response = await fetch(`/api/auth/accounts/${encodeURIComponent(accountId)}`);
    return parseJsonOrThrow<AccountDto>(response);
}

export async function getCharacters(accountId: string): Promise<PlayerCharacterDto[]> {
    const response = await fetch(`/api/accounts/${encodeURIComponent(accountId)}/characters`);
    return parseJsonOrThrow<PlayerCharacterDto[]>(response);
}

export async function getAffiliations(): Promise<AffiliationsResponse> {
    const response = await fetch("/api/affiliations");
    return parseJsonOrThrow<AffiliationsResponse>(response);
}

export async function getSacredValleyZones(): Promise<SacredValleyZoneDto[]> {
    const response = await fetch("/api/zones/sacred-valley");
    return parseJsonOrThrow<SacredValleyZoneDto[]>(response);
}

export async function createCharacter(
    accountId: string,
    name: string,
    clanId?: string,
    schoolId?: string | null
): Promise<PlayerCharacterDto> {
    const response = await fetch("/api/characters", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ accountId, name, clanId: clanId ?? "wei", schoolId: schoolId || null })
    });
    return parseJsonOrThrow<PlayerCharacterDto>(response);
}

export async function deleteCharacter(characterId: string): Promise<void> {
    const response = await fetch(`/api/characters/${encodeURIComponent(characterId)}`, {
        method: "DELETE"
    });
    await ensureOk(response);
}

// --- Admin Console Endpoints (requires SQL IsAdmin = true via X-Account-Id header) ---

export async function adminGetAccounts(adminAccountId: string): Promise<AccountDto[]> {
    const response = await fetch("/api/admin/accounts", {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<AccountDto[]>(response);
}

export async function adminGetSessions(adminAccountId: string): Promise<ActiveSessionDto[]> {
    const response = await fetch("/api/admin/sessions", {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<ActiveSessionDto[]>(response);
}

export async function adminGetCharacters(
    adminAccountId: string,
    targetAccountId: string
): Promise<PlayerCharacterDto[]> {
    const response = await fetch(
        `/api/admin/accounts/${encodeURIComponent(targetAccountId)}/characters`,
        { headers: adminHeaders(adminAccountId) }
    );
    return parseJsonOrThrow<PlayerCharacterDto[]>(response);
}

export async function adminCreateAccount(
    adminAccountId: string,
    displayName: string,
    isAdmin: boolean
): Promise<AccountDto> {
    const response = await fetch("/api/admin/accounts", {
        method: "POST",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ displayName, isAdmin })
    });
    return parseJsonOrThrow<AccountDto>(response);
}

export async function adminSetAdminStatus(
    adminAccountId: string,
    targetAccountId: string,
    isAdmin: boolean
): Promise<AccountDto> {
    const response = await fetch(
        `/api/admin/accounts/${encodeURIComponent(targetAccountId)}/admin`,
        {
            method: "PUT",
            headers: adminHeaders(adminAccountId, true),
            body: JSON.stringify({ isAdmin })
        }
    );
    return parseJsonOrThrow<AccountDto>(response);
}

export async function adminDeleteAccount(
    adminAccountId: string,
    targetAccountId: string
): Promise<void> {
    const response = await fetch(
        `/api/admin/accounts/${encodeURIComponent(targetAccountId)}`,
        {
            method: "DELETE",
            headers: adminHeaders(adminAccountId)
        }
    );
    await ensureOk(response);
}

export async function adminDeleteCharacter(
    adminAccountId: string,
    characterId: string
): Promise<void> {
    const response = await fetch(
        `/api/admin/characters/${encodeURIComponent(characterId)}`,
        {
            method: "DELETE",
            headers: adminHeaders(adminAccountId)
        }
    );
    await ensureOk(response);
}

export async function adminGetSettings(adminAccountId: string): Promise<ServerSettingsDto> {
    const response = await fetch("/api/admin/settings", {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<ServerSettingsDto>(response);
}

export async function adminUpdateTickRate(
    adminAccountId: string,
    tickRatePerSecond: number
): Promise<ServerSettingsDto> {
    const response = await fetch("/api/admin/settings/tick-rate", {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ tickRatePerSecond })
    });
    return parseJsonOrThrow<ServerSettingsDto>(response);
}

export async function adminGetTuning(adminAccountId: string): Promise<TuningStateDto> {
    const response = await fetch("/api/admin/tuning", {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<TuningStateDto>(response);
}

export async function adminUpdateTuning(
    adminAccountId: string,
    values: GameTuningDto,
    presetId?: string
): Promise<TuningStateDto> {
    const response = await fetch("/api/admin/tuning", {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ values, presetId })
    });
    return parseJsonOrThrow<TuningStateDto>(response);
}

export async function adminActivateTuningPreset(
    adminAccountId: string,
    presetId: string
): Promise<TuningStateDto> {
    const response = await fetch(
        `/api/admin/tuning/presets/${encodeURIComponent(presetId)}/activate`,
        {
            method: "POST",
            headers: adminHeaders(adminAccountId)
        }
    );
    return parseJsonOrThrow<TuningStateDto>(response);
}

export async function adminCreateTuningPreset(
    adminAccountId: string,
    name: string,
    values: GameTuningDto
): Promise<TuningStateDto> {
    const response = await fetch("/api/admin/tuning/presets", {
        method: "POST",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ name, values })
    });
    return parseJsonOrThrow<TuningStateDto>(response);
}

export async function adminResetTuningPreset(
    adminAccountId: string,
    presetId: string
): Promise<TuningStateDto> {
    const response = await fetch(
        `/api/admin/tuning/presets/${encodeURIComponent(presetId)}/reset`,
        {
            method: "POST",
            headers: adminHeaders(adminAccountId)
        }
    );
    return parseJsonOrThrow<TuningStateDto>(response);
}

export async function adminDeleteTuningPreset(
    adminAccountId: string,
    presetId: string
): Promise<TuningStateDto> {
    const response = await fetch(
        `/api/admin/tuning/presets/${encodeURIComponent(presetId)}`,
        {
            method: "DELETE",
            headers: adminHeaders(adminAccountId)
        }
    );
    return parseJsonOrThrow<TuningStateDto>(response);
}

export async function adminGetSkillTuning(adminAccountId: string): Promise<SkillTuningStateDto> {
    const response = await fetch("/api/admin/skill-tuning", {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<SkillTuningStateDto>(response);
}

export async function adminUpdateSkillTuning(
    adminAccountId: string,
    entries: SkillTuningEntryDto[]
): Promise<SkillTuningStateDto> {
    const response = await fetch("/api/admin/skill-tuning", {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ entries })
    });
    return parseJsonOrThrow<SkillTuningStateDto>(response);
}

export interface AdminCultivationUpdatePayload {
    stage?: string;
    coreAspect?: string;
    coreDensity?: number;
    coreId?: string;
    secondaryAspect?: string | null;
    secondaryWeight?: number;
    madraCurrent?: number;
    madraMax?: number;
    fillMadra?: boolean;
    health?: number;
    fillHealth?: boolean;
    channelHeat?: number;
    clearChannelBurn?: boolean;
    x?: number;
    y?: number;
    z?: number;
    activateCore?: boolean;
    clanId?: string;
    schoolId?: string | null;
    clearSchool?: boolean;
}

export async function adminUpdateCultivation(
    adminAccountId: string,
    characterId: string,
    payload: AdminCultivationUpdatePayload
): Promise<PlayerCharacterDto> {
    const response = await fetch(
        `/api/admin/characters/${encodeURIComponent(characterId)}/cultivation`,
        {
            method: "PUT",
            headers: adminHeaders(adminAccountId, true),
            body: JSON.stringify(payload)
        }
    );
    return parseJsonOrThrow<PlayerCharacterDto>(response);
}

export async function adminGrantItem(
    adminAccountId: string,
    characterId: string,
    payload: { itemDefinitionId: string; quantity?: number; containerId?: string | null }
): Promise<{ message: string }> {
    const response = await fetch(
        `/api/admin/characters/${encodeURIComponent(characterId)}/grant-item`,
        {
            method: "POST",
            headers: adminHeaders(adminAccountId, true),
            body: JSON.stringify({
                itemDefinitionId: payload.itemDefinitionId,
                quantity: payload.quantity ?? 1,
                containerId: payload.containerId ?? null
            })
        }
    );
    return parseJsonOrThrow<{ message: string }>(response);
}

export async function adminSplitCore(
    adminAccountId: string,
    characterId: string
): Promise<{ message: string; character: PlayerCharacterDto }> {
    const response = await fetch(
        `/api/admin/characters/${encodeURIComponent(characterId)}/cores/split`,
        {
            method: "POST",
            headers: adminHeaders(adminAccountId)
        }
    );
    return parseJsonOrThrow<{ message: string; character: PlayerCharacterDto }>(response);
}

export async function adminGetAuraSources(adminAccountId: string): Promise<WorldAuraSourceDto[]> {
    const response = await fetch("/api/admin/aura/sources", {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<WorldAuraSourceDto[]>(response);
}

export async function adminDeleteAuraSource(
    adminAccountId: string,
    sourceId: string
): Promise<void> {
    const response = await fetch(
        `/api/admin/aura/sources/${encodeURIComponent(sourceId)}`,
        {
            method: "DELETE",
            headers: adminHeaders(adminAccountId)
        }
    );
    await ensureOk(response);
}

export async function adminSpawnAuraField(
    adminAccountId: string,
    payload: {
        zoneId?: string;
        name?: string;
        sourceKind?: string;
        aspect: string;
        secondaryAspect?: string | null;
        x: number;
        y: number;
        z?: number;
        radius: number;
        amountPerCell: number;
        density: number;
        regenPerSecond?: number;
        persistToSql?: boolean;
    }
): Promise<AuraFieldSpawnResult> {
    const response = await fetch("/api/admin/aura/spawn", {
        method: "POST",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify(payload)
    });
    return parseJsonOrThrow<AuraFieldSpawnResult>(response);
}

export async function adminGetNpcState(adminAccountId: string): Promise<NpcAdminStateDto> {
    const response = await fetch("/api/admin/npcs", {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<NpcAdminStateDto>(response);
}

export async function adminUpdateNpcTemplate(
    adminAccountId: string,
    templateId: string,
    payload: Record<string, unknown>
): Promise<{ message: string; state: NpcAdminStateDto }> {
    const response = await fetch(`/api/admin/npcs/templates/${encodeURIComponent(templateId)}`, {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify(payload)
    });
    return parseJsonOrThrow<{ message: string; state: NpcAdminStateDto }>(response);
}

export async function adminUpdateShopStock(
    adminAccountId: string,
    shopId: string,
    payload: Record<string, unknown>
): Promise<{ message: string; state: NpcAdminStateDto }> {
    const response = await fetch(`/api/admin/npcs/shops/${encodeURIComponent(shopId)}/stock`, {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify(payload)
    });
    return parseJsonOrThrow<{ message: string; state: NpcAdminStateDto }>(response);
}

export async function adminSetGuardThreshold(
    adminAccountId: string,
    threshold: number
): Promise<{ message: string; state: NpcAdminStateDto }> {
    const response = await fetch("/api/admin/npcs/guard-threshold", {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ threshold })
    });
    return parseJsonOrThrow<{ message: string; state: NpcAdminStateDto }>(response);
}

export async function adminSetWorldTimeOfDay(
    adminAccountId: string,
    hours: number
): Promise<{ message: string; state: NpcAdminStateDto }> {
    const response = await fetch("/api/admin/npcs/world-time", {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ hours })
    });
    return parseJsonOrThrow<{ message: string; state: NpcAdminStateDto }>(response);
}

export async function adminResetNpcDefaults(
    adminAccountId: string
): Promise<{ message: string; state: NpcAdminStateDto }> {
    const response = await fetch("/api/admin/npcs/reset", {
        method: "POST",
        headers: adminHeaders(adminAccountId, true),
        body: "{}"
    });
    return parseJsonOrThrow<{ message: string; state: NpcAdminStateDto }>(response);
}

export async function adminGetChunkWorld(adminAccountId: string): Promise<ChunkWorldMapDto> {
    const response = await fetch("/api/admin/chunk-world", {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<ChunkWorldMapDto>(response);
}

export async function adminNudgeChunkPlacement(
    adminAccountId: string,
    zoneId: string,
    body: {
        originGX?: number;
        originGY?: number;
        deltaGX?: number;
        deltaGY?: number;
        shiftLinkedEdges?: boolean;
    }
): Promise<ChunkWorldMutateResultDto> {
    const response = await fetch(`/api/admin/chunk-world/placements/${encodeURIComponent(zoneId)}`, {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify(body)
    });
    return parseJsonOrThrow<ChunkWorldMutateResultDto>(response);
}

export async function adminUpdateChunkEdge(
    adminAccountId: string,
    label: string,
    body: {
        minGX?: number;
        maxGX?: number;
        minGY?: number;
        maxGY?: number;
        deltaGX?: number;
        deltaGY?: number;
        isWalkable?: boolean;
    }
): Promise<ChunkWorldMutateResultDto> {
    const response = await fetch(`/api/admin/chunk-world/edges/${encodeURIComponent(label)}`, {
        method: "PUT",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify(body)
    });
    return parseJsonOrThrow<ChunkWorldMutateResultDto>(response);
}

export async function adminSetChunkEdgeWalkable(
    adminAccountId: string,
    label: string,
    isWalkable: boolean
): Promise<ChunkWorldMutateResultDto> {
    const response = await fetch(
        `/api/admin/chunk-world/edges/${encodeURIComponent(label)}/walkable`,
        {
            method: "POST",
            headers: adminHeaders(adminAccountId, true),
            body: JSON.stringify({ isWalkable })
        }
    );
    return parseJsonOrThrow<ChunkWorldMutateResultDto>(response);
}

export async function adminPreviewChunkEdgeBake(
    adminAccountId: string,
    edgeLabel?: string
): Promise<ChunkWorldBakePreviewDto> {
    const qs = edgeLabel ? `?edgeLabel=${encodeURIComponent(edgeLabel)}` : "";
    const response = await fetch(`/api/admin/chunk-world/bake-preview${qs}`, {
        headers: adminHeaders(adminAccountId)
    });
    return parseJsonOrThrow<ChunkWorldBakePreviewDto>(response);
}

export async function adminBakeChunkEdges(
    adminAccountId: string,
    edgeLabel?: string
): Promise<ChunkWorldBakeResultDto> {
    const response = await fetch("/api/admin/chunk-world/bake", {
        method: "POST",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ edgeLabel: edgeLabel || null })
    });
    return parseJsonOrThrow<ChunkWorldBakeResultDto>(response);
}

export async function adminTeleportToChunkEdge(
    adminAccountId: string,
    edgeLabel: string,
    characterName?: string
): Promise<ChunkWorldMutateResultDto> {
    const response = await fetch("/api/admin/chunk-world/teleport-to-edge", {
        method: "POST",
        headers: adminHeaders(adminAccountId, true),
        body: JSON.stringify({ edgeLabel, characterName: characterName || null })
    });
    return parseJsonOrThrow<ChunkWorldMutateResultDto>(response);
}

export async function adminResetChunkWorld(
    adminAccountId: string
): Promise<ChunkWorldMutateResultDto> {
    const response = await fetch("/api/admin/chunk-world/reset", {
        method: "POST",
        headers: adminHeaders(adminAccountId, true),
        body: "{}"
    });
    return parseJsonOrThrow<ChunkWorldMutateResultDto>(response);
}
