/// Client for the Diariz -> Claude Code bridge: a small service on the user's OWN computer
/// (tools/claude-bridge, 127.0.0.1 only) that runs an action - e.g. meeting minutes - on that computer's Claude
/// Code, on the user's own subscription. Claude Code then reads the recording over MCP and saves its result back
/// as an attachment, so nothing but the action id and the recording id ever goes to the bridge.
///
/// The address is per machine, not per account (each PC has its own bridge), so it lives in this browser's
/// localStorage, not in the user's settings.

export const DEFAULT_BRIDGE_URL = "http://127.0.0.1:47321";
const STORAGE_KEY = "diariz.claudeBridgeUrl";

export type BridgeAction = { id: string; label: string };
export type BridgeHealth = { ok: boolean; version: string; actions: BridgeAction[] };
export type BridgeJob = { id: string; state: "running" | "done" | "failed"; output: string };

export function getBridgeUrl(): string {
  try {
    return localStorage.getItem(STORAGE_KEY)?.trim() || DEFAULT_BRIDGE_URL;
  } catch {
    return DEFAULT_BRIDGE_URL;
  }
}

export function setBridgeUrl(url: string | null) {
  try {
    if (url && url.trim() && url.trim() !== DEFAULT_BRIDGE_URL) localStorage.setItem(STORAGE_KEY, url.trim());
    else localStorage.removeItem(STORAGE_KEY);
  } catch {
    // Storage unavailable (private window): the default address still works.
  }
}

async function call<T>(path: string, init: RequestInit | undefined, timeoutMs: number): Promise<T> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const res = await fetch(getBridgeUrl().replace(/\/+$/, "") + path, { ...init, signal: controller.signal });
    if (!res.ok) throw new Error(`Claude Code bridge: HTTP ${res.status}`);
    return (await res.json()) as T;
  } finally {
    clearTimeout(timer);
  }
}

export const claudeBridge = {
  health: () => call<BridgeHealth>("/health", undefined, 1500),
  run: (action: string, recordingId: string) =>
    call<{ id: string }>(
      "/run",
      { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ action, recordingId }) },
      5000,
    ),
  job: (id: string) => call<BridgeJob>(`/jobs/${encodeURIComponent(id)}`, undefined, 5000),
};
