<#
.SYNOPSIS
    What the scripts share that run the testing mod on the Torch dev server: preparing its
    test world and settings, starting, waiting for and ending it, and reading its logs.
    Besides, the handling of links to mod folders.

.DESCRIPTION
    Dot-sourced, after RunChecks.ps1 where the server is used. Only functions. They keep
    what they share in variables of the script that dot-sources them. Initialize-Server
    sets these and must be called first. The script itself has the parameters
    $TimeoutSeconds, how long Wait-Server waits for all sessions together, and $ShowServer:

        . .\tools\RunChecks.ps1
        . .\tools\DevServer.ps1
        Initialize-Server $ServerPath 'MOD_(CRITICAL_)?ERROR: Scrapyard'
        Copy-TestWorld
        Set-ServerWorld $world
        Start-Server
        $outcome = Wait-Server 'DONE'

    The scripts end only the server process they started, and one it started in its place.
#>

function Write-Step([string] $text) {
    Write-Host ''
    Write-Host "== $text" -ForegroundColor Cyan
}

function Exit-RunFailed([string] $why) {
    Write-Host ''
    Write-Host "RESULT: run failed: $why" -ForegroundColor Red
    exit 2
}

# The source the run is on, for whoever reads its output: the commit and the count of
# paths git reports as changed or new. Only printed; "unknown" when git can't tell.
function Write-Source {
    $repo = Split-Path -Parent $PSScriptRoot
    $ErrorActionPreference = 'Continue'
    $commit = 'unknown'
    $changed = 'unknown'
    try {
        $head = & git -C $repo rev-parse HEAD 2>$null
        if ($LASTEXITCODE -eq 0 -and $head) { $commit = "$head".Trim() }
        $status = @(& git -C $repo status --porcelain 2>$null)
        if ($LASTEXITCODE -eq 0) { $changed = $status.Count }
    } catch { }
    Write-Host "source: commit $commit, $changed paths changed or new (git status --porcelain)"
}

# Reads what was appended to a file after a given length, also while another process
# still has it open for writing.
function Read-FileFrom([string] $path, [long] $offset) {
    $stream = [System.IO.File]::Open($path, 'Open', 'Read', 'ReadWrite')
    try {
        if ($offset -gt $stream.Length) { $offset = 0 }
        $stream.Seek($offset, 'Begin') | Out-Null
        $reader = New-Object System.IO.StreamReader($stream)
        return $reader.ReadToEnd()
    } finally {
        $stream.Dispose()
    }
}

# Sets what the functions below read, and leaves nothing of an earlier run that could be
# read as this one's. Ends the script when the server can't be used or already runs.
# $serverPath: empty for the folder SY-Torch-DevServer next to this repository.
# $modErrors: the pattern of the game log's lines about mods that end a run. The game writes
# "MOD_ERROR: <mod>" or "MOD_CRITICAL_ERROR: <mod>" followed by the details.
function Initialize-Server([string] $serverPath, [string] $modErrors) {
    $repo = Split-Path -Parent $PSScriptRoot
    if (-not $serverPath) { $serverPath = Join-Path (Split-Path -Parent $repo) 'SY-Torch-DevServer' }
    $script:ServerPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($serverPath)
    $script:serverExe = Join-Path $script:ServerPath 'Torch.Server.exe'
    $script:instance = Join-Path $script:ServerPath 'Instance'
    $script:dedicatedConfig = Join-Path $script:instance 'SpaceEngineers-Dedicated.cfg'
    $script:logFolder = Join-Path $script:ServerPath 'Logs'
    $script:pluginFolder = Join-Path $repo 'plugins\ScrapyardTestHost\bin\x64\Debug\net48'
    $script:worldSource = Join-Path $repo 'tests\worlds\SYTest'
    $script:worldName = 'SYTest'
    $script:modErrorPattern = $modErrors
    # The game names a mod's storage folder after its script assembly: <mod>_<script folder>.
    $script:storageFolder = 'ScrapyardTests_ScrapyardTests'
    $script:storage = Join-Path $script:instance "Storage\$($script:storageFolder)"
    $script:resultFile = Join-Path $script:storage 'ScrapyardTestResults.txt'
    # What cases of the first session note for cases of the second.
    $script:notesFile = Join-Path $script:storage 'ScrapyardTestNotes.txt'
    # Tells the testing mod to run the cases for a damaged table.
    $script:damagedFile = Join-Path $script:storage 'ScrapyardTestDamaged.txt'
    # Tells it to check a content mod instead of running its cases.
    $script:requestFile = Join-Path $script:storage 'ScrapyardTestContent.txt'
    # The test host stops the server when this file is in the instance folder.
    $script:stopFile = Join-Path $script:instance 'ScrapyardStop.request'
    $script:stopSeconds = 60
    # It writes the logs out when this one is there, and deletes it then.
    $script:flushFile = Join-Path $script:instance 'ScrapyardFlush.request'
    $script:flushSeconds = 20
    $script:logsLost = $false
    $script:arguments = "-autostart -nogui -noupdate -testplugin `"$($script:pluginFolder)`""
    $script:windowStyle = if ($ShowServer) { 'Normal' } else { 'Hidden' }
    # Runs from the first start of the server on.
    $script:stopwatch = New-Object System.Diagnostics.Stopwatch
    $script:server = $null
    $script:sessions = 0
    $script:stops = 0

    if (-not (Test-Path -LiteralPath $script:serverExe -PathType Leaf)) { Exit-RunFailed "no Torch server at $($script:ServerPath)" }
    if (-not (Test-Path -LiteralPath $script:dedicatedConfig -PathType Leaf)) { Exit-RunFailed "no server settings at $($script:dedicatedConfig)" }
    if (-not (Test-Path -LiteralPath (Join-Path $script:pluginFolder 'ScrapyardTestHost.dll') -PathType Leaf)) { Exit-RunFailed "the test host plugin is not built at $($script:pluginFolder)" }

    # Any Torch server running from this folder is someone else's: leave it alone.
    $running = @(Get-Process -Name 'Torch.Server' -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -and ([System.IO.Path]::GetFullPath($_.Path) -eq [System.IO.Path]::GetFullPath($script:serverExe)) } catch { $true }
    })
    if ($running.Count -gt 0) { Exit-RunFailed "a server is already running from $($script:ServerPath) (process $($running[0].Id))" }

    # An old result must never be read as this run's, nor an old note as one of its first
    # session, and an old request would change what the testing mod runs or stop the server.
    foreach ($file in $script:resultFile, $script:notesFile, $script:damagedFile, $script:requestFile, $script:stopFile, $script:flushFile) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    }

    # The logs are appended to across runs; remember where this run starts.
    $script:logLengths = @{}
    if (Test-Path -LiteralPath $script:logFolder) {
        foreach ($filter in 'Keen-*.log', 'Torch-*.log') {
            Get-ChildItem -LiteralPath $script:logFolder -Filter $filter | ForEach-Object { $script:logLengths[$_.FullName] = $_.Length }
        }
    }
}

# Puts a fresh copy of the test world into the server's saves, so every run starts from the
# same state, and its path into $world. $mods: the folders of the mods it lists. None
# leaves the list as it is.
function Copy-TestWorld([string[]] $mods) {
    $saves = Join-Path $instance 'Saves'
    $script:world = Join-Path $saves $worldName
    if (-not (Test-Path -LiteralPath $saves -PathType Container)) { New-Item -ItemType Directory -Path $saves | Out-Null }
    if (Test-Path -LiteralPath $script:world) { Remove-Item -LiteralPath $script:world -Recurse -Force }
    Copy-Item -LiteralPath $worldSource -Destination $script:world -Recurse

    # No autosave during a run: nothing may write into the world while tests check it.
    foreach ($file in 'Sandbox_config.sbc', 'Sandbox.sbc') {
        $path = Join-Path $script:world $file
        $text = [System.IO.File]::ReadAllText($path)
        $text = $text -replace '<AutoSaveInMinutes>\d+</AutoSaveInMinutes>', '<AutoSaveInMinutes>0</AutoSaveInMinutes>'
        # World storage follows the session name. Keep it inside this run's fresh copy.
        if ([regex]::Matches($text, '<SessionName>SY Test</SessionName>').Count -ne 1) {
            Exit-RunFailed "unexpected template session name in $file"
        }
        $text = $text.Replace('<SessionName>SY Test</SessionName>', "<SessionName>$worldName</SessionName>")
        if ($mods) { $text = Set-WorldMods $text $mods }
        [System.IO.File]::WriteAllText($path, $text)
    }
}

# Tells the server which world to load.
function Set-ServerWorld([string] $world) {
    $config = [System.IO.File]::ReadAllText($dedicatedConfig)
    $loadWorld = "<LoadWorld>$([System.Security.SecurityElement]::Escape($world))</LoadWorld>"
    if ($config -match '<LoadWorld>[^<]*</LoadWorld>|<LoadWorld\s*/>') {
        $config = [regex]::Replace($config, '<LoadWorld>[^<]*</LoadWorld>|<LoadWorld\s*/>', { param($m) $loadWorld })
    } else {
        $config = $config -replace '</MyConfigDedicated>', "  $loadWorld`r`n</MyConfigDedicated>"
    }
    if ($config -match '<AutoRestartSave>[^<]*</AutoRestartSave>') {
        # The server saves at a stop only with this on.
        $config = $config -replace '<AutoRestartSave>[^<]*</AutoRestartSave>', '<AutoRestartSave>true</AutoRestartSave>'
    } else {
        $config = $config -replace '</MyConfigDedicated>', "  <AutoRestartSave>true</AutoRestartSave>`r`n</MyConfigDedicated>"
    }
    # Without this the server loads the world it ran last, whatever LoadWorld says.
    if ($config -match '<IgnoreLastSession>[^<]*</IgnoreLastSession>') {
        $config = $config -replace '<IgnoreLastSession>[^<]*</IgnoreLastSession>', '<IgnoreLastSession>true</IgnoreLastSession>'
    } else {
        $config = $config -replace '</MyConfigDedicated>', "  <IgnoreLastSession>true</IgnoreLastSession>`r`n</MyConfigDedicated>"
    }
    [System.IO.File]::WriteAllText($dedicatedConfig, $config)
}

# This run's part of the game log, or of Torch's own log for 'Torch'.
function Get-RunLog([string] $of = 'Keen') {
    $text = ''
    if (Test-Path -LiteralPath $logFolder) {
        Get-ChildItem -LiteralPath $logFolder -Filter "$of-*.log" | ForEach-Object {
            $from = 0
            if ($logLengths.ContainsKey($_.FullName)) { $from = $logLengths[$_.FullName] }
            $text += Read-FileFrom $_.FullName $from
        }
    }
    return $text
}

function Start-Server {
    $stopwatch.Start()
    $script:server = Start-Process -FilePath $serverExe -ArgumentList $arguments -WorkingDirectory $ServerPath -PassThru -WindowStyle $windowStyle
    $script:sessions++
    Write-Host ("started the server (process {0}), waiting up to {1:n0} s" -f $script:server.Id, ($TimeoutSeconds - $stopwatch.Elapsed.TotalSeconds))
}

# The result file's first line, which names the session that wrote it.
function Get-RunLine([string] $text) {
    return [regex]::Match($text, '^RUN [^\r\n]*').Value
}

# Ends the process this script started, and no other but one that Torch started in its place:
# when a world does not load, as with a definition file that is no XML, Torch starts itself
# again as a new process and exits. That one would run on unseen and refuse the next run.
function End-Server {
    if (-not $script:server.HasExited) {
        Stop-Process -Id $script:server.Id -Force
        $script:server.WaitForExit(30000) | Out-Null
    }
    $ended = @($script:server.Id)
    do {
        $next = @(Get-CimInstance Win32_Process -Filter "Name='Torch.Server.exe'" | Where-Object {
            $_.ExecutablePath -eq $serverExe -and $ended -contains $_.ParentProcessId -and $ended -notcontains $_.ProcessId
        })
        foreach ($process in $next) {
            Write-Host "Torch had started itself again (process $($process.ProcessId)): ended too"
            Stop-Process -Id $process.ProcessId -Force -ErrorAction SilentlyContinue
            Wait-Process -Id $process.ProcessId -Timeout 30 -ErrorAction SilentlyContinue
            $ended += $process.ProcessId
        }
    } while ($next.Count -gt 0)
}

# Has the test host write out what the logs still hold back, and waits until it did: it
# deletes the request then. Without it the last lines of a session whose process is ended,
# an error line among them, could be lost.
function Write-Logs {
    [System.IO.File]::WriteAllText($flushFile, '')
    $until = $stopwatch.Elapsed.TotalSeconds + $flushSeconds
    while ((Test-Path -LiteralPath $flushFile) -and -not $script:server.HasExited -and $stopwatch.Elapsed.TotalSeconds -lt $until) {
        Start-Sleep -Milliseconds 100
    }
    if (Test-Path -LiteralPath $flushFile) {
        $script:logsLost = $true
        Remove-Item -LiteralPath $flushFile -Force
    }
}

# Has the test host stop the server, waits for its line about what the stop left and ends
# the process. Get-StopProblems judges the line, a missing one too.
function Stop-Server {
    $script:stops++
    try {
        $until = $stopwatch.Elapsed.TotalSeconds + $stopSeconds
        [System.IO.File]::WriteAllText($stopFile, '')
        while (-not $script:server.HasExited -and $stopwatch.Elapsed.TotalSeconds -lt $until) {
            Start-Sleep -Milliseconds 500
            if ([regex]::Matches((Get-RunLog 'Torch'), 'ScrapyardTestHost: stopped: [^\r\n]*\r?\n').Count -ge $script:stops) { break }
        }
        # The two logs are written by turns; let the game's catch up.
        Start-Sleep -Seconds 1
    } finally {
        End-Server
        if (Test-Path -LiteralPath $stopFile) { Remove-Item -LiteralPath $stopFile -Force }
    }
}

# Waits until the result file has a line that starts with one of the given words, and ends
# the server, unless that word is $leaveAt. Returns that word, or why there is none:
# 'exited', 'mod failed', 'timeout', or 'first again' when a session other than $notOf
# wrote a NEXT line that was not waited for.
function Wait-Server([string[]] $words, [string] $notOf = '', [string] $leaveAt = '') {
    $pattern = '(?m)^(' + ($words -join '|') + ') '
    $leave = $false
    try {
        while ($stopwatch.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
            Start-Sleep -Seconds 1
            if (Test-Path -LiteralPath $resultFile) {
                $text = Read-FileFrom $resultFile 0
                $found = [regex]::Match($text, $pattern)
                if ($found.Success) {
                    # The game writes the result before Torch writes its last log lines.
                    Write-Logs
                    $leave = $leaveAt -ceq $found.Groups[1].Value
                    return $found.Groups[1].Value
                }
                if ($notOf -and ($text -match '(?m)^NEXT ') -and ((Get-RunLine $text) -ne $notOf)) { return 'first again' }
            }
            if ($script:server.HasExited) { return 'exited' }
            # No point in waiting for tests of a mod that didn't compile.
            if ((Get-RunLog) -match $modErrorPattern) { return 'mod failed' }
        }
        return 'timeout'
    } finally {
        if (-not $leave) { End-Server }
    }
}

# The first of the log's lines about a mod that failed, with the details after it.
function Get-ModErrorLines([string[]] $logLines) {
    for ($i = 0; $i -lt $logLines.Count; $i++) {
        if ($logLines[$i] -match $modErrorPattern) {
            return $logLines[$i..([Math]::Min($i + 8, $logLines.Count - 1))] | ForEach-Object { $_.TrimEnd() }
        }
    }
}

# Prints what Get-EngineErrors found, long lines cut.
function Write-EngineErrors([string[]] $lines) {
    Write-Host ''
    Write-Host "the game log has $($lines.Count) engine errors or settings diagnostics:"
    foreach ($line in $lines) {
        $text = $line.TrimEnd()
        if ($text.Length -gt 300) { $text = $text.Substring(0, 300) + ' ...' }
        Write-Host $text
    }
}

# --- Links to mod folders ---

function Get-NormalPath([string] $path) {
    return [System.IO.Path]::GetFullPath($path).TrimEnd('\')
}

# Returns the item at the path, or $null. Test-Path can't be used: it follows links and
# reports a link with a missing target as absent.
function Get-ItemOrNull([string] $path) {
    return Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
}

function Test-IsLink($item) {
    return [bool]($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint)
}

# Deletes the link itself. The non-recursive delete can't reach into the target. A link is
# only ever removed with this: a recursive delete could empty the folder it points to.
function Remove-Link([string] $path) {
    [System.IO.Directory]::Delete($path, $false)
}
