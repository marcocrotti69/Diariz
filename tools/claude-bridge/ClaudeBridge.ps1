<#
.SYNOPSIS
  Diariz -> Claude Code bridge: lets the "Claude Code" menu of a Diariz recording run an action (e.g. meeting
  minutes) on THIS computer's Claude Code, on the user's own subscription.

.DESCRIPTION
  Listens on 127.0.0.1 only. Accepts requests only from the Diariz origins listed in bridge.json (and only with a
  loopback Host header). An action is a prompt template from bridge.json; the request supplies only the action id
  and the recording id (a GUID). Claude Code runs headless (`claude -p`) with only the tools listed in
  `allowedTools` - by default the Diariz MCP tools and skills: no shell, no file writes. The result is saved into
  Diariz by Claude Code itself (save_markdown_attachment), so the bridge never handles meeting content.

  Endpoints:  GET /health          -> { ok, version, actions: [{ id, label }] }
              POST /run            <- { action, recordingId }  -> { id }
              GET /jobs/{id}       -> { id, state: running|done|failed, output }

  Start:  powershell -NoProfile -ExecutionPolicy Bypass -File ClaudeBridge.ps1   (Install-ClaudeBridge.ps1 sets
  this up to start with Windows). Windows PowerShell 5.1 compatible.
#>
param([string]$ConfigPath = (Join-Path $PSScriptRoot 'bridge.json'))

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'ClaudeBridge.Core.psm1') -Force

$BridgeVersion = '1.0'
$config = [IO.File]::ReadAllText($ConfigPath, [Text.Encoding]::UTF8) | ConvertFrom-Json
$port = [int]$config.port
$timeoutMinutes = if ($config.timeoutMinutes) { [int]$config.timeoutMinutes } else { 30 }

$home_ = Join-Path $env:LOCALAPPDATA 'DiarizClaudeBridge'
$jobsDir = Join-Path $home_ 'jobs'
New-Item -ItemType Directory -Force -Path $jobsDir | Out-Null
$logPath = Join-Path $home_ 'bridge.log'
$utf8 = New-Object Text.UTF8Encoding($false)

function Write-BridgeLog([string]$message) {
    [IO.File]::AppendAllText($logPath, ("{0:yyyy-MM-dd HH:mm:ss} {1}`r`n" -f (Get-Date), $message), $utf8)
}

# Old job folders (prompt + Claude Code's reply) are kept a week for troubleshooting, then removed.
Get-ChildItem $jobsDir -Directory | Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-7) } |
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

$claude = (Get-Command claude -ErrorAction SilentlyContinue).Source
if (-not $claude) { Write-BridgeLog 'Claude Code (claude) not found on PATH - exiting.'; throw 'claude not found on PATH' }

$jobs = @{}

function Read-SharedText([string]$path) {
    if (-not (Test-Path $path)) { return '' }
    $fs = [IO.File]::Open($path, 'Open', 'Read', 'ReadWrite')
    try { (New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)).ReadToEnd() } finally { $fs.Dispose() }
}

function Send-Json($ctx, [int]$status, $body, [string]$origin) {
    $res = $ctx.Response
    $res.StatusCode = $status
    if ($origin) {
        $res.Headers['Access-Control-Allow-Origin'] = $origin
        $res.Headers['Vary'] = 'Origin'
    }
    $res.ContentType = 'application/json; charset=utf-8'
    $bytes = $utf8.GetBytes((ConvertTo-Json $body -Depth 5 -Compress))
    $res.ContentLength64 = $bytes.Length
    $res.OutputStream.Write($bytes, 0, $bytes.Length)
    $res.Close()
}

function Get-JobView($job) {
    $p = $job.Process
    if (-not $p.HasExited -and ((Get-Date) - $job.Started).TotalMinutes -gt $timeoutMinutes) {
        try { $p.Kill() } catch { }
        $p.WaitForExit(5000) | Out-Null
        $job.TimedOut = $true
        Write-BridgeLog "job $($job.Id) stopped after $timeoutMinutes minutes"
    }
    $exit = if ($p.HasExited) { $p.ExitCode } else { $null }
    $state = Get-BridgeJobState -HasExited $p.HasExited -ExitCode $exit -TimedOut ([bool]$job.TimedOut)
    $output = ''
    if ($state -ne 'running') {
        $output = (Read-SharedText (Join-Path $job.Dir 'out.txt')).Trim()
        if ($state -eq 'failed') {
            $err = (Read-SharedText (Join-Path $job.Dir 'err.txt')).Trim()
            if ($job.TimedOut) { $err = "Stopped after $timeoutMinutes minutes. $err" }
            if ($err) { $output = ($output + "`n" + $err).Trim() }
        }
        if ($output.Length -gt 4000) { $output = $output.Substring($output.Length - 4000) }
    }
    return [ordered]@{ id = $job.Id; state = $state; output = $output }
}

function Start-BridgeJob($action, [string]$recordingId) {
    $prompt = New-BridgePrompt -Action $action -RecordingId $recordingId
    $id = [guid]::NewGuid().ToString('N').Substring(0, 12)
    $dir = Join-Path $jobsDir ("{0:yyyyMMdd-HHmmss}-{1}" -f (Get-Date), $id)
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $promptPath = Join-Path $dir 'prompt.txt'
    [IO.File]::WriteAllText($promptPath, $prompt, $utf8)
    # The prompt goes in on standard input; the flags are fixed (no spaces, nothing from the request).
    $p = Start-Process -FilePath $claude -ArgumentList (Get-ClaudeArguments -Config $config) `
        -RedirectStandardInput $promptPath -RedirectStandardOutput (Join-Path $dir 'out.txt') `
        -RedirectStandardError (Join-Path $dir 'err.txt') -WorkingDirectory $dir -NoNewWindow -PassThru
    # Take the process handle NOW: a Start-Process -PassThru object that never opened its handle reports an empty
    # ExitCode once the process has exited, so a successful run would read as failed.
    $null = $p.Handle
    $jobs[$id] = @{ Id = $id; Process = $p; Started = Get-Date; Dir = $dir; TimedOut = $false }
    Write-BridgeLog "job $id started: action $($action.id), recording $recordingId"
    return $id
}

$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add("http://127.0.0.1:$port/")
$listener.Prefixes.Add("http://localhost:$port/")
try { $listener.Start() } catch { Write-BridgeLog "cannot listen on port ${port}: $($_.Exception.Message)"; throw }
Write-BridgeLog "bridge $BridgeVersion listening on 127.0.0.1:$port, claude at $claude"

while ($listener.IsListening) {
    $ctx = $listener.GetContext()
    $req = $ctx.Request
    $origin = $req.Headers['Origin']
    try {
        if (-not (Test-BridgeHost -HostHeader $req.Headers['Host'] -Port $port) -or
            -not (Test-BridgeOrigin -Origin $origin -Config $config)) {
            Send-Json $ctx 403 @{ error = 'forbidden' } $null
            continue
        }
        $path = $req.Url.AbsolutePath.TrimEnd('/')
        if ($req.HttpMethod -eq 'OPTIONS') {
            $ctx.Response.Headers['Access-Control-Allow-Methods'] = 'GET, POST'
            $ctx.Response.Headers['Access-Control-Allow-Headers'] = 'Content-Type'
            $ctx.Response.Headers['Access-Control-Allow-Private-Network'] = 'true'
            $ctx.Response.Headers['Access-Control-Max-Age'] = '600'
            Send-Json $ctx 200 @{} $origin
        }
        elseif ($req.HttpMethod -eq 'GET' -and $path -eq '/health') {
            $actions = @($config.actions | ForEach-Object { [ordered]@{ id = $_.id; label = $_.label } })
            Send-Json $ctx 200 ([ordered]@{ ok = $true; version = $BridgeVersion; actions = $actions }) $origin
        }
        elseif ($req.HttpMethod -eq 'POST' -and $path -eq '/run') {
            $raw = (New-Object IO.StreamReader($req.InputStream, [Text.Encoding]::UTF8)).ReadToEnd()
            $body = $raw | ConvertFrom-Json
            $action = Resolve-BridgeAction -Id ([string]$body.action) -Config $config
            if (-not $action) { Send-Json $ctx 404 @{ error = 'unknown action' } $origin; continue }
            $guid = [guid]::Empty
            if (-not [guid]::TryParse([string]$body.recordingId, [ref]$guid)) {
                Send-Json $ctx 400 @{ error = 'recordingId is not a valid id' } $origin; continue
            }
            $id = Start-BridgeJob $action $guid.ToString()
            Send-Json $ctx 202 @{ id = $id } $origin
        }
        elseif ($req.HttpMethod -eq 'GET' -and $path -like '/jobs/*') {
            $id = $path.Substring(6)
            if (-not $jobs.ContainsKey($id)) { Send-Json $ctx 404 @{ error = 'unknown job' } $origin; continue }
            Send-Json $ctx 200 (Get-JobView $jobs[$id]) $origin
        }
        else {
            Send-Json $ctx 404 @{ error = 'not found' } $origin
        }
    }
    catch {
        Write-BridgeLog "error: $($_.Exception.Message)"
        try { Send-Json $ctx 500 @{ error = 'bridge error' } $origin } catch { }
    }
}
