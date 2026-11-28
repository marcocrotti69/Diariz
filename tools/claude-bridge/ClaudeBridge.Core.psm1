# Pure rules of the Claude Code bridge, kept apart from the HTTP loop so they can be tested with Pester.
# Windows PowerShell 5.1 compatible (the version every Windows PC has).

function Test-BridgeOrigin {
    <# True when the request comes from a Diariz page this bridge trusts. A request without an Origin header did not
       come from a browser page at all, so it is refused too. #>
    param([string]$Origin, $Config)
    if ([string]::IsNullOrWhiteSpace($Origin)) { return $false }
    $o = $Origin.Trim().TrimEnd('/').ToLowerInvariant()
    foreach ($allowed in @($Config.allowedOrigins)) {
        if ($o -eq ([string]$allowed).Trim().TrimEnd('/').ToLowerInvariant()) { return $true }
    }
    return $false
}

function Test-BridgeHost {
    <# True when the Host header names this machine's loopback on the bridge port. A page on another name that
       resolves to 127.0.0.1 (DNS rebinding) sends its own name here and is refused. #>
    param([string]$HostHeader, [int]$Port)
    if ([string]::IsNullOrWhiteSpace($HostHeader)) { return $false }
    $h = $HostHeader.Trim().ToLowerInvariant()
    return ($h -eq "127.0.0.1:$Port") -or ($h -eq "localhost:$Port")
}

function Resolve-BridgeAction {
    <# The configured action with this id, or $null. Only configured actions can ever run. #>
    param([string]$Id, $Config)
    foreach ($a in @($Config.actions)) {
        if ($a.id -eq $Id) { return $a }
    }
    return $null
}

function New-BridgePrompt {
    <# The prompt sent to Claude Code: the action's template with {recordingId} filled in. The id must be a GUID -
       it is the only value from the request that reaches the prompt, so nothing else can be injected. #>
    param($Action, [string]$RecordingId)
    $guid = [guid]::Empty
    if (-not [guid]::TryParse($RecordingId, [ref]$guid)) { throw "recordingId is not a valid id." }
    return ([string]$Action.prompt).Replace('{recordingId}', $guid.ToString())
}

function Get-ClaudeArguments {
    <# Command-line flags for a headless run. The prompt itself goes in on standard input, so no request text is
       ever part of a command line. Only the configured tools are allowed: no shell, no file writes. #>
    param($Config)
    return @('-p', '--output-format', 'text', '--allowedTools', ((@($Config.allowedTools)) -join ','))
}

function Test-BridgeActionDefinition {
    <# The reason a (personal) action definition is not acceptable, or $null when it is. The id is a short slug
       (it goes in URLs and in the menu), the label a short name, and the prompt must name the recording with
       {recordingId} - an action that ignores the recording it was started on makes no sense - and stay bounded. #>
    param($Action)
    if ($null -eq $Action) { return 'missing action' }
    if (-not ([string]$Action.id -match '^[a-z0-9][a-z0-9-]{0,39}$')) { return 'id must be lowercase letters, digits and dashes (max 40)' }
    $label = ([string]$Action.label).Trim()
    if ($label.Length -eq 0 -or $label.Length -gt 60) { return 'label must be 1-60 characters' }
    $prompt = [string]$Action.prompt
    if ($prompt.Length -gt 4000) { return 'prompt must be at most 4000 characters' }
    if (-not $prompt.Contains('{recordingId}')) { return 'prompt must contain {recordingId}' }
    return $null
}

function Merge-BridgeActions {
    <# The menu: the team actions (bridge.json, versioned) first, then this user's personal ones
       (bridge.local.json). A personal action can never replace a team action with the same id, and an invalid one
       is dropped rather than breaking the menu. Each entry carries `personal`. #>
    param($Shared, $Personal)
    $out = New-Object System.Collections.ArrayList
    $ids = @{}
    foreach ($a in @($Shared)) {
        if ($null -eq $a) { continue }
        $ids[[string]$a.id] = $true
        [void]$out.Add([pscustomobject]@{ id = [string]$a.id; label = [string]$a.label; prompt = [string]$a.prompt; personal = $false })
    }
    foreach ($a in @($Personal)) {
        if ($null -eq $a) { continue }
        if ($ids.ContainsKey([string]$a.id)) { continue }
        if (Test-BridgeActionDefinition -Action $a) { continue }
        $ids[[string]$a.id] = $true
        [void]$out.Add([pscustomobject]@{ id = [string]$a.id; label = ([string]$a.label).Trim(); prompt = [string]$a.prompt; personal = $true })
    }
    return $out
}

function Resolve-BridgePort {
    <# The port to listen on: the one in this PC's bridge.local.json when it names a usable one, otherwise the
       team's from bridge.json. A PC needs its own when the default is taken there - for instance by WSL in
       mirrored networking mode, which reserves a block of ports that netstat does not show. #>
    param($Shared, $Local)
    $p = 0
    if ($null -ne $Local -and $null -ne $Local.port -and [int]::TryParse([string]$Local.port, [ref]$p) -and
        $p -ge 1024 -and $p -le 65535) { return $p }
    return [int]$Shared.port
}

function New-BridgeLocalConfig {
    <# What bridge.local.json holds after the personal actions are saved: the new actions, and this PC's port
       when one was set, so saving actions from Diariz never drops it. #>
    param($Existing, $Actions)
    $out = [ordered]@{}
    if ($null -ne $Existing -and $null -ne $Existing.port) { $out.port = $Existing.port }
    $out.actions = @($Actions)
    return $out
}

function Get-BridgeJobState {
    param([bool]$HasExited, $ExitCode, [bool]$TimedOut)
    if (-not $HasExited) { return 'running' }
    if ($TimedOut) { return 'failed' }
    if ($ExitCode -eq 0) { return 'done' }
    return 'failed'
}

Export-ModuleMember -Function Test-BridgeOrigin, Test-BridgeHost, Resolve-BridgeAction, New-BridgePrompt, Test-BridgeActionDefinition, Merge-BridgeActions,
    Get-ClaudeArguments, Get-BridgeJobState, Resolve-BridgePort, New-BridgeLocalConfig
