import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import ClaudeCodeBridgeCard from "./ClaudeCodeBridgeCard";

function renderCard() {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ClaudeCodeBridgeCard />
    </QueryClientProvider>,
  );
}

const json = (body: unknown, status = 200) =>
  Promise.resolve(new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } }));

// The card answers "can this PC run Claude Code from Diariz?" - the bridge is per machine, so is this card - and
// manages this user's personal actions (kept on the PC, outside the repository), next to the team's.
describe("ClaudeCodeBridgeCard", () => {
  let fetchMock: ReturnType<typeof vi.fn>;
  let personal: { id: string; label: string; prompt: string }[];
  beforeEach(() => {
    personal = [];
    fetchMock = vi.fn((url: string, init?: RequestInit) => {
      if (url.endsWith("/health"))
        return json({
          ok: true,
          version: "1.1",
          actions: [
            { id: "verbale-kickoff", label: "Verbale kickoff", personal: false },
            ...personal.map((a) => ({ id: a.id, label: a.label, personal: true })),
          ],
        });
      if (url.endsWith("/actions/personal") && init?.method === "PUT") {
        personal = JSON.parse(String(init.body)).actions;
        return json({ actions: personal });
      }
      if (url.endsWith("/actions/personal")) return json({ actions: personal });
      throw new Error(`unexpected ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);
  });
  afterEach(() => vi.unstubAllGlobals());

  it("shows the bridge as running, with the team's actions", async () => {
    renderCard();
    expect(await screen.findByText(/running on this pc/i)).toBeTruthy();
    expect(screen.getByText("Verbale kickoff")).toBeTruthy();
  });

  it("explains how to set it up when nothing answers", async () => {
    fetchMock.mockImplementation(() => Promise.reject(new TypeError("Failed to fetch")));
    renderCard();
    expect(await screen.findByText(/not running on this pc/i)).toBeTruthy();
    expect(screen.getByText(/Install-ClaudeBridge\.ps1/)).toBeTruthy();
  });

  it("adds a personal action from a name and a skill, with the instruction filled in", async () => {
    renderCard();
    fireEvent.click(await screen.findByRole("button", { name: /add a personal action/i }));
    fireEvent.change(screen.getByLabelText(/name in the menu/i), { target: { value: "Recap mail" } });
    fireEvent.change(screen.getByLabelText(/^skill$/i), { target: { value: "recap-mail" } });
    const prompt = screen.getByLabelText(/instruction for claude code/i) as HTMLTextAreaElement;
    expect(prompt.value).toContain("recap-mail");
    expect(prompt.value).toContain("{recordingId}");
    fireEvent.click(screen.getByRole("button", { name: /^save action$/i }));

    await waitFor(() => expect(personal).toHaveLength(1));
    expect(personal[0]).toMatchObject({ id: "recap-mail", label: "Recap mail" });
    expect(await screen.findByText("Recap mail")).toBeTruthy();
  });

  it("removes a personal action, never a team one", async () => {
    personal = [{ id: "recap-mail", label: "Recap mail", prompt: "x {recordingId}" }];
    renderCard();
    expect(await screen.findByText("Recap mail")).toBeTruthy();
    expect(screen.getAllByRole("button", { name: /^remove/i })).toHaveLength(1);
    fireEvent.click(screen.getByRole("button", { name: /^remove recap mail$/i }));
    await waitFor(() => expect(personal).toHaveLength(0));
  });
});
