// Client-side DTOs matching Game.Core / Game.Server JSON contracts (camelCase).

export interface AccountDto {
    id: string;
    displayName: string;
    highestStageReached: string;
    isAdmin: boolean;
    createdAt: string;
}

export interface PlayerCoreDto {
    id: string;
    characterId: string;
    coreIndex: number;
    name: string;
    aspectCompositionJson: string;
    activeCyclingTechnique: string;
    madraCurrent: number;
    madraMax: number;
    coreDensity: number;
}

export interface AffiliationDto {
    id: string;
    name: string;
    kind: string;
    pathName: string;
    summary: string;
    pathGoalWeights: Record<string, number>;
    signatureTechniqueIds: string[];
    primaryColor: string;
    secondaryColor: string;
}

export interface AffiliationsResponse {
    clans: AffiliationDto[];
    schools: AffiliationDto[];
}

export interface SacredValleyZoneDto {
    zoneId: string;
    displayName: string;
    kind: string;
    summary: string;
    affiliationId?: string | null;
    primaryAuraAspects: string[];
    connectedZoneIds: string[];
}

export interface PlayerCharacterDto {
    id: string;
    accountId: string;
    name: string;
    stage: string;
    zoneId: string;
    x: number;
    y: number;
    z?: number;
    health?: number;
    maxHealth?: number;
    coreAspect: string;
    attunementAspect: string | null;
    attunementProgress: number;
    madraCurrent: number;
    madraMax: number;
    coreDensity: number;
    channelHeat: number;
    resonanceSeed: number;
    clanId?: string;
    schoolId?: string | null;
    discoveredTechniqueIdsJson?: string;
    discoveredCyclingIdsJson?: string;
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
    cores?: PlayerCoreDto[] | null;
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

export interface ChunkWorldPolygonVertexDto {
    gx: number;
    gy: number;
}

export interface ChunkWorldPlacementDto {
    zoneId: string;
    originGX: number;
    originGY: number;
    flipScaleX: number;
    flipScaleY: number;
    minGX: number;
    minGY: number;
    maxGX: number;
    maxGY: number;
    /** True when ownership is a non-rect local polygon (complex zone shapes). */
    hasPolygon?: boolean;
    /** Global-space ring; prefer this over AABB rect when present (≥3 verts). */
    polygon?: ChunkWorldPolygonVertexDto[];
}

export interface ChunkWorldEdgeDto {
    zoneA: string;
    zoneB: string;
    minGX: number;
    maxGX: number;
    minGY: number;
    maxGY: number;
    label: string;
    isWalkable: boolean;
}

export interface ChunkWorldSessionDotDto {
    characterName: string;
    zoneId: string;
    x: number;
    y: number;
}

export interface ChunkWorldMapDto {
    placements: ChunkWorldPlacementDto[];
    edges: ChunkWorldEdgeDto[];
    sessions: ChunkWorldSessionDotDto[];
}

export interface EdgeHeightSampleDto {
    label: string;
    gx: number;
    gy: number;
    deltaH: number;
}

export interface ChunkWorldBakePreviewDto {
    edgeLabel?: string | null;
    maxDelta: number;
    threshold: number;
    samples: EdgeHeightSampleDto[];
}

export interface ChunkWorldMutateResultDto {
    message: string;
    map: ChunkWorldMapDto;
}

export interface ChunkWorldBakeResultDto extends ChunkWorldBakePreviewDto {
    message: string;
    verticesUpserted?: number;
    map?: ChunkWorldMapDto;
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
    z?: number;
    sourceId?: string | null;
    name?: string | null;
}

export interface WorldAuraSourceDto {
    id: string;
    zoneId: string;
    name: string;
    sourceKind: string;
    x: number;
    y: number;
    z: number;
    aspect: string;
    secondaryAspect?: string | null;
    secondaryRatio: number;
    peakDensity: number;
    peakAmount: number;
    radius: number;
    regenPerSecond: number;
    isActive: boolean;
    updatedAt: string;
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
    /** Target ReceiveWorldState rate while active (idle may be lower). */
    worldStateSendHz?: number;
}

export interface ServerSettingsDto {
    tickRatePerSecond: number;
    startingZoneId: string;
}

export interface GameTuningDto {
    playerHealthMultiplier: number;
    playerHealthRegenPerSecond: number;
    playerRespawnDelaySeconds: number;
    groundHealth: number;
    wallHealthMultiplier: number;

    abilityDamageMultiplier: number;
    densityDamageExponent: number;
    densityStepPerStage: number;
    weaknessMultiplierScale: number;

    strainMultiplier: number;
    channelRecoveryMultiplier: number;
    burnLockoutSeconds: number;
    passiveMadraRegenMultiplier: number;
    cyclingIntakeMultiplier: number;
    focusSpeedMultiplier: number;
    madraCapExpansionMultiplier: number;
    maxCoreCapacityCap: number;
    affinityShiftSpeedMultiplier: number;

    moveSpeedMultiplier: number;
    skillCooldownMultiplier: number;
    skillMadraCostMultiplier: number;
    auraRegenMultiplier: number;

    skillXpGainMultiplier: number;
    skillXpPrimaryFlat: number;
    skillXpPrimaryPercent: number;
    skillXpParentFlat: number;
    skillXpParentPercent: number;
    skillXpCurveBase: number;
    skillXpCurveExponent: number;
    skillMaxLevel: number;
    skillSpeedBonusAtCap: number;
    skillYieldBonusAtCap: number;
    skillQualityBonusAtCap: number;
    skillSoftGatePenalty: number;
    lootDropRateMultiplier: number;
}

export interface SkillNodeSnapshot {
    skillId: string;
    name: string;
    parentId: string | null;
    description: string;
    level: number;
    progress01: number;
    speedMult: number;
    yieldMult: number;
    qualityMult: number;
    isSacredArtsMirror: boolean;
    effectsMask: number;
    sortOrder: number;
    depth: number;
}

export interface SkillTreeSnapshot {
    skills: SkillNodeSnapshot[];
    maxLevel: number;
}

export interface CraftIngredientSnapshot {
    itemDefinitionId: string;
    displayName: string;
    quantity: number;
}

export interface CraftRecipeSnapshot {
    recipeId: string;
    name: string;
    description: string;
    kind: string;
    skillActionKind: string;
    primarySkillId: string | null;
    requiredStationKind: string;
    allowsHandCraft: boolean;
    stationInReach: boolean;
    softGateSkillLevel: number;
    defaultCastSeconds: number;
    canAttempt: boolean;
    blockedReason: string | null;
    inputs: CraftIngredientSnapshot[];
    outputs: CraftIngredientSnapshot[];
    sortOrder: number;
    requiresDiscovery?: boolean;
    isDiscovered?: boolean;
    meetsSkillGate?: boolean;
    hasMaterials?: boolean;
}

export interface CraftBookSnapshot {
    recipes: CraftRecipeSnapshot[];
    craftExecutionEnabled: boolean;
    isAdminView?: boolean;
}

export interface RuneCardSnapshot {
    id: string;
    name: string;
    role: string;
    description: string;
    inscribedItemId: string;
    canonicalPointsJson: string;
    softGateSkillLevel: number;
    isKnown: boolean;
}

export interface RuneBookSnapshot {
    runes: RuneCardSnapshot[];
    isAdminView?: boolean;
}

export interface CelebrationNotice {
    kind: string;
    title: string;
    message: string;
}

export interface SkillDefinitionView {
    id: string;
    name: string;
    parentId: string | null;
    description: string;
    effectsMask: number;
    softGateLevel: number;
    revealRequiresParentLevel: number | null;
    isSacredArtsMirror: boolean;
    sortOrder: number;
}

export interface SkillTuningEntryDto {
    skillId: string;
    xpGainMultiplier: number;
    speedBonusAtCap: number | null;
    yieldBonusAtCap: number | null;
    qualityBonusAtCap: number | null;
    softGateLevel: number | null;
    softGatePenalty: number | null;
    baseCastSeconds: number | null;
}

export interface SkillTuningStateDto {
    catalog: SkillDefinitionView[];
    entries: SkillTuningEntryDto[];
}

export interface TuningPresetDto {
    id: string;
    name: string;
    isBuiltIn: boolean;
    values: GameTuningDto;
}

export interface TuningStateDto {
    activePresetId: string;
    activeTuning: GameTuningDto;
    presets: TuningPresetDto[];
}

export interface NpcLootEntryDto {
    itemDefinitionId: string;
    minQuantity: number;
    maxQuantity: number;
    dropChance: number;
}

export interface NpcTemplateTuningDto {
    templateId: string;
    displayName: string;
    role: string;
    maxHealth: number;
    killXp: number;
    aiBehavior: string;
    aggroRadius: number;
    fleeHealthRatio: number;
    guardRadius: number;
    patrolRadius: number;
    loot: NpcLootEntryDto[];
    eatStartHour?: number | null;
    eatEndHour?: number | null;
    eatWaypointX?: number | null;
    eatWaypointY?: number | null;
    eatWaypointZ?: number | null;
    sleepStartHour?: number | null;
    sleepEndHour?: number | null;
    sleepWaypointX?: number | null;
    sleepWaypointY?: number | null;
    sleepWaypointZ?: number | null;
}

export interface ShopStockTuningDto {
    itemDefinitionId: string;
    buyPriceScales: number;
    sellPriceScales: number;
    stockQuantity: number;
}

export interface ShopTuningDto {
    id: string;
    name: string;
    stock: ShopStockTuningDto[];
}

export interface NpcAdminStateDto {
    templates: NpcTemplateTuningDto[];
    shops: ShopTuningDto[];
    guardAggroThreshold: number;
    worldTimeOfDayHours: number;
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
    originZ?: number;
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
    centerZ?: number;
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

export interface PathPoint {
    x: number;
    y: number;
}

export interface TechniqueBlueprint {
    id: string;
    name: string;
    aspect: string;
    techniqueType: string;
    enforcerTarget: string;
    forgerShape: string;
    description: string;
    canonicalPoints: PathPoint[];
}

export interface TechniquePathAnalysis {
    isValid: boolean;
    techniqueType: string;
    resolvedAspect: string;
    enforcerTarget: string;
    forgerShape: string;
    suggestedName: string;
    effectSummary: string;
    resonanceFit: number;
    requiredBpm: number;
    targetPressureMin: number;
    targetPressureMax: number;
    preferredDirection: number;
    requiresAmbientAura: boolean;
    estimatedMadraCost: number;
    estimatedStrainCost: number;
    powerMultiplier: number;
    validationMessage?: string | null;
}

export interface TechniqueWeaveSnapshot {
    isTechniqueMode: boolean;
    hasValidPath: boolean;
    classifiedType: string;
    resolvedAspect: string;
    enforcerTarget: string;
    forgerShape: string;
    suggestedName: string;
    effectSummary: string;
    resonanceFit: number;
    weaveProgress: number;
    pressureLevel: number;
    targetPressureMin: number;
    targetPressureMax: number;
    isPressureInZone: boolean;
    breathPhase: number;
    breathBpm: number;
    breathSyncScore: number;
    lastBreathRating: string;
    flowDirection: number;
    requiresAmbientAura: boolean;
    compatibleAuraAvailable: boolean;
    isBlockedByAura: boolean;
    estimatedMadraCost: number;
    estimatedStrainCost: number;
    statusMessage: string;
}

export interface PlayerTechniqueSummarySnapshot {
    id: string;
    coreId: string;
    slotIndex: number;
    name: string;
    techniqueType: string;
    aspect: string;
    enforcerTarget: string;
    forgerShape: string;
    pathPointsJson: string;
    resonanceScore: number;
    bindingMastery: number;
    madraCost: number;
    strainCost: number;
    powerMultiplier: number;
}

export interface EquippedItemActionSnapshot {
    containerId: string;
    itemId: string;
    itemName: string;
    iconGlyph: string;
    equipSlot: string;
    actionId: string;
    label: string;
    kind: string;
    aspect?: string | null;
    range: number;
    cooldownSeconds: number;
}

export interface ActiveEnforcerBuffSnapshot {
    name: string;
    aspect: string;
    target: string;
    remainingSeconds: number;
    totalSeconds: number;
    moveSpeedBonus: number;
    strikePowerBonus: number;
    strainReduction: number;
}

export interface ForgedConstructSnapshot {
    constructId: string;
    ownerCharacterId: string;
    name: string;
    aspect: string;
    shape: string;
    x: number;
    y: number;
    z?: number;
    dirX: number;
    dirY: number;
    radius: number;
    remainingRatio: number;
}

export interface RulerZoneSnapshot {
    zoneEffectId: string;
    ownerCharacterId: string;
    name: string;
    aspect: string;
    centerX: number;
    centerY: number;
    centerZ?: number;
    radius: number;
    progress: number;
}

export interface WorldFieldEffectSnapshot {
    fieldId: string;
    ownerCharacterId?: string | null;
    kind: string;
    source: string;
    aspect: string;
    x: number;
    y: number;
    z: number;
    radius: number;
    intensity: number;
    remainingRatio: number;
    colorHint: string;
    canPromoteToPersistent: boolean;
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
    techniqueWeave?: TechniqueWeaveSnapshot | null;
    techniques?: PlayerTechniqueSummarySnapshot[] | null;
    activeEnforcer?: ActiveEnforcerBuffSnapshot | null;
    equippedActions?: EquippedItemActionSnapshot[] | null;
    itemActionCooldownRemaining?: number;
    repairCastRemaining?: number;
    repairCastTotal?: number;
    repairCastLabel?: string | null;
    celebrations?: CelebrationNotice[] | null;
    hunger?: number;
    maxHunger?: number;
    thirst?: number;
    maxThirst?: number;
}

export interface WorldTileSnapshot {
    tileX: number;
    tileY: number;
    z: number;
    tileType: string;
    health?: number;
    maxHealth?: number;
}

export interface DamageEventSnapshot {
    eventId: string;
    x: number;
    y: number;
    z: number;
    amount: number;
    aspect: string;
    targetKind: string;
    tag: string;
    progress: number;
}

export interface WorldContainerSnapshot {
    containerId: string;
    containerType: string;
    name: string;
    ownerCharacterId?: string | null;
    x: number;
    y: number;
    z: number;
    itemCount: number;
    maxSlots: number;
    isFollowing: boolean;
    itemDefinitionId?: string | null;
    iconGlyph?: string | null;
    colorHex?: string | null;
    quantity?: number;
    emittedAuraAspect?: string | null;
    haulerProfile?: string | null;
}

export interface ItemActionView {
    id: string;
    label: string;
    kind: string;
    power: number;
    range: number;
    aspect?: string | null;
    cooldownSeconds: number;
    castSeconds?: number;
}

export interface InventoryItemView {
    itemId: string;
    itemDefinitionId: string;
    name: string;
    description: string;
    category: string;
    sizeCategory: string;
    bulk: number;
    unitWeight: number;
    totalWeight: number;
    quantity: number;
    maxStack: number;
    slotIndex: number;
    healHealth: number;
    restoreMadra: number;
    emittedAuraAspect?: string | null;
    iconGlyph: string;
    colorHex: string;
    actions: ItemActionView[];
    equipSlot?: string | null;
}

export interface InventoryContainerView {
    containerId: string;
    containerType: string;
    name: string;
    isWorldContainer: boolean;
    isAvailable: boolean;
    unavailableReason?: string | null;
    isPrivate: boolean;
    isStealable: boolean;
    isEquipped: boolean;
    isFollowing: boolean;
    usedSlots: number;
    maxSlots: number;
    currentWeight: number;
    maxWeight: number;
    maxItemBulk: number;
    distance?: number | null;
    items: InventoryItemView[];
}

export interface CharacterInventorySnapshot {
    characterId: string;
    handsEncumbranceMultiplier: number;
    containers: InventoryContainerView[];
}

export interface InventoryActionResult {
    success: boolean;
    message: string;
    inventory: CharacterInventorySnapshot | null;
}

export interface ItemDefinitionDto {
    id: string;
    name: string;
    description: string;
    category: string;
    sizeCategory: string;
    bulk: number;
    weight: number;
    maxStack: number;
    healHealth: number;
    restoreMadra: number;
    emittedAuraAspect?: string | null;
    emittedAuraStrength: number;
    iconGlyph: string;
    colorHex: string;
    actionsJson?: string | null;
    equipSlot?: string | null;
}

export interface WorldContainerAdminDto {
    id: string;
    ownerCharacterId?: string | null;
    containerType: string;
    name: string;
    maxSlots: number;
    maxWeight: number;
    maxItemBulk: number;
    isFollowing: boolean;
    zoneId?: string | null;
    x: number;
    y: number;
    z: number;
    items: Array<{ id: string; itemDefinitionId: string; quantity: number; slotIndex: number }>;
}

export interface TerrainVertexSnapshot {
    vertexX: number;
    vertexY: number;
    z: number;
}

export interface WorldEntitySnapshot {
    characterId: string;
    name: string;
    stage: string;
    zoneId: string;
    x: number;
    y: number;
    z: number;
    facingX: number;
    facingY: number;
    chunkX: number;
    chunkY: number;
    activeAction: string;
    isBurned: boolean;
    activeEnforcerTarget?: string | null;
    activeEnforcerAspect?: string | null;
    health?: number;
    maxHealth?: number;
}

export interface WorldNpcSnapshot {
    npcId: string;
    templateId: string;
    name: string;
    role: string;
    zoneId: string;
    x: number;
    y: number;
    z: number;
    facingX: number;
    facingY: number;
    chunkX: number;
    chunkY: number;
    health: number;
    maxHealth: number;
    currentDuty: string;
    isHostile: boolean;
    canTalk: boolean;
    offersShop: boolean;
    iconGlyph: string;
    colorHex: string;
    isAlive: boolean;
}

/** Compact pose/vitals patch for an NPC already known from a prior full snapshot. */
export interface WorldNpcMotionSnapshot {
    npcId: string;
    x: number;
    y: number;
    z: number;
    facingX: number;
    facingY: number;
    chunkX: number;
    chunkY: number;
    health: number;
    currentDuty: string;
    isHostile: boolean;
    canTalk: boolean;
    isAlive: boolean;
}

export interface QuestLogEntrySnapshot {
    questId: string;
    title: string;
    description: string;
    kind: string;
    status: string;
    progress: number;
    requiredCount: number;
    giverName?: string | null;
}

export interface ShopOfferSnapshot {
    itemDefinitionId: string;
    itemName: string;
    buyPriceScales: number;
    sellPriceScales: number;
    stockRemaining: number;
}

export interface NpcTeachOfferSnapshot {
    kind: string;
    id: string;
    label: string;
    summary: string;
    alreadyKnown: boolean;
}

export interface NpcInteractResult {
    success: boolean;
    message: string;
    npcId?: string | null;
    npcName?: string | null;
    role?: string | null;
    offersShop?: boolean;
    shopId?: string | null;
    availableQuests?: QuestLogEntrySnapshot[] | null;
    activeQuests?: QuestLogEntrySnapshot[] | null;
    shopOffers?: ShopOfferSnapshot[] | null;
    questLog?: QuestLogEntrySnapshot[] | null;
    teachOffers?: NpcTeachOfferSnapshot[] | null;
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
    forgedConstructs?: ForgedConstructSnapshot[] | null;
    rulerZones?: RulerZoneSnapshot[] | null;
    worldFields?: WorldFieldEffectSnapshot[] | null;
    worldTiles?: WorldTileSnapshot[] | null;
    terrainVertices?: TerrainVertexSnapshot[] | null;
    damageEvents?: DamageEventSnapshot[] | null;
    worldContainers?: WorldContainerSnapshot[] | null;
    npcs?: WorldNpcSnapshot[] | null;
    worldTimeOfDayHours?: number;
    /** Sim ticks since prior broadcast for this client; used for packet-loss math. */
    netSendStride?: number;
    /** Capped tile slice metadata — upsert immediately; prune only when generation completes. */
    tileStream?: WorldTileStreamInfo | null;
    /** When true, merge npcMotions onto the existing list instead of replacing via npcs. */
    npcDelta?: boolean;
    npcMotions?: WorldNpcMotionSnapshot[] | null;
}

export interface WorldTileStreamInfo {
    generation: number;
    offset: number;
    total: number;
    /** Authoritative full sync when complete — client must not wipe mid-stream. */
    replace: boolean;
}

export interface WorldEntityView {
    id: string;
    name: string;
    stage: string;
    zoneId: string;
    renderX: number;
    renderY: number;
    renderZ: number;
    targetX: number;
    targetY: number;
    targetZ: number;
    facingX: number;
    facingY: number;
    chunkX: number;
    chunkY: number;
    activeAction: string;
    isBurned: boolean;
    activeEnforcerTarget?: string | null;
    activeEnforcerAspect?: string | null;
    health: number;
    maxHealth: number;
    isLocal: boolean;
}
