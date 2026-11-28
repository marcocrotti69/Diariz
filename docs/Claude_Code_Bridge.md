# Claude Code bridge (run actions on your own Claude Code from Diariz)

A recording's **Claude Code** menu runs an action - for example writing the meeting minutes from the transcript
and the attached notes - on the **Claude Code installed on your computer**, on your own Claude subscription. No
API key and no per-use cost in Diariz. Claude Code reads the recording over Diariz's MCP server and saves its
document back onto the recording as a Markdown attachment, which you open, edit or download like any other.

The piece in the middle is a small **bridge** on each computer ([tools/claude-bridge](../tools/claude-bridge)): a
PowerShell script listening on `127.0.0.1:47321` that receives "run action X on recording Y" from the Diariz page
in your browser and starts `claude -p`. Each computer that wants the menu needs its own bridge.

## Set it up (once per computer)

1. **Claude Code** installed and logged in (`claude --version`).
2. **Connect Claude Code to Diariz**: Diariz > Preferences > Integrations > *MCP access* > **New token**, then run
   the command it shows in your own terminal, adding `--scope user` so every folder sees it:
   `claude mcp add --transport http diariz http://localhost:8081/mcp --header "Authorization: Bearer dz_mcp_..." --scope user`.
   Check with `claude mcp list` (`diariz ... Connected`).
3. **The skills** the actions use must be available to Claude Code (e.g. `verbale-kickoff`, from the team skills).
4. **Install the bridge** from the repository folder:
   `powershell -NoProfile -ExecutionPolicy Bypass -File tools\claude-bridge\Install-ClaudeBridge.ps1`
   It creates a shortcut in your Startup folder (it starts with Windows, hidden) and starts it now. No
   administrator rights; the system execution policy is not changed. `-Remove` takes it out again.
5. In Diariz, Preferences > Integrations > **Claude Code on this PC** should say *Running on this PC*. Open a
   recording: the **Claude Code** menu sits next to *Regenerate AI*.

## Actions

The menu lists the actions in `tools/claude-bridge/bridge.json`. Each has an `id`, a `label` (the menu entry) and
a `prompt`, where `{recordingId}` is replaced by the recording's id. The default action is **Verbale kickoff**
(the `verbale-kickoff` skill: reads transcript and attachments from Diariz, saves the minutes back, no local
files). Add an action by adding an entry and restarting the bridge (run the installer again).

`allowedTools` lists what Claude Code may use in these runs - by default only the Diariz MCP tools and `Skill`.
Anything else (shell commands, writing files) is refused, because a headless run has nobody to approve it.
`timeoutMinutes` (default 30) stops a run that hangs.

## Security

- Listens on `127.0.0.1` only: nothing outside the computer can reach it.
- Accepts requests only from the Diariz origins in `allowedOrigins` (default `http://localhost:8081`) and only with a
  loopback `Host` header, so another website open in the browser cannot trigger it (including via DNS
  rebinding).
- A request carries only an action id (must be configured) and a recording id (must be a GUID). That id is the
  only value that reaches the prompt; the prompt goes to Claude Code on standard input, never on a command line.
- The bridge never sees meeting content: Claude Code reads and writes Diariz itself, with your MCP token.
- Each run's prompt and Claude Code's reply are kept for a week under `%LOCALAPPDATA%\DiarizClaudeBridge\jobs`
  for troubleshooting; the log is `%LOCALAPPDATA%\DiarizClaudeBridge\bridge.log`.

## Troubleshooting

- *The menu does not appear*: the card in Preferences > Integrations says whether the bridge answers. Start it
  with the installer, or check the log. If your Diariz is not at `http://localhost:8081`, add its address to
  `allowedOrigins`.
- *The run fails*: the message under the menu is Claude Code's own output. "MCP server not connected" means step 2;
  an unknown skill means step 3.
- Tests for the bridge's rules: `powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-Pester tools\claude-bridge\tests"`.
