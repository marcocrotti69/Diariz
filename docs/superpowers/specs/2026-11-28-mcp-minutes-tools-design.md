# Minutes from a local Claude Code: MCP tools to read attachments and save a document

Date: 2026-11-28 · Fork PR #11 · Release 0.283.0

## Problem
The Filcronet workflow writes meeting minutes with Claude Code from two sources: the Diariz transcript and the
notes attached to the meeting. Diariz's MCP server already gives Claude Code the transcript, but it could not read
the attachments, and it could not put the finished document back: `add_as_attachment` is excluded from MCP
because it needs the in-chat selection (the client creates the attachment after asking the user). The minutes had
to be assembled by hand and stayed outside Diariz.

Using Claude through the Anthropic API from inside Diariz was considered and dropped for cost: the user already
has a Claude Code subscription on each machine.

## Decision
Two MCP tools, phase 1 of "minutes with the local Claude Code" (phase 2: a button in Diariz that starts the local
Claude Code through a small per-machine service, reusing these tools).

- **`get_attachments`** (read-only, also available to the in-app chat): the text of every attachment on one
  recording, in display order, each under `### <name>`, read through `IAttachmentTextResolver` (the chat's
  "include attachments"). Attachments that cannot be read are listed by name. `max_chars` (default 60,000, up to
  400,000) bounds the result.
- **`save_markdown_attachment`** (write, **MCP only**): saves Markdown onto one recording as a `.md` attachment. It
  writes through the new `IMarkdownAttachmentWriter`, extracted from `AttachmentsController.AddMarkdown` so the REST
  endpoint and the tool share size, quota, naming and ordinal rules. The target must resolve to exactly one of the
  user's recordings: `recording_id`, or a `recording` name matching one; several matches are refused with the
  candidates listed.
- `IChatTool.McpOnly` (default false): such a tool appears in MCP `tools/list` but never in the chat's active
  tools. The chat keeps `add_as_attachment`, where the user chooses the target; offering both would confuse the
  chat model. The per-tool switch in Preferences still governs it (an admin or user can turn it off).
- Owner scoping is unchanged: both tools resolve recordings with `RecordingArg` (`UserId == caller`).

## Tests
`McpAttachmentToolsTests`: attachments returned in order under their names; unreadable ones named; none; another
user's recording not readable. Save stores the blob and row with the `.md` name; finds by name; refuses an
ambiguous name; cannot write onto another user's recording; respects the quota; requires content. The writer is
in MCP but not in the chat's active tools. Existing `AttachmentsControllerTests` cover the refactored endpoint.
