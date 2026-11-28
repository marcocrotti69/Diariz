import { useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import {
  actionIdFrom,
  claudeBridge,
  DEFAULT_BRIDGE_URL,
  getBridgeUrl,
  promptForSkill,
  setBridgeUrl,
  type PersonalAction,
} from "../../lib/claudeBridge";
import { CodeIcon } from "../icons";
import HelpButton from "../HelpButton";
import SourceCard, { cardBtn } from "../SourceCard";

const TINT = "#c2410c";
const TINT_DARK = "#fdba74";
const input =
  "w-full min-w-0 rounded border px-2 py-1 text-xs dark:border-gray-700 dark:bg-gray-800 dark:text-gray-200";

/// Preferences -> Integrations: is the Diariz -> Claude Code bridge running on THIS computer, and which actions
/// does its menu offer? The team's actions come from bridge.json (versioned with Diariz) and are read-only here;
/// this user's personal actions are kept by the bridge on the PC (bridge.local.json, outside the repository) and
/// are added and removed here. The bridge address is per machine, so it is kept in this browser only.
export default function ClaudeCodeBridgeCard() {
  const { t } = useTranslation("account");
  const qc = useQueryClient();
  const [url, setUrl] = useState(getBridgeUrl());
  const [adding, setAdding] = useState(false);
  const [label, setLabel] = useState("");
  const [skill, setSkill] = useState("");
  const [prompt, setPrompt] = useState("");
  const [promptTouched, setPromptTouched] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const { data, isError, isPending } = useQuery({
    queryKey: ["claude-bridge-health"],
    queryFn: claudeBridge.health,
    retry: false,
  });
  const running = !!data?.ok && !isError;
  const { data: personal } = useQuery({
    queryKey: ["claude-bridge-personal"],
    queryFn: claudeBridge.personalActions,
    enabled: running,
    retry: false,
  });

  function refresh() {
    void qc.invalidateQueries({ queryKey: ["claude-bridge-health"] });
    void qc.invalidateQueries({ queryKey: ["claude-bridge-personal"] });
  }

  function saveUrl() {
    setBridgeUrl(url);
    setUrl(getBridgeUrl());
    refresh();
  }

  async function savePersonal(next: PersonalAction[]) {
    setBusy(true);
    setError(null);
    try {
      await claudeBridge.savePersonalActions(next);
      refresh();
      return true;
    } catch {
      setError(t("claudeBridgeSaveFailed"));
      return false;
    } finally {
      setBusy(false);
    }
  }

  async function addAction() {
    const id = actionIdFrom(skill || label);
    const ok = await savePersonal([
      ...(personal?.actions ?? []),
      { id, label: label.trim(), prompt: promptTouched ? prompt : promptForSkill(skill) },
    ]);
    if (ok) {
      setAdding(false);
      setLabel("");
      setSkill("");
      setPrompt("");
      setPromptTouched(false);
    }
  }

  const canAdd = label.trim().length > 0 && skill.trim().length > 0 && !busy;

  return (
    <SourceCard
      name={t("claudeBridgeName")}
      meta={t("claudeBridgeMeta")}
      tint={TINT}
      tintDark={TINT_DARK}
      glyph={CodeIcon}
      status={running ? t("claudeBridgeRunning") : undefined}
      help={<HelpButton topic="claude-code-menu" className="ml-1" />}
      actions={
        running && !adding ? (
          <button type="button" onClick={() => setAdding(true)} className={cardBtn}>
            {t("claudeBridgeAddAction")}
          </button>
        ) : undefined
      }
    >
      {isPending ? null : running ? (
        <ul className="space-y-1 text-xs text-gray-700 dark:text-gray-300">
          {data!.actions.map((a) => (
            <li key={a.id} className="flex items-center justify-between gap-2">
              <span>
                <span>{a.label}</span>{" "}
                <span className="text-gray-400 dark:text-gray-500">
                  · {a.personal ? t("claudeBridgePersonal") : t("claudeBridgeTeam")}
                </span>
              </span>
              {a.personal && (
                <button
                  type="button"
                  disabled={busy}
                  aria-label={t("claudeBridgeRemoveAction", { label: a.label })}
                  onClick={() => void savePersonal((personal?.actions ?? []).filter((p) => p.id !== a.id))}
                  className="text-red-600 hover:underline disabled:opacity-50 dark:text-red-400"
                >
                  {t("claudeBridgeRemove")}
                </button>
              )}
            </li>
          ))}
        </ul>
      ) : (
        <p className="text-xs text-gray-600 dark:text-gray-300">
          {t("claudeBridgeNotRunning")}{" "}
          <code className="rounded bg-gray-100 px-1 dark:bg-gray-800">tools\claude-bridge\Install-ClaudeBridge.ps1</code>
        </p>
      )}

      {adding && (
        <div className="mt-3 space-y-2 rounded border p-2 dark:border-gray-700">
          <label className="block text-xs text-gray-600 dark:text-gray-300">
            {t("claudeBridgeLabel")}
            <input value={label} onChange={(e) => setLabel(e.target.value)} maxLength={60} className={input} />
          </label>
          <label className="block text-xs text-gray-600 dark:text-gray-300">
            {t("claudeBridgeSkill")}
            <input
              value={skill}
              onChange={(e) => {
                setSkill(e.target.value);
                if (!promptTouched) setPrompt(promptForSkill(e.target.value));
              }}
              placeholder="verbale-kickoff"
              className={input}
            />
          </label>
          <label className="block text-xs text-gray-600 dark:text-gray-300">
            {t("claudeBridgePrompt")}
            <textarea
              value={prompt}
              onChange={(e) => {
                setPrompt(e.target.value);
                setPromptTouched(true);
              }}
              rows={5}
              maxLength={4000}
              className={input}
            />
          </label>
          <p className="text-[11px] text-gray-400 dark:text-gray-500">{t("claudeBridgePromptHint")}</p>
          <div className="flex justify-end gap-2">
            <button type="button" onClick={() => setAdding(false)} className={cardBtn}>
              {t("claudeBridgeCancel")}
            </button>
            <button type="button" disabled={!canAdd} onClick={() => void addAction()} className={cardBtn}>
              {t("claudeBridgeSaveAction")}
            </button>
          </div>
        </div>
      )}
      {error && <p className="mt-2 text-xs text-red-600 dark:text-red-400">{error}</p>}

      <div className="mt-2 flex items-center gap-2">
        <label className="sr-only" htmlFor="claude-bridge-url">
          {t("claudeBridgeUrl")}
        </label>
        <input
          id="claude-bridge-url"
          value={url}
          placeholder={DEFAULT_BRIDGE_URL}
          onChange={(e) => setUrl(e.target.value)}
          className={input}
        />
        <button type="button" onClick={saveUrl} className={cardBtn}>
          {t("claudeBridgeCheck")}
        </button>
      </div>
    </SourceCard>
  );
}
