import { useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { claudeBridge, getBridgeUrl, setBridgeUrl, DEFAULT_BRIDGE_URL } from "../../lib/claudeBridge";
import { CodeIcon } from "../icons";
import HelpButton from "../HelpButton";
import SourceCard, { cardBtn } from "../SourceCard";

const TINT = "#c2410c";
const TINT_DARK = "#fdba74";

/// Preferences -> Integrations: is the Diariz -> Claude Code bridge running on THIS computer? The bridge
/// (tools/claude-bridge) lets the "Claude Code" menu of a recording run an action - e.g. meeting minutes - on the
/// user's own Claude Code. It is per machine, so the card checks this browser's machine, and its address is kept
/// in this browser only.
export default function ClaudeCodeBridgeCard() {
  const { t } = useTranslation("account");
  const qc = useQueryClient();
  const [url, setUrl] = useState(getBridgeUrl());
  const { data, isError, isPending } = useQuery({
    queryKey: ["claude-bridge-health"],
    queryFn: claudeBridge.health,
    retry: false,
  });
  const running = !!data?.ok && !isError;

  function save() {
    setBridgeUrl(url);
    setUrl(getBridgeUrl());
    void qc.invalidateQueries({ queryKey: ["claude-bridge-health"] });
  }

  return (
    <SourceCard
      name={t("claudeBridgeName")}
      meta={t("claudeBridgeMeta")}
      tint={TINT}
      tintDark={TINT_DARK}
      glyph={CodeIcon}
      status={running ? t("claudeBridgeRunning") : undefined}
      help={<HelpButton topic="claude-code-menu" className="ml-1" />}
    >
      {isPending ? null : running ? (
        <p className="text-xs text-gray-600 dark:text-gray-300">
          {t("claudeBridgeActions", { actions: data!.actions.map((a) => a.label).join(", ") || "-" })}
        </p>
      ) : (
        <p className="text-xs text-gray-600 dark:text-gray-300">
          {t("claudeBridgeNotRunning")}{" "}
          <code className="rounded bg-gray-100 px-1 dark:bg-gray-800">tools\claude-bridge\Install-ClaudeBridge.ps1</code>
        </p>
      )}
      <div className="mt-2 flex items-center gap-2">
        <label className="sr-only" htmlFor="claude-bridge-url">
          {t("claudeBridgeUrl")}
        </label>
        <input
          id="claude-bridge-url"
          value={url}
          placeholder={DEFAULT_BRIDGE_URL}
          onChange={(e) => setUrl(e.target.value)}
          className="min-w-0 flex-1 rounded border px-2 py-1 text-xs dark:border-gray-700 dark:bg-gray-800 dark:text-gray-200"
        />
        <button type="button" onClick={save} className={cardBtn}>
          {t("claudeBridgeCheck")}
        </button>
      </div>
    </SourceCard>
  );
}
