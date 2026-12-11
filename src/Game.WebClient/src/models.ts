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
    coreSwingThreshold: number;
    overchargeLimitRatio: number;
    underchargeLimitRatio: number;
    madraRegenRate: number;
    cycleEfficiencyMultiplier: number;
    focusEfficiencyMultiplier: number;
    channelStrainMultiplier: number;
    channelRecoveryRate: number;
    coreGrowthMultiplier: number;
    overchargeFatigue: number;
    underchargeFatigue: number;
    activeCoreId?: string | null;
    coreSplitRetentionRatio?: number;
    coreSwitchStrainCost?: number;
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
    x: number;
    y: number;
}

export interface AuraFieldSpawnResult {
    zoneId: string;
    aspect: string;
    x: number;
    y: number;
    radius: number;
    amountPerCell: number;
    density: number;
    cellsInfused: number;
    secondaryAspect?: string | null;
}

export interface CoreOperationResult {
    success: boolean;
    message: string;
    character: PlayerCharacterDto | null;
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
    amount: number;
    secondaryAspect?: string | null;
    secondaryRatio?: number;
}

export interface CyclingFlowSnapshot {
    isManualActive: boolean;
    streamAngle: number;
    angularVelocity: number;
    streamRadius: number;
    pressureLevel: number;
    targetPressureMin: number;
    targetPressureMax: number;
    isPressureInZone: boolean;
    breathPhase: number;
    breathBpm: number;
    breathSyncScore: number;
    lastBreathRating: string;
    flowQuality: number;
    detectedPattern: string;
    completedLoops: number;
    pressureActive: boolean;
    flowDirection: number;
    radialDir: number;
}

export interface PlayerCoreSummarySnapshot {
    coreId: string;
    coreIndex: number;
    name: string;
    dominantAspect: string;
    aspectSummary: string;
    madraCurrent: number;
    madraMax: number;
    coreDensity: number;
    coreDensityStagePercent: number;
    madraRegenRate: number;
    activeCyclingTechnique: string;
    isActive: boolean;
}

export interface PlayerCoreSnapshot {
    coreAspect: string;
    aspectSummary: string;
    aspectPotency: number;
    attunementAspect: string | null;
    attunementProgress: number;
    madraCurrent: number;
    madraMax: number;
    overfillMax: number;
    negativeMadraFloor: number;
    coreSwingThreshold: number;
    overchargeGrowthEfficiency: number;
    underchargeGrowthEfficiency: number;
    coreDensity: number;
    coreDensityStagePercent: number;
    coreDensityTier: number;
    madraRegenRate: number;
    channelStrain: number;
    isBurned: boolean;
    canFocus: boolean;
    canBreakthrough: boolean;
    canCastStriker: boolean;
    canSplitCore: boolean;
    coreSplitRetentionRatio: number;
    coreSwitchStrainCost: number;
    strikerLabel: string;
    activeAction: string;
    activeCyclingTechnique: string;
    targetPurifyAspect: string | null;
    targetAspectRatioJson: string | null;
    targetAspectRatioSummary: string | null;
    auraResonanceStatus: string;
    perceivedAmbientAspect: string | null;
    perceivedAmbientSecondaryAspect: string | null;
    perceivedAmbientDensity: number | null;
    perceivedAmbientAmount: number | null;
    activeCoreId: string;
    activeCoreName: string;
    cores: PlayerCoreSummarySnapshot[];
    cyclingFlow?: CyclingFlowSnapshot | null;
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
