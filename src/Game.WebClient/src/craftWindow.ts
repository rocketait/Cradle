import { CraftBookSnapshot, CraftRecipeSnapshot } from "./models.js";

export interface CraftWindowElements {
    modal: HTMLElement;
    closeButton: HTMLButtonElement;
    refreshButton: HTMLButtonElement;
    listRoot: HTMLElement;
    feedback: HTMLParagraphElement;
}

export interface CraftCallbacks {
    fetchCraftBook: () => Promise<CraftBookSnapshot | null>;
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
            this.elements.feedback.textContent = this.book.craftExecutionEnabled
                ? ""
                : "Recipes listed — crafting execution still scaffolding.";
            this.render();
        } catch (error) {
            this.elements.feedback.textContent = (error as Error).message || "Failed to load craft book.";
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
                `<p class="guide-hint">No recipes unlocked yet. Raise Carpentry or Blacksmithing, or gather starter materials.</p>`;
            return;
        }

        this.elements.listRoot.innerHTML = book.recipes
            .map((recipe) => {
                const kindLabel = recipe.kind === "process" ? "Process" : "Combine";
                const station =
                    recipe.requiredStationKind && recipe.requiredStationKind !== "none"
                        ? `<span class="craft-chip">Station: ${escapeHtml(recipe.requiredStationKind)}</span>`
                        : `<span class="craft-chip">Anywhere</span>`;
                const skill = recipe.primarySkillId
                    ? `<span class="craft-chip">${escapeHtml(recipe.primarySkillId)}</span>`
                    : "";
                const blocked = recipe.blockedReason
                    ? `<p class="craft-blocked">${escapeHtml(recipe.blockedReason)}</p>`
                    : "";
                const disabled = recipe.canAttempt ? "" : "disabled";
                return `
                <article class="craft-card" data-recipe-id="${escapeHtml(recipe.recipeId)}">
                    <div class="craft-card-head">
                        <h3 class="craft-name">${escapeHtml(recipe.name)}</h3>
                        <span class="craft-kind">${kindLabel}</span>
                    </div>
                    <p class="craft-desc">${escapeHtml(recipe.description)}</p>
                    <p class="craft-io"><strong>In</strong> ${formatStacks(recipe, "inputs")}</p>
                    <p class="craft-io"><strong>Out</strong> ${formatStacks(recipe, "outputs")}</p>
                    <div class="craft-chips">${station}${skill}<span class="craft-chip">${recipe.defaultCastSeconds.toFixed(1)}s</span></div>
                    ${blocked}
                    <button type="button" class="btn-primary craft-attempt-btn" ${disabled} title="Spend path not wired yet">Craft</button>
                </article>`;
            })
            .join("");
    }
}
