import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import ClaudeCodeBridgeCard from "./ClaudeCodeBridgeCard";

function renderCard() {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ClaudeCodeBridgeCard />
    </QueryClientProvider>,
  );
}

// The card answers "can this PC run Claude Code from Diariz?" - the bridge is per machine, so is this card.
describe("ClaudeCodeBridgeCard", () => {
  let fetchMock: ReturnType<typeof vi.fn>;
  beforeEach(() => {
    fetchMock = vi.fn();
    vi.stubGlobal("fetch", fetchMock);
  });
  afterEach(() => vi.unstubAllGlobals());

  it("shows the bridge as running, with its actions", async () => {
    fetchMock.mockResolvedValue(
      new Response(JSON.stringify({ ok: true, version: "1.0", actions: [{ id: "verbale-kickoff", label: "Verbale kickoff" }] })),
    );
    renderCard();
    expect(await screen.findByText(/running on this pc/i)).toBeTruthy();
    expect(screen.getByText(/Verbale kickoff/)).toBeTruthy();
  });

  it("explains how to set it up when nothing answers", async () => {
    fetchMock.mockRejectedValue(new TypeError("Failed to fetch"));
    renderCard();
    expect(await screen.findByText(/not running on this pc/i)).toBeTruthy();
    expect(screen.getByText(/Install-ClaudeBridge\.ps1/)).toBeTruthy();
  });
});
