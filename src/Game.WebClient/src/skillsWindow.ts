import { SkillNodeSnapshot, SkillTreeSnapshot } from "./models.js";

export interface SkillsWindowElements {
    modal: HTMLElement;
    closeButton: HTMLButtonElement;
    refreshButton: HTMLButtonElement;
    treeRoot: HTMLElement;
    feedback: HTMLParagraphElement;
}

export interface SkillsCallbacks {
    fetchSkillTree: () => Promise<SkillTreeSnapshot | null>;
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

function effectChips(mask: number, speed: number, yieldMult: number, quality: number): string {
    const chips: string[] = [];
    if (mask & 1) {
        const pct = Math.round((1 / Math.max(0.05, speed) - 1) * 100);
        chips.push(`<span class="skill-chip">Speed ${pct >= 0 ? "+" : ""}${pct}%</span>`);
    }
    if (mask & 2) {
        const pct = Math.round((yieldMult - 1) * 100);
        chips.push(`<span class="skill-chip">Yield ${pct >= 0 ? "+" : ""}${pct}%</span>`);
    }
    if (mask & 4) {
        const pct = Math.round((quality - 1) * 100);
        chips.push(`<span class="skill-chip">Quality ${pct >= 0 ? "+" : ""}${pct}%</span>`);
    }
    return chips.join("");
}

export class SkillsWindow {
    private readonly elements: SkillsWindowElements;
    private readonly callbacks: SkillsCallbacks;
    private open = false;
    private tree: SkillTreeSnapshot | null = null;
    private collapsed = new Set<string>();

    constructor(elements: SkillsWindowElements, callbacks: SkillsCallbacks) {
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
        this.elements.feedback.textContent = "Loading skills…";
        try {
            this.tree = await this.callbacks.fetchSkillTree();
            if (!this.tree) {
                this.elements.feedback.textContent = "Enter the world to view skills.";
                this.elements.treeRoot.innerHTML = "";
                return;
            }
            this.elements.feedback.textContent = "";
            this.render();
        } catch (error) {
            this.elements.feedback.textContent = (error as Error).message || "Failed to load skills.";
        }
    }

    private render(): void {
        const tree = this.tree;
        if (!tree) {
            this.elements.treeRoot.innerHTML = "";
            return;
        }

        const byParent = new Map<string | null, SkillNodeSnapshot[]>();
        for (const skill of tree.skills) {
            const key = skill.parentId ?? null;
            const list = byParent.get(key) ?? [];
            list.push(skill);
            byParent.set(key, list);
        }

        for (const list of byParent.values()) {
            list.sort((a, b) => a.sortOrder - b.sortOrder || a.name.localeCompare(b.name));
        }

        const roots = byParent.get(null) ?? [];
        const html: string[] = [];
        const walk = (nodes: SkillNodeSnapshot[]): void => {
            for (const node of nodes) {
                const children = byParent.get(node.skillId) ?? [];
                const hasKids = children.length > 0;
                const isCollapsed = this.collapsed.has(node.skillId);
                const levelWhole = Math.floor(node.level);
                const pct = Math.round(Math.min(1, Math.max(0, node.progress01)) * 100);
                const indent = Math.min(6, Math.max(0, node.depth)) * 14;
                const mirror = node.isSacredArtsMirror ? `<span class="skill-chip skill-chip-mirror">Sacred Arts</span>` : "";

                html.push(`
                    <div class="skill-row" style="padding-left:${indent}px" data-skill-id="${escapeHtml(node.skillId)}">
                        <button type="button" class="skill-expand ${hasKids ? "" : "invisible"}" data-toggle="${escapeHtml(node.skillId)}" aria-label="Toggle">
                            ${hasKids ? (isCollapsed ? "▸" : "▾") : "·"}
                        </button>
                        <div class="skill-body">
                            <div class="skill-title-row">
                                <strong class="skill-name">${escapeHtml(node.name)}</strong>
                                <span class="skill-level">${levelWhole}<span class="skill-level-frac">.${String(Math.round((node.level % 1) * 100)).padStart(2, "0")}</span></span>
                            </div>
                            <p class="skill-desc">${escapeHtml(node.description)}</p>
                            <div class="skill-bar-track" title="${pct}% to next">
                                <div class="skill-bar-fill" style="width:${pct}%"></div>
                            </div>
                            <div class="skill-chips">
                                ${mirror}
                                ${effectChips(node.effectsMask, node.speedMult, node.yieldMult, node.qualityMult)}
                            </div>
                        </div>
                    </div>
                `);

                if (hasKids && !isCollapsed) {
                    walk(children);
                }
            }
        };

        walk(roots);
        this.elements.treeRoot.innerHTML = html.join("") || `<p class="guide-hint">No skills unlocked yet.</p>`;

        this.elements.treeRoot.querySelectorAll<HTMLButtonElement>("[data-toggle]").forEach((btn) => {
            btn.addEventListener("click", () => {
                const id = btn.dataset.toggle;
                if (!id) {
                    return;
                }
                if (this.collapsed.has(id)) {
                    this.collapsed.delete(id);
                } else {
                    this.collapsed.add(id);
                }
                this.render();
            });
        });
    }
}
