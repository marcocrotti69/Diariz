import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";
import { DEFAULT_BRIDGE_URL } from "./claudeBridge";

describe("DEFAULT_BRIDGE_URL", () => {
  // The page and the bridge must agree on the port without anyone setting it; the bridge's own default lives in
  // tools/claude-bridge/bridge.json, so a change on one side alone would hide the menu on every PC.
  it("uses the port the bridge listens on by default", () => {
    const bridge = JSON.parse(
      readFileSync(resolve(__dirname, "../../../../tools/claude-bridge/bridge.json"), "utf8"),
    ) as { port: number };
    expect(new URL(DEFAULT_BRIDGE_URL).port).toBe(String(bridge.port));
  });
});
