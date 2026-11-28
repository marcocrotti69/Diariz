import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import ClaudeCodeMenu from "./ClaudeCodeMenu";

const REC = "fed7ea29-5903-48d7-82ac-67449cfe966c";

function json(body: unknown, status = 200) {
  return Promise.resolve(new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } }));
}

function renderMenu(onSaved = vi.fn()) {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={qc}>
      <ClaudeCodeMenu recordingId={REC} onSaved={onSaved} pollMs={10} />
    </QueryClientProvider>,
  );
  return { onSaved };
}

// The bridge is a small service on the user's own PC that starts their Claude Code. The menu exists only when
// that service answers: on a PC without it, Diariz looks exactly as before.
describe("ClaudeCodeMenu", () => {
  let fetchMock: ReturnType<typeof vi.fn>;
  beforeEach(() => {
    fetchMock = vi.fn();
    vi.stubGlobal("fetch", fetchMock);
  });
  afterEach(() => vi.unstubAllGlobals());

  it("renders nothing when the bridge is not running on this PC", async () => {
    fetchMock.mockRejectedValue(new TypeError("Failed to fetch"));
    const { container } = render(
      <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
        <ClaudeCodeMenu recordingId={REC} onSaved={vi.fn()} />
      </QueryClientProvider>,
    );
    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    expect(container.textContent).toBe("");
  });

  it("lists the bridge's actions and runs one on this recording, then refreshes the attachments", async () => {
    fetchMock.mockImplementation((url: string, init?: RequestInit) => {
      if (url.endsWith("/health")) return json({ ok: true, version: "1.0", actions: [{ id: "verbale-kickoff", label: "Verbale kickoff" }] });
      if (url.endsWith("/run")) return json({ id: "job1" }, 202);
      if (url.endsWith("/jobs/job1")) return json({ id: "job1", state: "done", output: "Verbale kickoff coro-epipoli.md" });
      throw new Error(`unexpected ${url} ${init?.method}`);
    });
    const { onSaved } = renderMenu();

    fireEvent.click(await screen.findByRole("button", { name: /claude code/i }));
    fireEvent.click(await screen.findByRole("menuitem", { name: "Verbale kickoff" }));

    await waitFor(() => expect(onSaved).toHaveBeenCalled());
    const run = fetchMock.mock.calls.find(([u]) => String(u).endsWith("/run"))!;
    expect(JSON.parse(String((run[1] as RequestInit).body))).toEqual({ action: "verbale-kickoff", recordingId: REC });
    expect(await screen.findByText(/saved in the attachments/i)).toBeTruthy();
  });

  it("shows Claude Code's message when the run fails", async () => {
    fetchMock.mockImplementation((url: string) => {
      if (url.endsWith("/health")) return json({ ok: true, version: "1.0", actions: [{ id: "verbale-kickoff", label: "Verbale kickoff" }] });
      if (url.endsWith("/run")) return json({ id: "job2" }, 202);
      return json({ id: "job2", state: "failed", output: "MCP server diariz is not connected" });
    });
    const { onSaved } = renderMenu();

    fireEvent.click(await screen.findByRole("button", { name: /claude code/i }));
    fireEvent.click(await screen.findByRole("menuitem", { name: "Verbale kickoff" }));

    expect(await screen.findByText(/MCP server diariz is not connected/)).toBeTruthy();
    expect(onSaved).not.toHaveBeenCalled();
  });
});
