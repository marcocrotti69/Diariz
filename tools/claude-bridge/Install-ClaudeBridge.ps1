<#
.SYNOPSIS
  Sets up the Diariz -> Claude Code bridge to start with Windows for the current user, and starts it now.
  -Remove takes it out again (stops it and deletes the shortcut).

.DESCRIPTION
  Creates "Diariz Claude Code bridge.lnk" in the user's Startup folder, running ClaudeBridge.ps1 hidden with a
  process-only execution policy bypass (the system policy is not changed). No administrator rights needed.
  Prerequisites: Claude Code installed and logged in, and the Diariz MCP server added to it
  (Diariz > Preferences > Integrations > MCP access > New token, then the `claude mcp add ... --scope user` line).
#>
param([switch]$Remove)

$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'ClaudeBridge.ps1'
$startup = [Environment]::GetFolderPath('Startup')
$link = Join-Path $startup 'Diariz Claude Code bridge.lnk'

function Stop-Bridge {
    Get-CimInstance Win32_Process -Filter "Name = 'powershell.exe'" |
        # "\ClaudeBridge.ps1" with its backslash, and never this process: "Install-ClaudeBridge.ps1" also contains
        # "ClaudeBridge.ps1", so a looser match made the installer stop itself before it started the bridge.
        Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -like '*\ClaudeBridge.ps1*' } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
}

if ($Remove) {
    Stop-Bridge
    if (Test-Path $link) { Remove-Item $link -Force }
    Write-Host 'Bridge removed: stopped, and it no longer starts with Windows.'
    return
}

if (-not (Get-Command claude -ErrorAction SilentlyContinue)) {
    throw 'Claude Code (claude) is not on PATH. Install it and log in first.'
}

$args_ = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$script`""
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut($link)
$lnk.TargetPath = (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe')
$lnk.Arguments = $args_
$lnk.WorkingDirectory = $PSScriptRoot
$lnk.WindowStyle = 7
$lnk.Description = 'Diariz -> Claude Code bridge (127.0.0.1:47321)'
$lnk.Save()

Stop-Bridge
Start-Process -FilePath $lnk.TargetPath -ArgumentList $args_ -WindowStyle Hidden
Write-Host "Bridge installed: it starts with Windows and is running now. Log: $env:LOCALAPPDATA\DiarizClaudeBridge\bridge.log"
