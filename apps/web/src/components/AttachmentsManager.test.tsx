import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { describe, it, expect, vi, beforeEach } from "vitest";

vi.mock("../lib/api", () => ({
  api: {
    addFileAttachment: vi.fn().mockResolvedValue(undefined),
    addUrlAttachment: vi.fn().mockResolvedValue(undefined),
    renameAttachment: vi.fn().mockResolvedValue(undefined),
    deleteAttachment: vi.fn().mockResolvedValue(undefined),
    attachmentContentUrl: (rec: string, id: string) => `/api/recordings/${rec}/attachments/${id}/content?access_token=t`,
  },
  apiErrorMessage: (e: unknown, fallback: string) => fallback ?? String(e),
}));

import { api } from "../lib/api";
import AttachmentsManager from "./AttachmentsManager";
import type { Attachment } from "../lib/types";

const file = (over: Partial<Attachment> = {}): Attachment => ({
  id: "a1", kind: "File", name: "notes.pdf", contentType: "application/pdf", sizeBytes: 100, url: null, ordinal: 0, ...over,
});

describe("AttachmentsManager", () => {
  beforeEach(() => vi.clearAllMocks());

  it("adds a URL attachment and fires onChange", async () => {
    const onChange = vi.fn();
    render(<AttachmentsManager recordingId="rec1" attachments={[]} onChange={onChange} />);
    fireEvent.change(screen.getByPlaceholderText(/https/i), { target: { value: "https://x.test/spec" } });
    fireEvent.change(screen.getByPlaceholderText(/link text/i), { target: { value: "Spec" } });
    fireEvent.click(screen.getByRole("button", { name: /add url/i }));
    await waitFor(() => expect(api.addUrlAttachment).toHaveBeenCalledWith("rec1", "https://x.test/spec", "Spec"));
    await waitFor(() => expect(onChange).toHaveBeenCalled());
  });

  it("renames an attachment on blur when changed", async () => {
    render(<AttachmentsManager recordingId="rec1" attachments={[file()]} onChange={vi.fn()} />);
    const name = screen.getByLabelText("Name") as HTMLInputElement;
    fireEvent.blur(name, { target: { value: "renamed.pdf" } });
    await waitFor(() => expect(api.renameAttachment).toHaveBeenCalledWith("rec1", "a1", "renamed.pdf"));
  });

  it("deletes an attachment after confirmation", async () => {
    vi.spyOn(window, "confirm").mockReturnValue(true);
    render(<AttachmentsManager recordingId="rec1" attachments={[file()]} onChange={vi.fn()} />);
    fireEvent.click(screen.getByRole("button", { name: /remove/i }));
    await waitFor(() => expect(api.deleteAttachment).toHaveBeenCalledWith("rec1", "a1"));
  });

  it("opens a file attachment via its content URL", () => {
    const open = vi.fn();
    vi.stubGlobal("open", open);
    render(<AttachmentsManager recordingId="rec1" attachments={[file()]} onChange={vi.fn()} />);
    fireEvent.click(screen.getByRole("button", { name: /^open$/i }));
    expect(open).toHaveBeenCalledWith("/api/recordings/rec1/attachments/a1/content?access_token=t", "_blank", "noopener");
  });

  // A Markdown attachment's row button edits it in place, so before this there was no way to get the .md file
  // itself (e.g. minutes Claude Code saved on the recording). Every file attachment can now be downloaded.
  it("offers a Download link with the file's name for a Markdown attachment", () => {
    const md = file({ id: "m1", name: "Verbale kickoff.md", contentType: "text/markdown" });
    render(<AttachmentsManager recordingId="rec1" attachments={[md]} onChange={vi.fn()} />);
    const link = screen.getByRole("link", { name: /download/i });
    expect(link.getAttribute("href")).toBe("/api/recordings/rec1/attachments/m1/content?access_token=t");
    expect(link.getAttribute("download")).toBe("Verbale kickoff.md");
    expect(screen.getByRole("button", { name: /^edit$/i })).toBeTruthy();
  });

  it("offers no Download link for a URL attachment", () => {
    const u = file({ id: "u1", kind: "Url", name: "Spec", url: "https://x.test", contentType: null, sizeBytes: 0 });
    render(<AttachmentsManager recordingId="rec1" attachments={[u]} onChange={vi.fn()} />);
    expect(screen.queryByRole("link", { name: /download/i })).toBeNull();
  });

  it("shows an empty state when there are no attachments", () => {
    render(<AttachmentsManager recordingId="rec1" attachments={[]} onChange={vi.fn()} />);
    expect(screen.getByText(/no attachments/i)).toBeTruthy();
  });
});
