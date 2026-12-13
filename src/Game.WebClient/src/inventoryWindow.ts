import {
    CharacterInventorySnapshot,
    InventoryActionResult,
    InventoryContainerView,
    InventoryItemView
} from "./models.js";

export interface InventoryWindowElements {
    modal: HTMLElement;
    closeButton: HTMLButtonElement;
    refreshButton: HTMLButtonElement;
    craftButton?: HTMLButtonElement | null;
    encumbranceBanner: HTMLElement;
    containerTabs: HTMLElement;
    containerMetaCard: HTMLElement;
    itemList: HTMLElement;
    feedback: HTMLParagraphElement;
}

export interface InventoryCallbacks {
    fetchInventory: () => Promise<CharacterInventorySnapshot | null>;
    transferItem: (
        sourceContainerId: string,
        itemId: string,
        destContainerId: string,
        quantity: number
    ) => Promise<InventoryActionResult>;
    useItem: (containerId: string, itemId: string) => Promise<InventoryActionResult>;
    equipItem: (sourceContainerId: string, itemId: string) => Promise<InventoryActionResult>;
    unequipItem: (itemId: string) => Promise<InventoryActionResult>;
    dropItem: (sourceContainerId: string, itemId: string, quantity: number) => Promise<InventoryActionResult>;
    pickupGroundItem: (groundContainerId: string, preferredDestContainerId?: string | null) => Promise<InventoryActionResult>;
    toggleEquip: (containerId: string) => Promise<InventoryActionResult>;
    toggleFollow: (containerId: string) => Promise<InventoryActionResult>;
    openCraftBook?: () => void;
    openCraftAtStation?: (station: { containerId: string; containerType: string; name: string }) => void;
    onOpenChanged: (isOpen: boolean) => void;
}

function escapeHtml(text: string): string {
    return text
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}

function containerIcon(type: string): string {
    switch (type) {
        case "Hands": return "✋";
        case "Pockets": return "🧥";
        case "Backpack": return "🎒";
        case "Soulspace": return "✦";
        case "Equipment": return "🛡";
        case "WorldChest": return "🧰";
        case "Cart": return "🛒";
        case "PackAnimal": return "🐴";
        case "Workbench": return "🪚";
        case "Sawmill": return "⚙️";
        case "Forge": return "🔥";
        case "GroundItem": return "📍";
        default: return "📦";
    }
}

function isCraftStationType(type: string): boolean {
    return type === "Workbench" || type === "Sawmill" || type === "Forge";
}

function readChosenQuantity(card: HTMLElement, maxQuantity: number): number {
    const input = card.querySelector<HTMLInputElement>(".inv-qty-input");
    if (!input) {
        return Math.max(1, maxQuantity);
    }
    const parsed = Number.parseInt(input.value, 10);
    if (!Number.isFinite(parsed)) {
        return 1;
    }
    return Math.min(Math.max(1, maxQuantity), Math.max(1, parsed));
}

function containerRoleHint(c: InventoryContainerView): string {
    switch (c.containerType) {
        case "Hands":
            return "Carry big, heavy, or huge items (Max Bulk 30). Heavy loads (>25 kg) slow your walking speed.";
        case "Pockets":
            return "Quick-access storage for lots of Tiny & Small items (Max Bulk 2, 12 slots). Rejects medium/large gear.";
        case "Backpack":
            return "General everyday storage for Tiny, Small & Medium gear (Max Bulk 10). Can be set down or equipped.";
        case "Soulspace":
            return "Private spirit storage — invisible to others and impossible to steal. Locked at Foundation & sealed during Channel Burn.";
        case "Equipment":
            return "Gear worn on your Paper Doll. Equipped weapons & tools add their abilities to your 1–8 hotbar.";
        case "WorldChest":
            return "Stationary heavy storage chest in the world (Max Bulk 30). Must stand within 3.5 tiles to access.";
        case "Cart":
            return "Heavy mobile hauler (Max Bulk 30, 450 kg). Hitch to pull along open ground; waits outside stairs & buildings.";
        case "PackAnimal":
            return "Agile pack beast (Max Bulk 20, 180 kg). Hitch to follow you across hills; waits outside stairs & buildings.";
        case "Workbench":
            return "Carpentry craft station. Put matching materials here to discover hidden recipes; open Craft while nearby to assemble.";
        case "Sawmill":
            return "Wood processing station. Put Cut Wood here for plank recipes; open Craft while nearby to saw.";
        case "Forge":
            return "Metal craft station. Put scrap + timber here for forge recipes; open Craft while nearby to smith.";
        case "GroundItem":
            return "Placed in the 3D world — aura-bearing items radiate live Vital Aura here! Stand within 3.5 tiles to pick it back up.";
        default:
            return "Storage container.";
    }
}

export class InventoryWindow {
    private readonly el: InventoryWindowElements;
    private readonly cb: InventoryCallbacks;

    private isOpen = false;
    private snapshot: CharacterInventorySnapshot | null = null;
    private selectedContainerId: string | null = null;
    private busy = false;
    /** Sticky move/pickup destination for this client session (survives closing the inventory modal). */
    private lastMoveDestContainerId: string | null = null;
    private lastMoveDestContainerType: string | null = null;

    constructor(elements: InventoryWindowElements, callbacks: InventoryCallbacks) {
        this.el = elements;
        this.cb = callbacks;

        this.el.closeButton.addEventListener("click", () => this.close());
        this.el.refreshButton.addEventListener("click", () => {
            void this.refresh();
        });
        this.el.craftButton?.addEventListener("click", () => {
            this.cb.openCraftBook?.();
        });
        this.el.modal.addEventListener("click", (ev) => {
            if (ev.target === this.el.modal) {
                this.close();
            }
        });
    }

    public get opened(): boolean {
        return this.isOpen;
    }

    public async open(focusContainerId?: string): Promise<void> {
        if (focusContainerId) {
            this.selectedContainerId = focusContainerId;
        }
        this.isOpen = true;
        this.el.modal.classList.remove("hidden");
        this.cb.onOpenChanged(true);
        this.setFeedback("");
        await this.refresh();
    }

    public close(): void {
        if (!this.isOpen) {
            return;
        }
        this.isOpen = false;
        this.el.modal.classList.add("hidden");
        this.cb.onOpenChanged(false);
    }

    public toggle(): void {
        if (this.isOpen) {
            this.close();
        } else {
            void this.open();
        }
    }

    public async refresh(): Promise<void> {
        if (this.busy) {
            return;
        }
        try {
            const snap = await this.cb.fetchInventory();
            if (snap) {
                this.snapshot = snap;
                this.ensureValidSelection();
                this.render();
            }
        } catch (err) {
            this.setFeedback((err as Error).message, true);
        }
    }

    private ensureValidSelection(): void {
        if (!this.snapshot || this.snapshot.containers.length === 0) {
            this.selectedContainerId = null;
            return;
        }
        if (this.selectedContainerId &&
            this.snapshot.containers.some((c) => c.containerId === this.selectedContainerId)) {
            return;
        }
        this.selectedContainerId = this.snapshot.containers[0].containerId;
    }

    private setFeedback(message: string, isError = false): void {
        this.el.feedback.textContent = message;
        this.el.feedback.className = isError ? "feedback feedback-error" : "feedback";
    }

    private render(): void {
        if (!this.snapshot) {
            this.el.containerTabs.innerHTML = "";
            this.el.containerMetaCard.innerHTML = "";
            this.el.itemList.innerHTML = `<p class="guide-hint">Loading inventory...</p>`;
            return;
        }

        // Encumbrance warning when hauling heavy loads in Hands
        if (this.snapshot.handsEncumbranceMultiplier < 0.99) {
            const pct = Math.round(this.snapshot.handsEncumbranceMultiplier * 100);
            this.el.encumbranceBanner.textContent =
                `Heavy Carry in Hands — Move Speed ${pct}%. Load bulky items into a Cart, Pack Animal, or Chest to move freely!`;
            this.el.encumbranceBanner.classList.remove("hidden");
        } else {
            this.el.encumbranceBanner.classList.add("hidden");
        }

        this.renderContainerTabs();

        const selected = this.snapshot.containers.find((c) => c.containerId === this.selectedContainerId)
            ?? this.snapshot.containers[0];
        if (!selected) {
            return;
        }

        this.renderContainerMeta(selected);
        this.renderItems(selected);
    }

    private renderContainerTabs(): void {
        if (!this.snapshot) {
            return;
        }
        this.el.containerTabs.innerHTML = "";

        for (const c of this.snapshot.containers) {
            const btn = document.createElement("button");
            btn.type = "button";
            const isSelected = c.containerId === this.selectedContainerId;
            const classes = ["inv-tab-btn"];
            if (isSelected) classes.push("active");
            if (!c.isAvailable) classes.push("unavailable");
            if (c.isPrivate) classes.push("private-soul");
            if (c.isWorldContainer) classes.push("world-container");
            btn.className = classes.join(" ");

            let statusTag = "";
            if (!c.isAvailable) {
                statusTag = c.containerType === "Soulspace"
                    ? "Locked"
                    : c.containerType === "Backpack"
                        ? "Set Down"
                        : c.distance != null
                            ? `${c.distance.toFixed(1)}m`
                            : "Unavailable";
            } else if (c.isPrivate) {
                statusTag = "Private";
            } else if (c.isFollowing) {
                statusTag = "Following";
            } else if (c.containerType === "GroundItem") {
                statusTag = "Placed";
            } else if (c.isWorldContainer) {
                statusTag = "Nearby";
            }

            btn.innerHTML = `
                <span class="inv-tab-head">
                    <span>${containerIcon(c.containerType)} ${escapeHtml(c.name)}</span>
                    ${statusTag ? `<span class="inv-tab-pill">${escapeHtml(statusTag)}</span>` : ""}
                </span>
                <span class="inv-tab-sub">${c.usedSlots}/${c.maxSlots} slots &bull; ${c.currentWeight.toFixed(1)}/${c.maxWeight} kg</span>
            `;

            btn.addEventListener("click", () => {
                this.selectedContainerId = c.containerId;
                this.setFeedback("");
                this.render();
                const activeBtn = this.el.containerTabs.querySelector<HTMLElement>(".inv-tab-btn.active");
                activeBtn?.scrollIntoView({ behavior: "smooth", inline: "nearest", block: "nearest" });
            });
            this.el.containerTabs.appendChild(btn);
        }
    }

    private renderContainerMeta(c: InventoryContainerView): void {
        const privacyBadge = c.isPrivate
            ? `<span class="badge badge-admin">Private &bull; Unstealable &bull; Hidden from Others</span>`
            : c.isStealable
                ? `<span class="badge badge-muted">Visible / Lootable</span>`
                : `<span class="badge badge-ok">Protected</span>`;

        const availBadge = c.isAvailable
            ? `<span class="badge badge-ok">Available</span>`
            : `<span class="badge badge-err">${escapeHtml(c.unavailableReason ?? "Unavailable")}</span>`;

        const distBadge = c.distance != null
            ? `<span class="badge badge-muted">Dist: ${c.distance.toFixed(1)}m</span>`
            : "";

        let actionHtml = "";
        if (c.containerType === "Backpack") {
            actionHtml = `<button type="button" id="inv-toggle-equip-btn" class="btn-secondary btn-compact">${c.isEquipped ? "Set Down Backpack" : "Equip Backpack"}</button>`;
        } else if (c.containerType === "Cart" || c.containerType === "PackAnimal") {
            const disabled = !c.isFollowing && !c.isAvailable ? "disabled" : "";
            const followLabel = c.containerType === "Cart"
                ? (c.isFollowing ? "Stop Pulling (Park)" : "Pull Cart (Follow Me)")
                : (c.isFollowing ? "Stop Following (Park)" : "Hitch (Follow Me)");
            actionHtml = `<button type="button" id="inv-toggle-follow-btn" class="${c.isFollowing ? "btn-primary" : "btn-secondary"} btn-compact" ${disabled}>${followLabel}</button>`;
        } else if (isCraftStationType(c.containerType)) {
            const disabled = !c.isAvailable ? "disabled" : "";
            actionHtml = `<button type="button" id="inv-open-craft-btn" class="btn-primary btn-compact" ${disabled} title="${c.isAvailable ? "Craft using this station" : "Move within reach to craft here"}">Craft here</button>`;
        }

        const weightPct = Math.min(100, (c.currentWeight / Math.max(1, c.maxWeight)) * 100);

        this.el.containerMetaCard.innerHTML = `
            <div class="inv-meta-top">
                <div class="inv-meta-title">
                    <strong>${containerIcon(c.containerType)} ${escapeHtml(c.name)}</strong>
                    ${availBadge}
                    ${privacyBadge}
                    ${distBadge}
                </div>
                <div class="inv-meta-actions">${actionHtml}</div>
            </div>
            <p class="inv-meta-desc">${escapeHtml(containerRoleHint(c))}</p>
            <div class="inv-meta-bars">
                <span>Slots: <strong>${c.usedSlots}/${c.maxSlots}</strong></span>
                <span>Weight: <strong>${c.currentWeight.toFixed(1)} / ${c.maxWeight} kg</strong></span>
                <span>Max Item Bulk: <strong>${c.maxItemBulk}</strong></span>
            </div>
            <div class="bar-track" style="margin-top:0.35rem;">
                <div class="bar-fill ${weightPct > 85 ? "bar-fill-heat" : "bar-fill-madra"}" style="width:${weightPct.toFixed(1)}%;"></div>
            </div>
        `;

        const equipBtn = this.el.containerMetaCard.querySelector<HTMLButtonElement>("#inv-toggle-equip-btn");
        equipBtn?.addEventListener("click", () => {
            void this.runAction(() => this.cb.toggleEquip(c.containerId));
        });

        const followBtn = this.el.containerMetaCard.querySelector<HTMLButtonElement>("#inv-toggle-follow-btn");
        followBtn?.addEventListener("click", () => {
            void this.runAction(() => this.cb.toggleFollow(c.containerId));
        });

        const craftBtn = this.el.containerMetaCard.querySelector<HTMLButtonElement>("#inv-open-craft-btn");
        craftBtn?.addEventListener("click", () => {
            this.cb.openCraftAtStation?.({
                containerId: c.containerId,
                containerType: c.containerType,
                name: c.name
            });
        });
    }

    private renderItems(container: InventoryContainerView): void {
        this.el.itemList.innerHTML = "";

        if (!container.isAvailable) {
            this.el.itemList.innerHTML = `
                <div class="inv-locked-state">
                    <strong>${escapeHtml(container.name)} is currently unavailable</strong>
                    <p>${escapeHtml(container.unavailableReason ?? "Cannot access this storage right now.")}</p>
                </div>
            `;
            return;
        }

        if (container.items.length === 0) {
            this.el.itemList.innerHTML = `<p class="guide-hint">Empty — transfer items here from another storage area.</p>`;
            return;
        }

        const isGround = container.containerType === "GroundItem";
        const isEquipment = container.containerType === "Equipment";
        const otherContainers = (this.snapshot?.containers ?? []).filter(
            (other) => other.containerId !== container.containerId &&
                other.containerType !== "GroundItem" &&
                other.containerType !== "Equipment"
        );

        for (const item of container.items) {
            const card = document.createElement("div");
            card.className = "inv-item-card";

            const isConsumable = item.healHealth > 0 || item.restoreMadra > 0;
            const isSeed = item.category === "Seed";
            const isRepairMaterial = item.itemDefinitionId === "cut-wood" || item.itemDefinitionId === "rough-stone";
            const itemActions = item.actions ?? [];
            const isPlaceableProp =
                item.bulk >= 11 || item.category === "Relic" || item.category === "Station";
            const auraBadge = item.emittedAuraAspect
                ? `<span class="badge badge-admin">${escapeHtml(item.emittedAuraAspect)} Aura</span>`
                : "";
            const actionBadges = itemActions
                .map((action) => `<span class="badge badge-ok">${escapeHtml(action.label)}</span>`)
                .join("");

            const destOptions = otherContainers
                .map((dest) => {
                    const fitsBulk = item.bulk <= dest.maxItemBulk;
                    const note = !dest.isAvailable
                        ? ` (${dest.unavailableReason ?? "Unavailable"})`
                        : !fitsBulk
                            ? ` (Too bulky: max ${dest.maxItemBulk})`
                            : "";
                    return `<option value="${dest.containerId}">${escapeHtml(dest.name)}${escapeHtml(note)}</option>`;
                })
                .join("");

            const dropVerb = isPlaceableProp ? "Place" : "Drop";
            const quantityFieldHtml = !isGround && item.quantity > 1
                ? `<label class="inv-qty-field">
                        <span>Qty</span>
                        <input
                            class="inv-qty-input"
                            type="number"
                            min="1"
                            max="${item.quantity}"
                            step="1"
                            value="1"
                            inputmode="numeric"
                            autocomplete="off"
                            aria-label="Quantity of ${escapeHtml(item.name)}"
                        />
                   </label>`
                : "";
            const equipButtonHtml = !item.equipSlot
                ? ""
                : isEquipment
                    ? `<button type="button" class="btn-primary btn-compact" data-action="unequip">Unequip</button>`
                    : `<button type="button" class="btn-primary btn-compact" data-action="equip" title="Equip to ${escapeHtml(item.equipSlot)} slot${itemActions.length > 0 ? " — abilities appear on the 1–8 hotbar" : ""}">Equip</button>`;
            const actionButtonsHtml = isGround
                ? `<button type="button" class="btn-primary btn-compact" data-action="pickup">Pick Up</button>`
                : isEquipment
                    ? `${equipButtonHtml}
                       <button type="button" class="btn-danger-outline btn-compact" data-action="drop-all">${dropVerb}</button>`
                    : `${isConsumable || isRepairMaterial || isSeed ? `<button type="button" class="btn-primary btn-compact" data-action="use" title="${isRepairMaterial ? "Equip an Iron Hammer, then spend this to mend a nearby damaged structure (~2s)" : isSeed ? "Plant this seed in the ground ahead of you" : "Use"}">${isRepairMaterial ? "Repair" : isSeed ? "Plant" : "Use"}</button>` : ""}
                   ${equipButtonHtml}
                   ${item.quantity > 1
                        ? `<button type="button" class="btn-secondary btn-compact" data-action="move-qty" title="Move the chosen quantity">Move</button>
                           <button type="button" class="btn-secondary btn-compact" data-action="move-all">Move All</button>
                           <button type="button" class="btn-danger-outline btn-compact" data-action="drop-qty" title="${dropVerb} the chosen quantity">${dropVerb}</button>
                           <button type="button" class="btn-danger-outline btn-compact" data-action="drop-all">${dropVerb} All</button>`
                        : `<button type="button" class="btn-secondary btn-compact" data-action="move-all">Move</button>
                           <button type="button" class="btn-danger-outline btn-compact" data-action="drop-all">${dropVerb}</button>`}`;

            card.innerHTML = `
                <div class="inv-item-main">
                    <div class="inv-item-glyph" style="border-color:${escapeHtml(item.colorHex)}; color:${escapeHtml(item.colorHex)};">
                        ${escapeHtml(item.iconGlyph)}
                    </div>
                    <div class="inv-item-info">
                        <div class="inv-item-title">
                            <strong>${escapeHtml(item.name)}</strong>
                            ${item.quantity > 1 ? `<span class="badge badge-ok">&times;${item.quantity}</span>` : ""}
                            <span class="badge badge-muted">${escapeHtml(item.sizeCategory)} &bull; Bulk ${item.bulk}</span>
                            ${auraBadge}
                            ${actionBadges}
                        </div>
                        <span class="inv-item-desc">${escapeHtml(item.description)}</span>
                        <span class="inv-item-stats">${item.totalWeight.toFixed(2)} kg total (${item.unitWeight.toFixed(2)} kg ea) &bull; ${escapeHtml(item.category)}</span>
                    </div>
                </div>
                <div class="inv-item-controls">
                    ${isEquipment ? "" : `<select class="compact-select inv-dest-select" aria-label="Destination storage">
                        ${destOptions}
                    </select>`}
                    ${quantityFieldHtml}
                    ${actionButtonsHtml}
                </div>
            `;

            const destSelect = card.querySelector<HTMLSelectElement>(".inv-dest-select");
            if (destSelect) {
                const preferred = this.resolvePreferredDestination(otherContainers, item.bulk);
                if (preferred) {
                    destSelect.value = preferred.containerId;
                }
            }

            card.querySelector<HTMLButtonElement>('[data-action="use"]')?.addEventListener("click", () => {
                void this.runAction(() => this.cb.useItem(container.containerId, item.itemId));
            });

            card.querySelector<HTMLButtonElement>('[data-action="equip"]')?.addEventListener("click", () => {
                void this.runAction(() => this.cb.equipItem(container.containerId, item.itemId));
            });

            card.querySelector<HTMLButtonElement>('[data-action="unequip"]')?.addEventListener("click", () => {
                void this.runAction(() => this.cb.unequipItem(item.itemId));
            });

            card.querySelector<HTMLButtonElement>('[data-action="pickup"]')?.addEventListener("click", () => {
                const destId = destSelect?.value || null;
                void this.runAction(async () => {
                    const res = await this.cb.pickupGroundItem(container.containerId, destId);
                    if (res.success && destId) {
                        this.rememberMoveDestination(destId);
                    }
                    return res;
                });
            });

            const qtyInput = card.querySelector<HTMLInputElement>(".inv-qty-input");
            qtyInput?.addEventListener("change", () => {
                qtyInput.value = String(readChosenQuantity(card, item.quantity));
            });
            qtyInput?.addEventListener("keydown", (event) => {
                event.stopPropagation();
            });

            card.querySelector<HTMLButtonElement>('[data-action="move-qty"]')?.addEventListener("click", () => {
                if (!destSelect?.value) return;
                const quantity = readChosenQuantity(card, item.quantity);
                const destId = destSelect.value;
                void this.runAction(async () => {
                    const res = await this.cb.transferItem(
                        container.containerId,
                        item.itemId,
                        destId,
                        quantity
                    );
                    if (res.success) {
                        this.rememberMoveDestination(destId);
                    }
                    return res;
                });
            });

            card.querySelector<HTMLButtonElement>('[data-action="move-all"]')?.addEventListener("click", () => {
                if (!destSelect?.value) return;
                const destId = destSelect.value;
                void this.runAction(async () => {
                    const res = await this.cb.transferItem(
                        container.containerId,
                        item.itemId,
                        destId,
                        item.quantity
                    );
                    if (res.success) {
                        this.rememberMoveDestination(destId);
                    }
                    return res;
                });
            });

            card.querySelector<HTMLButtonElement>('[data-action="drop-qty"]')?.addEventListener("click", () => {
                const quantity = readChosenQuantity(card, item.quantity);
                void this.runAction(() => this.cb.dropItem(container.containerId, item.itemId, quantity));
            });

            card.querySelector<HTMLButtonElement>('[data-action="drop-all"]')?.addEventListener("click", () => {
                void this.runAction(() => this.cb.dropItem(container.containerId, item.itemId, item.quantity));
            });

            this.el.itemList.appendChild(card);
        }
    }

    private async runAction(action: () => Promise<InventoryActionResult>): Promise<void> {
        if (this.busy) {
            return;
        }
        this.busy = true;
        try {
            const res = await action();
            if (res.inventory) {
                this.snapshot = res.inventory;
                this.ensureValidSelection();
            }
            this.setFeedback(res.message, !res.success);
            this.render();
        } catch (err) {
            this.setFeedback((err as Error).message, true);
        } finally {
            this.busy = false;
        }
    }

    private rememberMoveDestination(destContainerId: string): void {
        this.lastMoveDestContainerId = destContainerId;
        const match = (this.snapshot?.containers ?? []).find((c) => c.containerId === destContainerId);
        this.lastMoveDestContainerType = match?.containerType ?? this.lastMoveDestContainerType;
    }

    /**
     * Prefer the last destination the player successfully moved into this session,
     * then same container type (e.g. Cart), then the first available that fits bulk.
     */
    private resolvePreferredDestination(
        candidates: InventoryContainerView[],
        itemBulk: number
    ): InventoryContainerView | undefined {
        const fits = (d: InventoryContainerView) =>
            d.isAvailable && itemBulk <= d.maxItemBulk;

        if (this.lastMoveDestContainerId) {
            const byId = candidates.find(
                (d) => d.containerId === this.lastMoveDestContainerId && fits(d)
            );
            if (byId) {
                return byId;
            }
        }

        if (this.lastMoveDestContainerType) {
            const byType = candidates.find(
                (d) =>
                    d.containerType === this.lastMoveDestContainerType &&
                    fits(d)
            );
            if (byType) {
                return byType;
            }
        }

        return candidates.find(fits);
    }
}
