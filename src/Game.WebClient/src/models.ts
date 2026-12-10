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

export interface EnterWorldResult {
    success: boolean;
    message: string;
    character: PlayerCharacterDto | null;
}

export interface WorldEntityView {
    id: string;
    name: string;
    stage: string;
    zoneId: string;
    x: number;
    y: number;
    facingX: number;
    facingY: number;
    isLocal: boolean;
}
