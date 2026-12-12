import { CraftBookSnapshot, CraftRecipeSnapshot, InventoryActionResult } from "./models.js";

export interface CraftWindowElements {
    modal: HTMLElement;
    title: HTMLElement;
    subtitle: HTMLElement;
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

export interface CraftStationContext {
    /** Catalog station kind: workbench / sawmill / forge */
    stationKind: string;
    stationName: string;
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

function stationKindFromContainerType(containerType: string): string {
    const t = containerType.trim().toLowerCase();
    if (t === "workbench") {
        return "workbench";
    }
    if (t === "sawmill") {
        return "sawmill";
    }
    if (t === "forge") {
        return "forge";
    }
    return t;
}

function prettyStationKind(kind: string): string {
    const k = kind.trim().toLowerCase();
    if (k === "workbench") {
        return "Workbench";
    }
    if (k === "sawmill") {
        return "Sawmill";
    }
    if (k === "forge") {
        return "Forge";
    }
    return kind;
}

export class CraftWindow {
    private readonly elements: CraftWindowElements;
    private readonly callbacks: CraftCallbacks;
    private open = false;
    private book: CraftBookSnapshot | null = null;
    private busy = false;
    private stationContext: CraftStationContext | null = null;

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
            await this.reload();
            return;
        }
        this.open = true;
        this.elements.modal.classList.remove("hidden");
        this.callbacks.onOpenChanged(true);
        this.applyHeader();
        await this.reload();
    }

    /** Open craft book focused on a selected Workbench / Sawmill / Forge. */
    async openAtStation(containerType: string, stationName: string): Promise<void> {
        this.stationContext = {
            stationKind: stationKindFromContainerType(containerType),
            stationName: stationName.trim() || prettyStationKind(containerType)
        };
        await this.openWindow();
    }

    close(): void {
        if (!this.open) {
            return;
        }
        this.open = false;
        this.stationContext = null;
        this.elements.modal.classList.add("hidden");
        this.applyHeader();
        this.callbacks.onOpenChanged(false);
    }

    toggle(): void {
        if (this.open) {
            this.close();
        } else {
            this.stationContext = null;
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
            const ctx = this.stationContext;
            const adminView = this.book.isAdminView === true;
            if (ctx) {
                this.elements.feedback.textContent =
                    this.book.recipes.length === 0
                        ? `At ${ctx.stationName} — no craftable recipes right now.`
                        : adminView
                          ? `Admin craft view at ${ctx.stationName}. Locked / missing-resource recipes are listed but still blocked.`
                          : `Crafting at ${ctx.stationName}. Matching ${prettyStationKind(ctx.stationKind)} recipes shown first.`;
            } else if (adminView) {
                this.elements.feedback.textContent =
                    this.book.recipes.length === 0
                        ? "No recipes in the craft catalog."
                        : "Admin craft view — undiscovered and incomplete recipes are visible but still blocked.";
            } else {
                this.elements.feedback.textContent =
                    this.book.recipes.length === 0
                        ? "No craftable recipes right now — gather materials or approach a station."
                        : "";
            }
            this.render();
        } catch (error) {
            this.elements.feedback.textContent = (error as Error).message || "Failed to load craft book.";
        }
    }

    private applyHeader(): void {
        const ctx = this.stationContext;
        if (ctx) {
            this.elements.title.textContent = `Craft · ${prettyStationKind(ctx.stationKind)}`;
            this.elements.subtitle.textContent = ctx.stationName;
        } else {
            this.elements.title.textContent = "Craft";
            this.elements.subtitle.textContent = "Mundane combine & process";
        }
    }

    private async attemptCraft(recipeId: string): Promise<void> {
        this.busy = true;
        try {
            const result = await this.callbacks.craftRecipe(recipeId);
            this.elements.feedback.textContent = result.message;
            // Cast started — close the book so the shared labor action bar is visible in-world.
            if (result.success && /\.\.\.|…/.test(result.message)) {
                this.close();
                return;
            }
            await this.reload();
        } catch (error) {
            this.elements.feedback.textContent = (error as Error).message || "Craft failed.";
        } finally {
            this.busy = false;
        }
    }

    private orderedRecipes(book: CraftBookSnapshot): CraftRecipeSnapshot[] {
        const prefer = this.stationContext?.stationKind?.toLowerCase() ?? null;
        if (!prefer) {
            return [...book.recipes];
        }
        return [...book.recipes].sort((a, b) => {
            const aMatch = (a.requiredStationKind || "").toLowerCase() === prefer ? 0 : 1;
            const bMatch = (b.requiredStationKind || "").toLowerCase() === prefer ? 0 : 1;
            if (aMatch !== bMatch) {
                return aMatch - bMatch;
            }
            return 0;
        });
    }

    private render(): void {
        const book = this.book;
        if (!book) {
            this.elements.listRoot.innerHTML = "";
            return;
        }

        const recipes = this.orderedRecipes(book);
        if (recipes.length === 0) {
            this.elements.listRoot.innerHTML =
                `<p class="guide-hint">Nothing you can make with current materials. Raise skills, gather items, or discover hidden recipes.</p>`;
            return;
        }

        const prefer = this.stationContext?.stationKind?.toLowerCase() ?? null;
        this.elements.listRoot.innerHTML = recipes
            .map((recipe) => {
                const kindLabel = recipe.kind === "process" ? "Process" : "Combine";
                const stationKind = recipe.requiredStationKind && recipe.requiredStationKind !== "none"
                    ? recipe.requiredStationKind
                    : null;
                const matchesStation = !!prefer && (stationKind || "").toLowerCase() === prefer;
                const isDiscovered = recipe.isDiscovered !== false;
                const hasMaterials = recipe.hasMaterials !== false;
                const meetsSkill = recipe.meetsSkillGate !== false;
                const isDim = !isDiscovered || !hasMaterials || !meetsSkill;
                const stationChip = stationKind
                    ? `<span class="craft-chip">${recipe.stationInReach ? "At" : "Need"} ${escapeHtml(stationKind)}</span>`
                    : `<span class="craft-chip">Anywhere</span>`;
                const handChip = recipe.allowsHandCraft
                    ? `<span class="craft-chip">Hand craft OK</span>`
                    : "";
                const skill = recipe.primarySkillId
                    ? `<span class="craft-chip">${escapeHtml(recipe.primarySkillId)}</span>`
                    : "";
                const focusChip = matchesStation
                    ? `<span class="craft-chip craft-chip-focus">This station</span>`
                    : "";
                const lockChip = !isDiscovered
                    ? `<span class="craft-chip craft-chip-locked">Undiscovered</span>`
                    : "";
                const matsChip = isDiscovered && !hasMaterials
                    ? `<span class="craft-chip craft-chip-missing">Missing mats</span>`
                    : "";
                const skillChip = isDiscovered && hasMaterials && !meetsSkill
                    ? `<span class="craft-chip craft-chip-locked">Skill gate</span>`
                    : "";
                const blocked = recipe.blockedReason
                    ? `<p class="craft-blocked">${escapeHtml(recipe.blockedReason)}</p>`
                    : "";
                const disabled = recipe.canAttempt && book.craftExecutionEnabled ? "" : "disabled";
                const cardClasses = ["craft-card"];
                if (matchesStation) {
                    cardClasses.push("craft-card-focus");
                }
                if (isDim) {
                    cardClasses.push("craft-card-dim");
                }
                return `
                <article class="${cardClasses.join(" ")}" data-recipe-id="${escapeHtml(recipe.recipeId)}">
                    <div class="craft-card-head">
                        <h3 class="craft-name">${escapeHtml(recipe.name)}</h3>
                        <span class="craft-kind">${kindLabel}</span>
                    </div>
                    <p class="craft-desc">${escapeHtml(recipe.description)}</p>
                    <p class="craft-io"><strong>In</strong> ${formatStacks(recipe, "inputs")}</p>
                    <p class="craft-io"><strong>Out</strong> ${formatStacks(recipe, "outputs")}</p>
                    <div class="craft-chips">${stationChip}${handChip}${focusChip}${skill}${lockChip}${matsChip}${skillChip}<span class="craft-chip">${recipe.defaultCastSeconds.toFixed(1)}s</span></div>
                    ${blocked}
                    <button type="button" class="btn-primary craft-attempt-btn" data-recipe-id="${escapeHtml(recipe.recipeId)}" ${disabled}>Craft</button>
                </article>`;
            })
            .join("");
    }
}
