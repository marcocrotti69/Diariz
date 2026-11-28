import { useEffect, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { claudeBridge, type BridgeAction } from "../lib/claudeBridge";

/// "Claude Code" menu on a recording: runs one of the actions configured in the bridge on this PC (e.g. meeting
/// minutes) on the user's own Claude Code. Claude Code reads the recording over MCP and saves its document back
/// as an attachment; this component only starts the run, follows it, and refreshes the attachments when it is
/// done. Rendered only when the bridge answers - a PC without it sees no change at all.
export default function ClaudeCodeMenu({
  recordingId,
  onSaved,
  pollMs = 3000,
}: {
  recordingId: string;
  onSaved: () => void;
  pollMs?: number;
}) {
  const { t } = useTranslation("workspace");
  const [open, setOpen] = useState(false);
  const [job, setJob] = useState<{ id: string; label: string } | null>(null);
  const [result, setResult] = useState<{ state: "done" | "failed"; label: string; output: string } | null>(null);
  const [startError, setStartError] = useState<string | null>(null);
  const savedFor = useRef<string | null>(null);

  const { data: health } = useQuery({
    queryKey: ["claude-bridge-health"],
    queryFn: claudeBridge.health,
    retry: false,
    staleTime: 30_000,
  });

  const { data: status } = useQuery({
    queryKey: ["claude-bridge-job", job?.id],
    queryFn: () => claudeBridge.job(job!.id),
    enabled: job != null,
    refetchInterval: (q) => (q.state.data?.state === "running" || q.state.data == null ? pollMs : false),
  });

  useEffect(() => {
    if (!job || !status || status.state === "running" || savedFor.current === job.id) return;
    savedFor.current = job.id;
    setResult({ state: status.state, label: job.label, output: status.output });
    setJob(null);
    if (status.state === "done") onSaved();
  }, [job, status, onSaved]);

  const actions = health?.ok ? health.actions : [];
  if (actions.length === 0) return null;

  async function start(action: BridgeAction) {
    setOpen(false);
    setResult(null);
    setStartError(null);
    try {
      const { id } = await claudeBridge.run(action.id, recordingId);
      setJob({ id, label: action.label });
    } catch {
      setStartError(t("claudeCodeStartFailed"));
    }
  }

  const running = job != null;
  return (
    <div className="relative flex flex-col items-end gap-1">
      <button
        type="button"
        aria-haspopup="menu"
        aria-expanded={open}
        disabled={running}
        onClick={() => setOpen((o) => !o)}
        className="rounded-lg border border-orange-300 bg-orange-50 px-3 py-1.5 text-sm font-medium text-orange-800 hover:bg-orange-100 disabled:opacity-60 dark:border-orange-700 dark:bg-orange-950/40 dark:text-orange-200"
      >
        {running ? t("claudeCodeRunning", { action: job.label }) : t("claudeCodeButton")}
      </button>
      {open && (
        <div
          role="menu"
          className="absolute right-0 top-full z-30 mt-1 min-w-[12rem] rounded-lg border bg-white py-1 text-sm shadow-lg dark:border-gray-700 dark:bg-gray-900"
        >
          {actions.map((a) => (
            <button
              key={a.id}
              type="button"
              role="menuitem"
              onClick={() => void start(a)}
              className="block w-full px-3 py-1.5 text-left hover:bg-gray-100 dark:text-gray-200 dark:hover:bg-gray-800"
            >
              {a.label}
            </button>
          ))}
        </div>
      )}
      {startError && <p className="max-w-md text-right text-xs text-red-600 dark:text-red-400">{startError}</p>}
      {result?.state === "done" && (
        <p className="max-w-md text-right text-xs text-green-700 dark:text-green-400">
          {t("claudeCodeDone", { action: result.label })}
        </p>
      )}
      {result?.state === "failed" && (
        <div className="max-w-md text-right text-xs text-red-600 dark:text-red-400">
          <p>{t("claudeCodeFailed", { action: result.label })}</p>
          {result.output && (
            <pre className="mt-1 max-h-32 overflow-auto whitespace-pre-wrap text-left text-[11px] text-gray-600 dark:text-gray-300">
              {result.output}
            </pre>
          )}
        </div>
      )}
    </div>
  );
}
