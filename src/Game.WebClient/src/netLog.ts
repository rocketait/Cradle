/**
 * Opt-in client network diagnostics. Toggle via HUD, localStorage, or console:
 *   localStorage.setItem('cradle_net_log','1'); location.reload()
 *   window.cradleNetLog.enable() / .disable() / .toggle() / .dump()
 */

export const NET_LOG_STORAGE_KEY = "cradle_net_log";

export interface NetLogWorldSample {
    atMs: number;
    serverTick: number;
    approxBytes: number;
    applyMs: number;
    gapMs: number | null;
    entities: number;
    npcs: number;
    tiles: number;
    tileStream: string | null;
    stride: number;
    quality: string;
}

export interface NetLogPingSample {
    atMs: number;
    rttMs: number;
    ok: boolean;
    spike: boolean;
}

type NetLogListener = (enabled: boolean) => void;

const listeners = new Set<NetLogListener>();
const worldSamples: NetLogWorldSample[] = [];
const pingSamples: NetLogPingSample[] = [];
const MAX_SAMPLES = 120;

let enabled = readStoredEnabled();
let lastWorldAtMs: number | null = null;
let lastPingRtt: number | null = null;
let sendInputCount = 0;
let sendInputWindowStart = 0;
let worldRecvCount = 0;
let worldRecvWindowStart = 0;

function readStoredEnabled(): boolean {
    try {
        const raw = (localStorage.getItem(NET_LOG_STORAGE_KEY) || "").trim().toLowerCase();
        return raw === "1" || raw === "true" || raw === "on" || raw === "yes";
    } catch {
        return false;
    }
}

function persistEnabled(value: boolean): void {
    try {
        localStorage.setItem(NET_LOG_STORAGE_KEY, value ? "1" : "0");
    } catch {
        // Ignore quota / private mode.
    }
}

function emit(): void {
    for (const listener of listeners) {
        listener(enabled);
    }
}

function pushCapped<T>(buf: T[], sample: T): void {
    buf.push(sample);
    while (buf.length > MAX_SAMPLES) {
        buf.shift();
    }
}

function prefix(): string {
    return `[net ${new Date().toISOString().slice(11, 23)}]`;
}

/** Rough UTF-8 JSON byte estimate — opt-in only; skip when logging is off. */
export function estimateJsonBytes(value: unknown): number {
    try {
        return new TextEncoder().encode(JSON.stringify(value)).length;
    } catch {
        return -1;
    }
}

export function isNetLogEnabled(): boolean {
    return enabled;
}

export type NetLogDumpPayload = {
    enabled: boolean;
    world: NetLogWorldSample[];
    ping: NetLogPingSample[];
    reason?: string;
};

export type NetLogUploadHandler = (
    dump: NetLogDumpPayload,
    meta?: { netQuality?: string; reason?: string }
) => Promise<{
    success: boolean;
    message: string;
    fileName?: string | null;
    relativePath?: string | null;
    fetchUrl?: string | null;
} | void>;

let uploadHandler: NetLogUploadHandler | null = null;
let uploadInFlight: Promise<void> | null = null;

/** Wire from app.ts so Log OFF / quality-change uploads the ring buffer to the server. */
export function setNetLogUploadHandler(handler: NetLogUploadHandler | null): void {
    uploadHandler = handler;
}

export function hasNetLogSamples(): boolean {
    return worldSamples.length > 0 || pingSamples.length > 0;
}

export function clearNetLogSamples(): void {
    worldSamples.length = 0;
    pingSamples.length = 0;
    lastWorldAtMs = null;
    lastPingRtt = null;
    sendInputCount = 0;
    sendInputWindowStart = 0;
    worldRecvCount = 0;
    worldRecvWindowStart = 0;
}

export async function setNetLogEnabled(value: boolean): Promise<boolean> {
    if (enabled === value) {
        return enabled;
    }

    const turningOff = enabled && !value;
    const dump = turningOff ? { ...buildDumpPayload("log-off"), enabled: false } : null;

    enabled = value;
    persistEnabled(value);
    if (enabled) {
        console.info(
            `${prefix()} net log ON — samples → console; quality change + Log OFF upload dumps. window.cradleNetLog.dump()`
        );
        emit();
        return enabled;
    }

    console.info(`${prefix()} net log OFF — uploading dump to server…`);
    emit();

    if (dump && uploadHandler) {
        uploadInFlight = (async () => {
            try {
                const result = await uploadHandler!(dump, { reason: "log-off" });
                if (result && result.success) {
                    console.info(
                        `${prefix()} uploaded ${result.fileName ?? "net log"}` +
                            (result.relativePath ? ` → ${result.relativePath}` : "") +
                            (result.fetchUrl ? ` fetch ${result.fetchUrl}` : "")
                    );
                } else if (result) {
                    console.warn(`${prefix()} upload failed: ${result.message}`);
                }
            } catch (err) {
                console.warn(`${prefix()} upload error: ${(err as Error).message}`);
            } finally {
                uploadInFlight = null;
            }
        })();
        await uploadInFlight;
    } else if (dump) {
        console.warn(`${prefix()} no upload handler wired — dump kept in memory only. window.cradleNetLog.dump()`);
    }

    return enabled;
}

export async function toggleNetLog(): Promise<boolean> {
    return setNetLogEnabled(!enabled);
}

function buildDumpPayload(reason?: string): NetLogDumpPayload {
    return {
        enabled,
        world: worldSamples.slice(),
        ping: pingSamples.slice(),
        reason
    };
}

export function onNetLogChanged(listener: NetLogListener): () => void {
    listeners.add(listener);
    return () => listeners.delete(listener);
}

export function noteSendInput(): void {
    if (!enabled) {
        return;
    }
    const now = performance.now();
    if (sendInputWindowStart <= 0) {
        sendInputWindowStart = now;
    }
    sendInputCount++;
    const elapsed = now - sendInputWindowStart;
    if (elapsed >= 1000) {
        const hz = (sendInputCount * 1000) / elapsed;
        console.debug(`${prefix()} send SendInput ~${hz.toFixed(1)} Hz (${sendInputCount} in ${elapsed.toFixed(0)}ms)`);
        sendInputCount = 0;
        sendInputWindowStart = now;
    }
}

export function logWorldStateReceive(
    snapshot: {
        serverTick: number;
        netSendStride?: number;
        entities?: { length: number } | null;
        npcs?: { length: number } | null;
        npcDelta?: boolean;
        npcMotions?: { length: number } | null;
        worldTiles?: { length: number } | null;
        tileStream?: { generation: number; offset: number; total: number; replace: boolean } | null;
    },
    quality: string,
    applyMs: number,
    approxBytes: number
): void {
    if (!enabled) {
        return;
    }

    const now = performance.now();
    const gapMs = lastWorldAtMs !== null ? now - lastWorldAtMs : null;
    lastWorldAtMs = now;

    if (worldRecvWindowStart <= 0) {
        worldRecvWindowStart = now;
    }
    worldRecvCount++;
    const windowElapsed = now - worldRecvWindowStart;
    let recvHzNote = "";
    if (windowElapsed >= 1000) {
        const hz = (worldRecvCount * 1000) / windowElapsed;
        recvHzNote = ` recv~${hz.toFixed(1)}Hz`;
        worldRecvCount = 0;
        worldRecvWindowStart = now;
    }

    const ts = snapshot.tileStream;
    const tileStreamLabel = ts
        ? `gen=${ts.generation} off=${ts.offset}/${ts.total} replace=${ts.replace ? 1 : 0}`
        : null;

    const sample: NetLogWorldSample = {
        atMs: now,
        serverTick: snapshot.serverTick,
        approxBytes,
        applyMs,
        gapMs,
        entities: snapshot.entities?.length ?? 0,
        npcs: Array.isArray(snapshot.npcs)
            ? snapshot.npcs.length
            : snapshot.npcDelta && Array.isArray(snapshot.npcMotions)
              ? snapshot.npcMotions.length
              : -1,
        tiles: Array.isArray(snapshot.worldTiles) ? snapshot.worldTiles.length : -1,
        tileStream: tileStreamLabel,
        stride: snapshot.netSendStride ?? 1,
        quality
    };
    pushCapped(worldSamples, sample);

    const gapStr = gapMs !== null ? `${gapMs.toFixed(0)}ms gap` : "first";
    const bytesStr = approxBytes >= 0 ? `${(approxBytes / 1024).toFixed(1)}KB` : "?KB";
    const slow = applyMs >= 12 ? " SLOW-APPLY" : "";
    const fat = approxBytes >= 12_000 ? " FAT" : "";
    console.debug(
        `${prefix()} WS tick=${sample.serverTick} ${bytesStr} apply=${applyMs.toFixed(1)}ms ${gapStr}` +
            ` ent=${sample.entities} npc=${sample.npcs} tiles=${sample.tiles}` +
            ` stride=${sample.stride} q=${quality}` +
            (tileStreamLabel ? ` stream{${tileStreamLabel}}` : "") +
            `${recvHzNote}${slow}${fat}`
    );
}

export function logPingProbe(rttMs: number, ok: boolean): void {
    if (!enabled) {
        return;
    }

    const spike =
        ok &&
        (rttMs >= 70 ||
            (lastPingRtt !== null && rttMs - lastPingRtt >= 35));
    if (ok) {
        lastPingRtt = rttMs;
    }

    const sample: NetLogPingSample = {
        atMs: performance.now(),
        rttMs,
        ok,
        spike
    };
    pushCapped(pingSamples, sample);

    if (!ok) {
        console.warn(`${prefix()} PING FAIL / timeout`);
        return;
    }

    if (spike) {
        console.warn(`${prefix()} PING SPIKE ${rttMs}ms`);
    } else {
        console.debug(`${prefix()} ping ${rttMs}ms`);
    }
}

export function dumpNetLog(): NetLogDumpPayload {
    const payload = {
        enabled,
        world: worldSamples.slice(),
        ping: pingSamples.slice()
    };
    console.info(`${prefix()} dump`, payload);
    return payload;
}

export type NetLogUploadOptions = {
    reason?: string;
    netQuality?: string;
    clearAfterSuccess?: boolean;
};

/**
 * Force-upload current ring buffer without toggling Log off.
 * Used on net-quality changes so High/Mid samples aren't rotated away before Log OFF.
 */
export async function uploadNetLogNow(options: NetLogUploadOptions = {}): Promise<boolean> {
    if (!uploadHandler) {
        console.warn(`${prefix()} no upload handler wired`);
        return false;
    }
    if (!hasNetLogSamples()) {
        console.info(`${prefix()} uploadNow skipped — no samples`);
        return false;
    }

    const reason = options.reason ?? "manual";
    const dump = buildDumpPayload(reason);
    try {
        const result = await uploadHandler(dump, {
            netQuality: options.netQuality,
            reason
        });
        const ok = !!(result && result.success);
        console.info(`${prefix()} uploadNow (${reason})`, result);
        if (ok && options.clearAfterSuccess) {
            clearNetLogSamples();
            console.info(`${prefix()} ring buffer cleared after ${reason} upload`);
        }
        return ok;
    } catch (err) {
        console.warn(`${prefix()} uploadNow error: ${(err as Error).message}`);
        return false;
    }
}

/**
 * Snapshot + upload + clear when switching High/Mid/Low so each preset keeps its own dump.
 * No-ops if logging is off and the ring is empty.
 */
export async function flushNetLogForQualityChange(previousQuality: string): Promise<void> {
    if (!isNetLogEnabled() && !hasNetLogSamples()) {
        return;
    }
    await uploadNetLogNow({
        reason: "quality-change",
        netQuality: previousQuality,
        clearAfterSuccess: true
    });
}

export function installNetLogConsoleApi(target: Record<string, unknown> = window as unknown as Record<string, unknown>): void {
    target.cradleNetLog = {
        enable: () => void setNetLogEnabled(true),
        disable: () => void setNetLogEnabled(false),
        toggle: () => void toggleNetLog(),
        isEnabled: () => isNetLogEnabled(),
        dump: () => dumpNetLog(),
        uploadNow: () => void uploadNetLogNow({ reason: "manual" }),
        clear: () => clearNetLogSamples(),
        help: () =>
            console.info(
                "cradleNetLog: enable() | disable() | toggle() | dump() | uploadNow() | clear() | localStorage cradle_net_log=1"
            )
    };
}
