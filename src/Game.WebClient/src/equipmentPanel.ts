import {
    CharacterInventorySnapshot,
    InventoryActionResult,
    InventoryContainerView,
    InventoryItemView
} from "./models.js";

export interface EquipmentPanelElements {
    /** Paper Doll slot buttons, each carrying a `data-equip-slot` attribute (Head, Amulet, Weapon, Robe, Ring, Boots). */
    slotButtons: HTMLButtonElement[];
    picker: HTMLElement;
}

export interface EquipmentPanelCallbacks {
    fetchInventory: () => Promise<CharacterInventorySnapshot | null>;
    equipItem: (sourceContainerId: string, itemId: string) => Promise<InventoryActionResult>;
    unequipItem: (itemId: string) => Promise<InventoryActionResult>;
}

interface EquipCandidate {
    container: InventoryContainerView;
    item: InventoryItemView;
}

function escapeHtml(text: string): string {
    return text
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#39;");
}

/**
 * Paper Doll equipment slots: shows what is equipped in each slot and lets the player equip
 * gear from their storage or unequip it. Equipped weapon/tool abilities appear on the 1–8 hotbar.
 */
export class EquipmentPanel {
    private readonly els: EquipmentPanelElements;
    private readonly cb: EquipmentPanelCallbacks;
    private snapshot: CharacterInventorySnapshot | null = null;
    private openSlot: string | null = null;
    private feedback: { message: string; isError: boolean } | null = null;
    private busy = false;

    constructor(els: EquipmentPanelElements, cb: EquipmentPanelCallbacks) {
        this.els = els;
        this.cb = cb;

        for (const button of els.slotButtons) {
            button.addEventListener("click", () => {
                const slot = button.dataset.equipSlot;
                if (!slot) {
                    return;
                }
                this.openSlot = this.openSlot === slot ? null : slot;
                this.feedback = null;
                this.render();
            });
        }
    }

    public async refresh(): Promise<void> {
        const snap = await this.cb.fetchInventory();
        if (snap) {
            this.snapshot = snap;
        }
        this.render();
    }

    public closePicker(): void {
        this.openSlot = null;
        this.feedback = null;
        this.render();
    }

    private get equipmentContainer(): InventoryContainerView | undefined {
        return this.snapshot?.containers.find((c) => c.containerType === "Equipment");
    }

    private equippedIn(slot: string): InventoryItemView | undefined {
        return this.equipmentContainer?.items.find((i) => i.equipSlot === slot);
    }

    private candidatesFor(slot: string): EquipCandidate[] {
        const results: EquipCandidate[] = [];
        for (const container of this.snapshot?.containers ?? []) {
            if (container.containerType === "Equipment" ||
                container.containerType === "GroundItem" ||
                !container.isAvailable) {
                continue;
            }
            for (const item of container.items) {
                if (item.equipSlot === slot) {
                    results.push({ container, item });
                }
            }
        }
        return results;
    }

    private render(): void {
        for (const button of this.els.slotButtons) {
            const slot = button.dataset.equipSlot ?? "";
            const equipped = this.equippedIn(slot);
            const itemLabel = button.querySelector<HTMLElement>(".equip-item");
            button.classList.toggle("filled", !!equipped);
            button.classList.toggle("selected", this.openSlot === slot);
            button.setAttribute("aria-expanded", String(this.openSlot === slot));
            if (itemLabel) {
                itemLabel.textContent = equipped ? `${equipped.iconGlyph} ${equipped.name}` : "Empty";
            }
            button.title = equipped
                ? `${slot}: ${equipped.name} — tap to swap or unequip`
                : `${slot} slot — tap to equip`;
        }

        this.renderPicker();
    }

    private renderPicker(): void {
        const picker = this.els.picker;
        const slot = this.openSlot;
        if (!slot) {
            picker.classList.add("hidden");
            picker.innerHTML = "";
            return;
        }

        picker.classList.remove("hidden");
        const equipped = this.equippedIn(slot);
        const candidates = this.candidatesFor(slot);

        const abilityList = (item: InventoryItemView): string =>
            item.actions.length > 0
                ? `<span class="equip-pick-abilities">${item.actions.map((a) => escapeHtml(a.label)).join(" • ")}</span>`
                : "";

        const equippedHtml = equipped
            ? `<div class="equip-pick-row equipped">
                    <span class="equip-pick-glyph" style="color:${escapeHtml(equipped.colorHex)}">${escapeHtml(equipped.iconGlyph)}</span>
                    <div class="equip-pick-info">
                        <strong>${escapeHtml(equipped.name)}</strong>
                        ${abilityList(equipped)}
                    </div>
                    <button type="button" class="btn-danger-outline btn-compact" data-unequip="${escapeHtml(equipped.itemId)}">Unequip</button>
               </div>`
            : `<p class="guide-hint">Nothing equipped.</p>`;

        const candidatesHtml = candidates.length > 0
            ? candidates
                .map(({ container, item }) => `
                    <div class="equip-pick-row">
                        <span class="equip-pick-glyph" style="color:${escapeHtml(item.colorHex)}">${escapeHtml(item.iconGlyph)}</span>
                        <div class="equip-pick-info">
                            <strong>${escapeHtml(item.name)}</strong>
                            <span class="equip-pick-source">${escapeHtml(container.name)}</span>
                            ${abilityList(item)}
                        </div>
                        <button type="button" class="btn-primary btn-compact" data-equip-container="${escapeHtml(container.containerId)}" data-equip-item="${escapeHtml(item.itemId)}">${equipped ? "Swap" : "Equip"}</button>
                    </div>`)
                .join("")
            : `<p class="guide-hint">No ${escapeHtml(slot)} items in your available storage.</p>`;

        const feedbackHtml = this.feedback
            ? `<p class="equip-feedback${this.feedback.isError ? " error" : ""}">${escapeHtml(this.feedback.message)}</p>`
            : "";

        picker.innerHTML = `
            <div class="equip-picker-header">
                <strong>${escapeHtml(slot)} Slot</strong>
                <button type="button" class="btn-secondary btn-compact" data-equip-close>Close</button>
            </div>
            ${equippedHtml}
            <div class="equip-picker-subhead">Available gear</div>
            <div class="equip-pick-list">${candidatesHtml}</div>
            ${feedbackHtml}
        `;

        picker.querySelector<HTMLButtonElement>("[data-equip-close]")?.addEventListener("click", () => this.closePicker());

        picker.querySelector<HTMLButtonElement>("[data-unequip]")?.addEventListener("click", (event) => {
            const itemId = (event.currentTarget as HTMLButtonElement).dataset.unequip;
            if (itemId) {
                void this.runAction(() => this.cb.unequipItem(itemId));
            }
        });

        picker.querySelectorAll<HTMLButtonElement>("[data-equip-item]").forEach((button) => {
            button.addEventListener("click", () => {
                const containerId = button.dataset.equipContainer;
                const itemId = button.dataset.equipItem;
                if (containerId && itemId) {
                    void this.runAction(() => this.cb.equipItem(containerId, itemId));
                }
            });
        });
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
            }
            this.feedback = { message: res.message, isError: !res.success };
        } catch (err) {
            this.feedback = { message: (err as Error).message, isError: true };
        } finally {
            this.busy = false;
            this.render();
        }
    }
}
