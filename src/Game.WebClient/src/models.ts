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
}

export interface WorldStateSnapshot {
    serverTick: number;
    zoneId: string;
    selfCharacterId: string;
    chunkX: number;
    chunkY: number;
    entities: WorldEntitySnapshot[];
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
    isLocal: boolean;
}
