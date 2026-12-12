import { CraftBookSnapshot, CraftRecipeSnapshot, InventoryActionResult } from "./models.js";

export interface CraftWindowElements {
    modal: HTMLElement;
    closeButton: HTMLButtonElement;
    refreshButton: HTMLButtonElement;
    listRoot: HTMLElement;
    feedback: HTMLParagraphElement;
}

export interface CraftCallbacks {
    fetchCraftBook: () => Promise<CraftBookSnapshot | null>;
    craftRecipe: (recipeId: string) => Promise<InventoryActionResult>;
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

function formatStacks(recipe: CraftRecipeSnapshot, side: "inputs" | "outputs"): string {
    const lines = side === "inputs" ? recipe.inputs : recipe.outputs;
    return lines.map((line) => `${line.quantity}× ${escapeHtml(line.displayName)}`).join(", ");
}

export class CraftWindow {
    private readonly elements: CraftWindowElements;
    private readonly callbacks: CraftCallbacks;
    private open = false;
    private book: CraftBookSnapshot | null = null;
    private busy = false;

    constructor(elements: CraftWindowElements, callbacks: CraftCallbacks) {
        this.elements = elements;
        this.callbacks = callbacks;

        this.elements.closeButton.addEventListener("click", () => this.close());
        this.elements.refreshButton.addEventListener("click", () => {
            void this.reload();
        });
        this.elements.modal.addEventListener("click", (event) => {
            if (event.target === this.elements.modal) {
                this.close();
            }
        });
        this.elements.listRoot.addEventListener("click", (event) => {
            const target = event.target as HTMLElement | null;
            const btn = target?.closest<HTMLButtonElement>("button.craft-attempt-btn");
            if (!btn || btn.disabled || this.busy) {
                return;
            }
            const recipeId = btn.dataset.recipeId;
            if (!recipeId) {
                return;
            }
            void this.attemptCraft(recipeId);
        });
    }

    get opened(): boolean {
        return this.open;
    }

    async openWindow(): Promise<void> {
        if (this.open) {
            return;
        }
        this.open = true;
        this.elements.modal.classList.remove("hidden");
        this.callbacks.onOpenChanged(true);
        await this.reload();
    }

    close(): void {
        if (!this.open) {
            return;
        }
        this.open = false;
        this.elements.modal.classList.add("hidden");
        this.callbacks.onOpenChanged(false);
    }

    toggle(): void {
        if (this.open) {
            this.close();
        } else {
            void this.openWindow();
        }
    }

    async reload(): Promise<void> {
        this.elements.feedback.textContent = "Loading craft book…";
        try {
            this.book = await this.callbacks.fetchCraftBook();
            if (!this.book) {
                this.elements.feedback.textContent = "Enter the world to view recipes.";
                this.elements.listRoot.innerHTML = "";
                return;
            }
            this.elements.feedback.textContent =
                this.book.recipes.length === 0
                    ? "No craftable recipes right now — gather materials or approach a station."
                    : "";
            this.render();
        } catch (error) {
            this.elements.feedback.textContent = (error as Error).message || "Failed to load craft book.";
        }
    }

    private async attemptCraft(recipeId: string): Promise<void> {
        this.busy = true;
        try {
            const result = await this.callbacks.craftRecipe(recipeId);
            this.elements.feedback.textContent = result.message;
            await this.reload();
        } catch (error) {
            this.elements.feedback.textContent = (error as Error).message || "Craft failed.";
        } finally {
            this.busy = false;
        }
    }

    private render(): void {
        const book = this.book;
        if (!book) {
            this.elements.listRoot.innerHTML = "";
            return;
        }

        if (book.recipes.length === 0) {
            this.elements.listRoot.innerHTML =
                `<p class="guide-hint">Nothing you can make with current materials. Raise skills, gather items, or discover hidden recipes.</p>`;
            return;
        }

        this.elements.listRoot.innerHTML = book.recipes
            .map((recipe) => {
                const kindLabel = recipe.kind === "process" ? "Process" : "Combine";
                const stationKind = recipe.requiredStationKind && recipe.requiredStationKind !== "none"
                    ? recipe.requiredStationKind
                    : null;
                const stationChip = stationKind
                    ? `<span class="craft-chip">${recipe.stationInReach ? "At" : "Need"} ${escapeHtml(stationKind)}</span>`
                    : `<span class="craft-chip">Anywhere</span>`;
                const handChip = recipe.allowsHandCraft
                    ? `<span class="craft-chip">Hand craft OK</span>`
                    : "";
                const skill = recipe.primarySkillId
                    ? `<span class="craft-chip">${escapeHtml(recipe.primarySkillId)}</span>`
                    : "";
                const blocked = recipe.blockedReason
                    ? `<p class="craft-blocked">${escapeHtml(recipe.blockedReason)}</p>`
                    : "";
                const disabled = recipe.canAttempt && book.craftExecutionEnabled ? "" : "disabled";
                return `
                <article class="craft-card" data-recipe-id="${escapeHtml(recipe.recipeId)}">
                    <div class="craft-card-head">
                        <h3 class="craft-name">${escapeHtml(recipe.name)}</h3>
                        <span class="craft-kind">${kindLabel}</span>
                    </div>
                    <p class="craft-desc">${escapeHtml(recipe.description)}</p>
                    <p class="craft-io"><strong>In</strong> ${formatStacks(recipe, "inputs")}</p>
                    <p class="craft-io"><strong>Out</strong> ${formatStacks(recipe, "outputs")}</p>
                    <div class="craft-chips">${stationChip}${handChip}${skill}<span class="craft-chip">${recipe.defaultCastSeconds.toFixed(1)}s</span></div>
                    ${blocked}
                    <button type="button" class="btn-primary craft-attempt-btn" data-recipe-id="${escapeHtml(recipe.recipeId)}" ${disabled}>Craft</button>
                </article>`;
            })
            .join("");
    }
}
