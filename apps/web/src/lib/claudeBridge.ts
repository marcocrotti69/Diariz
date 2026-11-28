/// Client for the Diariz -> Claude Code bridge: a small service on the user's OWN computer
/// (tools/claude-bridge, 127.0.0.1 only) that runs an action - e.g. meeting minutes - on that computer's Claude
/// Code, on the user's own subscription. Claude Code then reads the recording over MCP and saves its result back
/// as an attachment, so nothing but the action id and the recording id ever goes to the bridge.
///
/// The address is per machine, not per account (each PC has its own bridge), so it lives in this browser's
/// localStorage, not in the user's settings.

/// Must match `port` in tools/claude-bridge/bridge.json (claudeBridge.test.ts). Below 32768 on purpose: WSL in
/// mirrored networking mode reserves part of Linux's ephemeral range (32768-60999) on Windows, where a port in
/// it cannot be opened.
export const DEFAULT_BRIDGE_URL = "http://127.0.0.1:27321";
const STORAGE_KEY = "diariz.claudeBridgeUrl";

/// `personal`: this user's own action (kept on the PC, editable here); otherwise a team action from bridge.json.
export type BridgeAction = { id: string; label: string; personal?: boolean };
export type PersonalAction = { id: string; label: string; prompt: string };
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
  personalActions: () => call<{ actions: PersonalAction[] }>("/actions/personal", undefined, 3000),
  /// Replaces this user's personal actions on the PC (the bridge validates each one and refuses an id a team
  /// action already uses).
  savePersonalActions: (actions: PersonalAction[]) =>
    call<{ actions: PersonalAction[] }>(
      "/actions/personal",
      { method: "PUT", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ actions }) },
      5000,
    ),
};

/// The instruction a personal action built from a skill gives Claude Code: same shape as the team's
/// "Verbale kickoff" - sources from Diariz, result saved back, no local files, no questions.
export function promptForSkill(skill: string): string {
  return (
    `Usa la skill ${skill.trim()} per la registrazione Diariz con recording_id {recordingId}. ` +
    "Prendi trascrizione e allegati da Diariz e, quando il documento e' pronto, salvalo in Diariz con " +
    "save_markdown_attachment. Non produrre file locali e non fare domande: lavori senza nessuno che possa " +
    "rispondere, quindi tutto cio' che non e' chiaro va scritto nel documento. Alla fine rispondi con una riga " +
    "sola: il nome dell'allegato salvato."
  );
}

/// A menu id from a name: lowercase letters, digits and dashes, as the bridge requires.
export function actionIdFrom(text: string): string {
  return text
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 40);
}
