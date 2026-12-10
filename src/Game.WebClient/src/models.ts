// Client-side DTOs matching Game.Core / Game.Server JSON contracts (camelCase).

export interface AccountDto {
    id: string;
    displayName: string;
    highestStageReached: string;
    isAdmin: boolean;
    createdAt: string;
}

export interface PlayerCharacterDto {
    id: string;
    accountId: string;
    name: string;
    stage: string;
    zoneId: string;
    x: number;
    y: number;
    coreAspect: string;
    attunementAspect: string | null;
    attunementProgress: number;
    madraCurrent: number;
    madraMax: number;
    coreDensity: number;
    channelHeat: number;
    resonanceSeed: number;
    version: number;
    createdAt: string;
    lastSeenAt: string;
}

export interface ActiveSessionDto {
    connectionId: string;
    characterId: string;
    accountId: string;
    characterName: string;
    zoneId: string;
    enteredAtUtc: string;
}

export interface ServerStatusSnapshot {
    currentTick: number;
    tickRate: number;
    activePlayerCount: number;
    serverUptimeSeconds: number;
    databaseConnected: boolean;
}

export interface ServerSettingsDto {
    tickRatePerSecond: number;
    startingZoneId: string;
}

export interface EnterWorldResult {
    success: boolean;
    message: string;
    character: PlayerCharacterDto | null;
}

export interface BreakthroughResult {
    success: boolean;
    message: string;
    character: PlayerCharacterDto | null;
}

export interface StrikerEffectSnapshot {
    effectId: string;
    ownerCharacterId: string;
    aspect: string;
    style: string;
    originX: number;
    originY: number;
    dirX: number;
    dirY: number;
    range: number;
    progress: number;
}

export interface StrikerCastResult {
    success: boolean;
    message: string;
    effect: StrikerEffectSnapshot | null;
}

export interface VitalAuraCell {
    centerX: number;
    centerY: number;
    cellSize: number;
    aspect: string;
    density: number;
}

export interface PlayerCoreSnapshot {
    coreAspect: string;
    attunementAspect: string | null;
    attunementProgress: number;
    madraCurrent: number;
    madraMax: number;
    overfillMax: number;
    coreDensity: number;
    channelHeat: number;
    isBurned: boolean;
    canBreakthrough: boolean;
    canCastStriker: boolean;
    strikerLabel: string;
    activeAction: string;
    auraResonanceStatus: string;
    perceivedAmbientAspect: string | null;
    perceivedAmbientDensity: number | null;
}

export interface WorldEntitySnapshot {
    characterId: string;
    name: string;
    stage: string;
    zoneId: string;
    x: number;
    y: number;
    facingX: number;
    facingY: number;
    chunkX: number;
    chunkY: number;
    activeAction: string;
    isBurned: boolean;
}

export interface WorldStateSnapshot {
    serverTick: number;
    zoneId: string;
    selfCharacterId: string;
    chunkX: number;
    chunkY: number;
    entities: WorldEntitySnapshot[];
    selfCore: PlayerCoreSnapshot | null;
    auraCells: VitalAuraCell[] | null;
    activeEffects: StrikerEffectSnapshot[] | null;
}

export interface WorldEntityView {
    id: string;
    name: string;
    stage: string;
    zoneId: string;
    renderX: number;
    renderY: number;
    targetX: number;
    targetY: number;
    facingX: number;
    facingY: number;
    chunkX: number;
    chunkY: number;
    activeAction: string;
    isBurned: boolean;
    isLocal: boolean;
}
