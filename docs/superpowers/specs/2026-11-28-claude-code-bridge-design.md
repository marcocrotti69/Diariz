# Claude Code menu on a recording, through a local bridge

Date: 2026-11-28 · Fork PR #12 · Release 0.284.0

## Problem
Phase 1 (PR #11) let the user's Claude Code write meeting minutes from a recording's transcript and attachments
over MCP and save them back into Diariz. It still had to be started from Claude Code. The goal is a button in
Diariz: open the recording, choose "Verbale kickoff", get the `.md` attachment - on the user's own Claude Code
subscription (an Anthropic API key was ruled out for cost). Diariz runs in Docker and in the browser; Claude Code
is installed on each user's PC, so something on the PC has to start it.

## Decision
- **Bridge on each PC** (`tools/claude-bridge`): a Windows PowerShell 5.1 script (present on every Windows PC,
  nothing to install) with `System.Net.HttpListener` on `127.0.0.1:47321`, started with Windows by a Startup
  shortcut (`Install-ClaudeBridge.ps1`, no admin rights, process-only execution-policy bypass).
  `GET /health` lists the actions, `POST /run {action, recordingId}` starts `claude -p` and returns a job id,
  `GET /jobs/{id}` reports `running|done|failed` with Claude Code's output.
- **Actions are configured on the PC** (`bridge.json`: id, label, prompt with `{recordingId}`), so the menu can
  grow (verbale generico, follow-up...) without a Diariz release. Default: `verbale-kickoff`.
- **Headless and least privilege:** `claude -p --output-format text --allowedTools <list>`, default list = the Diariz
  MCP tools + `Skill`. A headless run cannot approve anything else, so no shell and no file writes. The prompt
  goes in on standard input; the flags are fixed. Timeout (default 30 min) kills a hung run.
- **Request hardening:** loopback bind; `Origin` must be a configured Diariz origin and `Host` a loopback name on the
  port (DNS rebinding); action id must exist; recording id must be a GUID and is the only request value that reaches
  the prompt. CORS answers only the allowed origin.
- **The bridge never touches meeting content:** Claude Code reads and writes Diariz with the user's MCP token.
- **Web:** `ClaudeCodeMenu` next to *Regenerate AI* (owner, transcript present) appears only when `/health` answers;
  runs the chosen action, polls the job, refreshes the attachments when done, shows Claude Code's message when it
  fails. Preferences > Integrations > *Claude Code on this PC* shows whether this machine's bridge answers. The
  bridge address is per machine, so it is kept in the browser's localStorage, not in account settings.
- No server/API change.

## Alternatives rejected
Anthropic API from the server (cost); the Electron desktop app as host (the team uses the browser); a custom URL
protocol (`diariz-claude://`, no feedback on completion, a browser prompt each time).

## Tests
Pester (`tools/claude-bridge/tests`): origin, host, action lookup, prompt (GUID only), flags, job state. Vitest:
`ClaudeCodeMenu` (hidden without bridge, runs an action and refreshes attachments, shows a failure),
`ClaudeCodeBridgeCard` (running / not running). Manual: endpoints and refusals checked with curl against a running
bridge (no origin, other origin, rebinding host, bad id, unknown action).

## Addendum (0.285.0, fork PR #15): personal actions
Team actions stay in `bridge.json` (versioned). Each user can also have personal actions, kept by the bridge in
`%LOCALAPPDATA%\DiarizClaudeBridge\bridge.local.json` (outside the repository, so updates never touch them) and
managed from the *Claude Code on this PC* card: name + skill, prompt generated from the team template and
editable. `GET`/`PUT /actions/personal`; `/health` marks each action `personal`. Rules (Pester-tested): id slug
(max 40), label 1-60, prompt <= 4000 chars and containing `{recordingId}`, at most 50; a personal id can never
shadow a team id; an invalid entry in a hand-edited file is dropped, not fatal. Editing from the page is within
the existing trust boundary: only the configured Diariz origin can call the bridge, and whatever a prompt says,
the run can only use the allowed tools (Diariz MCP + Skill).
