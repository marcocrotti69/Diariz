# Claude Code bridge

Lets a Diariz recording's **Claude Code** menu run actions (e.g. meeting minutes) on this computer's Claude Code.
Setup, actions, security and troubleshooting: [docs/Claude_Code_Bridge.md](../../docs/Claude_Code_Bridge.md).

| File | What it is |
| :--- | :--- |
| `ClaudeBridge.ps1` | The bridge: HTTP on `127.0.0.1:27321` (or this PC's `port` in `bridge.local.json`), starts `claude -p` per request |
| `ClaudeBridge.Core.psm1` | Its rules (origin, host, action, prompt, flags, job state), tested in `tests/` |
| `bridge.json` | Port, allowed Diariz origins, allowed Claude Code tools, timeout, the team's actions |
| `%LOCALAPPDATA%\DiarizClaudeBridge\bridge.local.json` | This user's personal actions (outside the repo; managed from Preferences > Integrations), and optionally this PC's own `port` |
| `Install-ClaudeBridge.ps1` | Start with Windows and start now; `-Remove` to undo |

Install: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\claude-bridge\Install-ClaudeBridge.ps1`
