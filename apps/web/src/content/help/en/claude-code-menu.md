---
title: Minutes with your own Claude Code
summary: The Claude Code menu on a recording runs an action, such as the meeting minutes, on the Claude Code installed on your computer. The result comes back as a Markdown attachment you can download.
group: advanced
order: 55
---

The **Claude Code** menu on a recording runs an action on the **Claude Code installed on your own
computer**, on your own Claude subscription. The first action is **Verbale kickoff**: Claude Code reads the
transcript and the files attached to the meeting, writes the minutes, and saves them on the recording as a
Markdown attachment. Diariz needs no AI key for it and there is no per-use cost.

The menu sits next to **Regenerate AI...** on a recording you own that has a transcript. It only appears on a
computer where the Claude Code bridge is running - everywhere else, Diariz looks exactly as before.

## Setting it up (once per computer)

1. **Install Claude Code** and sign in. In a terminal, `claude --version` should answer.
2. **Connect it to Diariz.** In **Preferences > Integrations**, in the **MCP access** card, press **New token**
   and run the command it shows in your own terminal, adding `--scope user` at the end so Claude Code sees
   Diariz from any folder. `claude mcp list` should then show `diariz ... Connected`. See
   [Connecting Claude (MCP)](/help/claude-mcp-setup).
3. **Make the skills available** that the actions use - for the minutes, the `verbale-kickoff` skill.
4. **Install the bridge**, a small program that receives the menu's request and starts Claude Code. From the
   Diariz folder:

   ```
   powershell -NoProfile -ExecutionPolicy Bypass -File tools\claude-bridge\Install-ClaudeBridge.ps1
   ```

   It starts now and with Windows from then on. It needs no administrator rights. To remove it, run the same
   command with `-Remove` at the end.
5. **Check it.** **Preferences > Integrations > Claude Code on this PC** says *Running on this PC* and lists
   the actions.

## Using it

Open the recording, press **Claude Code** and choose the action. The button shows that Claude Code is working;
the minutes usually take a few minutes. When it is done, the line under the button says the result was saved,
and the new `.md` file is on the recording's **Attachments** tab. Press **Download** to save it, or **Edit** to
change it in Diariz.

Each run adds a new attachment rather than replacing the last one, so remove the ones you no longer need.

To have the minutes use your notes, attach them to the recording first: a Markdown or text file, a Word
document, a PDF, a spreadsheet or an email all work.

## What it can and cannot do

Claude Code runs without a window, and the bridge lets it use **only** Diariz's tools and your skills: it can
read the recording and save a document on it, but it cannot run commands or write files on your computer.
The bridge only answers this computer, and only the Diariz page. A run that takes more than 30 minutes is
stopped.

## The actions in the menu

The menu lists the actions configured in the bridge, in `tools\claude-bridge\bridge.json` on each computer:
each has a name for the menu and the instruction given to Claude Code. To add one, add an entry and run the
installer again. Your administrator may have set up more than one.

## If it does not work

- **No Claude Code menu:** the bridge is not running on this computer. Check the card in Preferences >
  Integrations, and run the installer again.
- **"did not complete", with a message under it:** that message is Claude Code's own. "MCP server not
  connected" means step 2; an unknown skill means step 3.
- The bridge keeps a log in `%LOCALAPPDATA%\DiarizClaudeBridge\bridge.log`.
