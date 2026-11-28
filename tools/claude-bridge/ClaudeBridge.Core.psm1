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

function Get-BridgeJobState {
    param([bool]$HasExited, $ExitCode, [bool]$TimedOut)
    if (-not $HasExited) { return 'running' }
    if ($TimedOut) { return 'failed' }
    if ($ExitCode -eq 0) { return 'done' }
    return 'failed'
}

Export-ModuleMember -Function Test-BridgeOrigin, Test-BridgeHost, Resolve-BridgeAction, New-BridgePrompt,
    Get-ClaudeArguments, Get-BridgeJobState
