import { RuneBookSnapshot, RuneCardSnapshot } from "./models.js";

export interface RuneWindowElements {
    modal: HTMLElement;
    closeButton: HTMLButtonElement;
    refreshButton: HTMLButtonElement;
    listRoot: HTMLElement;
    canvas: HTMLCanvasElement;
    feedback: HTMLParagraphElement;
    practiceButton: HTMLButtonElement;
    clearButton: HTMLButtonElement;
    selectedLabel: HTMLElement;
}

export interface RuneCallbacks {
    fetchRuneBook: () => Promise<RuneBookSnapshot | null>;
    practiceRune: (runeId: string, points: { x: number; y: number }[]) => Promise<{
        success: boolean;
        message: string;
        score: number;
        discovered: boolean;
    }>;
    onOpenChanged: (isOpen: boolean) => void;
}

interface Point {
    x: number;
    y: number;
}

export class RuneWindow {
    private readonly elements: RuneWindowElements;
    private readonly callbacks: RuneCallbacks;
    private open = false;
    private book: RuneBookSnapshot | null = null;
    private selected: RuneCardSnapshot | null = null;
    private drawing = false;
    private stroke: Point[] = [];
    private busy = false;

    constructor(elements: RuneWindowElements, callbacks: RuneCallbacks) {
        this.elements = elements;
        this.callbacks = callbacks;

        this.elements.closeButton.addEventListener("click", () => this.close());
        this.elements.refreshButton.addEventListener("click", () => {
            void this.reload();
        });
        this.elements.clearButton.addEventListener("click", () => this.clearStroke());
        this.elements.practiceButton.addEventListener("click", () => {
            void this.practice();
        });
        this.elements.modal.addEventListener("click", (event) => {
            if (event.target === this.elements.modal) {
                this.close();
            }
        });
        this.elements.listRoot.addEventListener("click", (event) => {
            const target = event.target as HTMLElement | null;
            const btn = target?.closest<HTMLButtonElement>("button.rune-select-btn");
            if (!btn) {
                return;
            }
            const id = btn.dataset.runeId;
            const rune = this.book?.runes.find((r) => r.id === id) ?? null;
            this.selected = rune;
            this.elements.selectedLabel.textContent = rune ? `${rune.name} (${rune.role})` : "Select a rune";
            this.clearStroke();
            this.drawGuide();
        });

        const canvas = this.elements.canvas;
        const toLocal = (ev: PointerEvent): Point => {
            const rect = canvas.getBoundingClientRect();
            const nx = ((ev.clientX - rect.left) / Math.max(1, rect.width)) * 2 - 1;
            const ny = ((ev.clientY - rect.top) / Math.max(1, rect.height)) * 2 - 1;
            return { x: Math.max(-1.2, Math.min(1.2, nx)), y: Math.max(-1.2, Math.min(1.2, -ny)) };
        };

        canvas.addEventListener("pointerdown", (ev) => {
            canvas.setPointerCapture(ev.pointerId);
            this.drawing = true;
            this.stroke = [toLocal(ev)];
            this.redraw();
        });
        canvas.addEventListener("pointermove", (ev) => {
            if (!this.drawing) {
                return;
            }
            this.stroke.push(toLocal(ev));
            this.redraw();
        });
        canvas.addEventListener("pointerup", () => {
            this.drawing = false;
        });
        canvas.addEventListener("pointercancel", () => {
            this.drawing = false;
        });
    }

    get opened(): boolean {
        return this.open;
    }

    openModal(): void {
        this.open = true;
        this.elements.modal.classList.remove("hidden");
        this.callbacks.onOpenChanged(true);
        void this.reload();
    }

    close(): void {
        this.open = false;
        this.elements.modal.classList.add("hidden");
        this.callbacks.onOpenChanged(false);
    }

    toggle(): void {
        if (this.open) {
            this.close();
        } else {
            this.openModal();
        }
    }

    private async reload(): Promise<void> {
        this.book = await this.callbacks.fetchRuneBook();
        this.renderList();
        if (this.selected) {
            this.selected = this.book?.runes.find((r) => r.id === this.selected!.id) ?? null;
        }
        if (!this.selected && this.book && this.book.runes.length > 0) {
            this.selected = this.book.runes[0];
            this.elements.selectedLabel.textContent = `${this.selected.name} (${this.selected.role})`;
        }
        this.drawGuide();
    }

    private renderList(): void {
        const root = this.elements.listRoot;
        root.innerHTML = "";
        if (!this.book || this.book.runes.length === 0) {
            root.innerHTML = `<p class="guide-hint">No runes known yet. Keep-Away unlocks with Rune Crafting practice.</p>`;
            return;
        }

        for (const rune of this.book.runes) {
            const btn = document.createElement("button");
            btn.type = "button";
            btn.className = "btn-secondary btn-compact rune-select-btn";
            btn.dataset.runeId = rune.id;
            btn.textContent = `${rune.name} · ${rune.role}`;
            root.appendChild(btn);
        }
    }

    private clearStroke(): void {
        this.stroke = [];
        this.redraw();
    }

    private parseGuide(): Point[] {
        if (!this.selected?.canonicalPointsJson) {
            return [];
        }
        try {
            const raw = JSON.parse(this.selected.canonicalPointsJson) as Point[];
            return Array.isArray(raw) ? raw : [];
        } catch {
            return [];
        }
    }

    private drawGuide(): void {
        this.redraw();
    }

    private redraw(): void {
        const canvas = this.elements.canvas;
        const ctx = canvas.getContext("2d");
        if (!ctx) {
            return;
        }
        const w = canvas.width;
        const h = canvas.height;
        ctx.clearRect(0, 0, w, h);
        ctx.fillStyle = "#0f1419";
        ctx.fillRect(0, 0, w, h);
        ctx.strokeStyle = "#1f2937";
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(w / 2, 0);
        ctx.lineTo(w / 2, h);
        ctx.moveTo(0, h / 2);
        ctx.lineTo(w, h / 2);
        ctx.stroke();

        const map = (p: Point) => ({
            x: ((p.x + 1) / 2) * w,
            y: ((1 - p.y) / 2) * h
        });

        const guide = this.parseGuide();
        if (guide.length > 1) {
            ctx.strokeStyle = "#334155";
            ctx.lineWidth = 2;
            ctx.beginPath();
            const g0 = map(guide[0]);
            ctx.moveTo(g0.x, g0.y);
            for (let i = 1; i < guide.length; i++) {
                const g = map(guide[i]);
                ctx.lineTo(g.x, g.y);
            }
            ctx.stroke();
        }

        if (this.stroke.length > 1) {
            ctx.strokeStyle = "#38bdf8";
            ctx.lineWidth = 3;
            ctx.beginPath();
            const s0 = map(this.stroke[0]);
            ctx.moveTo(s0.x, s0.y);
            for (let i = 1; i < this.stroke.length; i++) {
                const s = map(this.stroke[i]);
                ctx.lineTo(s.x, s.y);
            }
            ctx.stroke();
        }
    }

    private async practice(): Promise<void> {
        if (this.busy || !this.selected) {
            this.elements.feedback.textContent = "Select a rune first.";
            return;
        }
        if (this.stroke.length < 2) {
            this.elements.feedback.textContent = "Draw the stroke on the flat plate.";
            return;
        }
        this.busy = true;
        this.elements.feedback.textContent = "Channeling…";
        try {
            const result = await this.callbacks.practiceRune(this.selected.id, this.stroke);
            this.elements.feedback.textContent = result.message;
            if (result.discovered) {
                await this.reload();
            }
        } catch (err) {
            this.elements.feedback.textContent = err instanceof Error ? err.message : "Practice failed.";
        } finally {
            this.busy = false;
        }
    }
}
