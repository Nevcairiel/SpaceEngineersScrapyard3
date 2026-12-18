<#
.SYNOPSIS
    Runs the unit tests, then the in-game tests on the Torch dev server.

.DESCRIPTION
    1. Runs the tests of the run checks (tools\Test-RunChecks.ps1), builds the solution and
       runs the unit tests.
    2. Prepares the dev server: links the mods into its instance, replaces its test world
       with a fresh copy of tests\worlds\SYTest, deletes the old result file, the texts an
       earlier run left of prefab measures and cluster plans that differed and of what the
       spawned clusters did, and the game's prefab caches (*.sbcB5) in the mods.
    3. Starts the server with the test host plugin, waits for the testing mod's result file,
       ends the server and reads the result and the game log. The in-game tests run over
       two sessions: the first ends with a save of the world, then the server is ended and
       started again on what was saved, for the cases that check what a save keeps.
       Between starts, retain the edited world settings and backup. Stage a separate
       BOM fixture for the second start; when settings-first did not pass, the second
       session runs without it and the settings files are not checked, and the FAIL
       line fails the run. Settings warnings and errors fail a run.
       A line with "Scrapyard: error:" in the run's part of the game log, from either
       session, counts as a failed test: the engine logs what it catches instead of
       throwing, and no case can read the log. The lines are printed. So does a session
       whose own director did not write its start line once, or wrote anything else.
       Each session's result must begin with its one RUN line and end with its one NEXT
       (first) or DONE (second) line, with the counts of its lines, and have nothing but
       PASS and FAIL lines between; these must name the cases of tools\InGameCases.txt,
       each once and no other. Anything else is a failed run. Whether an in-game case
       failed is taken from the lines checked so. The checks are in tools\RunChecks.ps1.

    The script ends only the server process it started. Outside the dev server's instance
    folder it changes only files in the repository that git ignores: the build output (bin
    and obj, where the unit tests also write their Actual files), the game's prefab caches
    (*.sbcB5) it deletes under mods, and the links tools\Link-Mods.ps1 makes or replaces
    inside mods\ScrapyardTests. Besides, tools\Test-RunChecks.ps1 writes a file in the
    user's temporary folder and deletes it again.

    Exit code 0: everything passed.
              1: at least one unit test or in-game test failed, or the game log has a
                 "Scrapyard: error:" line, or the session's director's lines are not as
                 expected.
              2: the run itself failed (the run checks failed their own tests, build
                 error, server already running, the mod did not compile, no result,
                 timeout, the cases that reported are not those of tools\InGameCases.txt).
    The last line of output is "RESULT: passed", "RESULT: failed" or
    "RESULT: run failed: <why>".

.PARAMETER ServerPath
    The Torch dev server's folder. Default: the environment variable SCRAPYARD_TORCH, else
    D:\Modding\SpaceEngineers\SY-Torch-DevServer.

.PARAMETER TimeoutSeconds
    How long to wait for the in-game tests to finish, both sessions together. Default 590,
    the time the project's working rules give every run.

.PARAMETER SkipUnitTests
    Build, but don't run the unit tests.

.PARAMETER SkipServer
    Don't run the in-game tests.

.PARAMETER ShowServer
    Show the server's console window. By default it is hidden, so that it doesn't take the
    input focus when it comes up.
#>
[CmdletBinding()]
param(
    [string] $ServerPath = $(if ($env:SCRAPYARD_TORCH) { $env:SCRAPYARD_TORCH } else { 'D:\Modding\SpaceEngineers\SY-Torch-DevServer' }),
    [int] $TimeoutSeconds = 590,
    [switch] $SkipUnitTests,
    [switch] $SkipServer,
    [switch] $ShowServer
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repoRoot 'Scrapyard.sln'
$pluginFolder = Join-Path $repoRoot 'plugins\ScrapyardTestHost\bin\x64\Debug\net48'
$worldSource = Join-Path $repoRoot 'tests\worlds\SYTest'
$worldName = 'SYTest'
$resultFileName = 'ScrapyardTestResults.txt'
# What cases of the first session note for cases of the second.
$notesFileName = 'ScrapyardTestNotes.txt'
# Written by the case example-prefabs-measured when the measures are not the recorded ones.
$measuresFileName = 'PrefabMeasures.Actual.txt'
# Written by the case example-clusters-planned when the plans are not the recorded ones.
$plansFileName = 'ClusterPlans.Actual.txt'
# Written by the case example-clusters-stand in every run: what each piece of the spawned clusters did.
$standsFileName = 'ClusterStands.Actual.txt'
# The game names a mod's storage folder after its script assembly: <mod>_<script folder>.
$storageFolder = 'ScrapyardTests_ScrapyardTests'
$modName = 'ScrapyardTests'
# The cases each session must report, kept apart from GameTestList on purpose.
$casesFile = Join-Path $PSScriptRoot 'InGameCases.txt'

. (Join-Path $PSScriptRoot 'RunChecks.ps1')

function Write-Step([string] $text) {
    Write-Host ''
    Write-Host "== $text" -ForegroundColor Cyan
}

function Exit-RunFailed([string] $why) {
    Write-Host ''
    Write-Host "RESULT: run failed: $why" -ForegroundColor Red
    exit 2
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

# The source the run is on, for whoever reads its output: the commit and the count of
# paths git reports as changed or new. Only printed; "unknown" when git can't tell.
function Write-Source {
    $ErrorActionPreference = 'Continue'
    $commit = 'unknown'
    $changed = 'unknown'
    try {
        $head = & git -C $repoRoot rev-parse HEAD 2>$null
        if ($LASTEXITCODE -eq 0 -and $head) { $commit = "$head".Trim() }
        $status = @(& git -C $repoRoot status --porcelain 2>$null)
        if ($LASTEXITCODE -eq 0) { $changed = $status.Count }
    } catch { }
    Write-Host "source: commit $commit, $changed paths changed or new (git status --porcelain)"
}

# --- 1. Build and unit tests ------------------------------------------------------------

Write-Source

# The checks below judge the run; their own tests come first.
Write-Step 'Tests of the run checks'
# An error it only writes, without throwing, counts as a throw.
try { & (Join-Path $PSScriptRoot 'Test-RunChecks.ps1') 2>&1 | ForEach-Object { if ($_ -is [System.Management.Automation.ErrorRecord]) { throw $_ } else { $_ } } } catch { Exit-RunFailed "the run checks failed their tests: $($_.Exception.Message)" }

Write-Step 'Build'
& dotnet build $solution --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Exit-RunFailed 'the build failed' }

$unitTestsFailed = $false
if (-not $SkipUnitTests) {
    Write-Step 'Unit tests'
    & dotnet test $solution --no-build --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { $unitTestsFailed = $true }
}

if ($SkipServer) {
    Write-Host ''
    if ($unitTestsFailed) { Write-Host 'RESULT: failed' -ForegroundColor Red; exit 1 }
    Write-Host 'RESULT: passed' -ForegroundColor Green
    exit 0
}

# --- 2. Prepare the dev server ----------------------------------------------------------

Write-Step 'Prepare the dev server'

$ServerPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ServerPath)
$serverExe = Join-Path $ServerPath 'Torch.Server.exe'
$instance = Join-Path $ServerPath 'Instance'
$dedicatedConfig = Join-Path $instance 'SpaceEngineers-Dedicated.cfg'
$logFolder = Join-Path $ServerPath 'Logs'

if (-not (Test-Path -LiteralPath $serverExe -PathType Leaf)) { Exit-RunFailed "no Torch server at $ServerPath" }
if (-not (Test-Path -LiteralPath $dedicatedConfig -PathType Leaf)) { Exit-RunFailed "no server settings at $dedicatedConfig" }
if (-not (Test-Path -LiteralPath (Join-Path $pluginFolder 'ScrapyardTestHost.dll') -PathType Leaf)) { Exit-RunFailed "the test host plugin is not built at $pluginFolder" }
try { $expectedCases = Read-ExpectedCases $casesFile } catch { Exit-RunFailed "the list of cases can't be read: $($_.Exception.Message)" }

# Any Torch server running from this folder is someone else's: leave it alone.
$running = @(Get-Process -Name 'Torch.Server' -ErrorAction SilentlyContinue | Where-Object {
    try { $_.Path -and ([System.IO.Path]::GetFullPath($_.Path) -eq [System.IO.Path]::GetFullPath($serverExe)) } catch { $true }
})
if ($running.Count -gt 0) { Exit-RunFailed "a server is already running from $ServerPath (process $($running[0].Id))" }

# Mods: the three mods into the server's mod folder, the core's scripts into the testing mod.
$serverMods = Join-Path $instance 'Mods'
if (-not (Test-Path -LiteralPath $serverMods -PathType Container)) { New-Item -ItemType Directory -Path $serverMods | Out-Null }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Link-Mods.ps1') -GameModsPath $serverMods
if ($LASTEXITCODE -ne 0) { Exit-RunFailed 'the mods could not be linked into the server' }

# The game caches every prefab file it reads as <file>.sbcB5 next to it and reads that from
# then on, whatever the dates. Without this an edited prefab would not be seen.
Get-ChildItem -LiteralPath (Join-Path $repoRoot 'mods') -Recurse -File -Filter '*.sbcB5' |
    Remove-Item -Force

# World: always a fresh copy, so every run starts from the same state.
$saves = Join-Path $instance 'Saves'
$world = Join-Path $saves $worldName
if (-not (Test-Path -LiteralPath $saves -PathType Container)) { New-Item -ItemType Directory -Path $saves | Out-Null }
if (Test-Path -LiteralPath $world) { Remove-Item -LiteralPath $world -Recurse -Force }
Copy-Item -LiteralPath $worldSource -Destination $world -Recurse

# No autosave during a run: nothing may write into the world while tests check it.
foreach ($file in 'Sandbox_config.sbc', 'Sandbox.sbc') {
    $path = Join-Path $world $file
    $text = [System.IO.File]::ReadAllText($path)
    $text = $text -replace '<AutoSaveInMinutes>\d+</AutoSaveInMinutes>', '<AutoSaveInMinutes>0</AutoSaveInMinutes>'
    # World storage follows the session name. Keep it inside this run's fresh copy.
    if ([regex]::Matches($text, '<SessionName>SY Test</SessionName>').Count -ne 1) {
        Exit-RunFailed "unexpected template session name in $file"
    }
    $text = $text.Replace('<SessionName>SY Test</SessionName>', "<SessionName>$worldName</SessionName>")
    [System.IO.File]::WriteAllText($path, $text)
}
$settingsPath = Join-Path $world "Storage\$storageFolder\ScrapyardSettings.xml"
$fixture = Join-Path $repoRoot 'tests\settings\SecondStart.xml'


# Tell the server which world to load.
$config = [System.IO.File]::ReadAllText($dedicatedConfig)
$loadWorld = "<LoadWorld>$([System.Security.SecurityElement]::Escape($world))</LoadWorld>"
if ($config -match '<LoadWorld>[^<]*</LoadWorld>|<LoadWorld\s*/>') {
    $config = [regex]::Replace($config, '<LoadWorld>[^<]*</LoadWorld>|<LoadWorld\s*/>', { param($m) $loadWorld })
} else {
    $config = $config -replace '</MyConfigDedicated>', "  $loadWorld`r`n</MyConfigDedicated>"
}
# Without this the server loads the world it ran last, whatever LoadWorld says.
if ($config -match '<IgnoreLastSession>[^<]*</IgnoreLastSession>') {
    $config = $config -replace '<IgnoreLastSession>[^<]*</IgnoreLastSession>', '<IgnoreLastSession>true</IgnoreLastSession>'
} else {
    $config = $config -replace '</MyConfigDedicated>', "  <IgnoreLastSession>true</IgnoreLastSession>`r`n</MyConfigDedicated>"
}
[System.IO.File]::WriteAllText($dedicatedConfig, $config)

# An old result must never be read as this run's.
$resultFile = Join-Path $instance (Join-Path 'Storage' (Join-Path $storageFolder $resultFileName))
if (Test-Path -LiteralPath $resultFile) { Remove-Item -LiteralPath $resultFile -Force }
# Nor an old note as one of this run's first session.
$notesFile = Join-Path (Split-Path -Parent $resultFile) $notesFileName
if (Test-Path -LiteralPath $notesFile) { Remove-Item -LiteralPath $notesFile -Force }
$measuresFile = Join-Path (Split-Path -Parent $resultFile) $measuresFileName
if (Test-Path -LiteralPath $measuresFile) { Remove-Item -LiteralPath $measuresFile -Force }
$plansFile = Join-Path (Split-Path -Parent $resultFile) $plansFileName
if (Test-Path -LiteralPath $plansFile) { Remove-Item -LiteralPath $plansFile -Force }
$standsFile = Join-Path (Split-Path -Parent $resultFile) $standsFileName
if (Test-Path -LiteralPath $standsFile) { Remove-Item -LiteralPath $standsFile -Force }

# The game log is appended to across runs; remember where this run starts.
$logLengths = @{}
if (Test-Path -LiteralPath $logFolder) {
    Get-ChildItem -LiteralPath $logFolder -Filter 'Keen-*.log' | ForEach-Object { $logLengths[$_.FullName] = $_.Length }
}

# This run's part of the game log.
function Get-RunLog {
    $text = ''
    if (Test-Path -LiteralPath $logFolder) {
        Get-ChildItem -LiteralPath $logFolder -Filter 'Keen-*.log' | ForEach-Object {
            $from = 0
            if ($logLengths.ContainsKey($_.FullName)) { $from = $logLengths[$_.FullName] }
            $text += Read-FileFrom $_.FullName $from
        }
    }
    return $text
}

# A mod that fails to compile or load runs no code, so only the game log can tell. The
# game writes "MOD_ERROR: <mod>" or "MOD_CRITICAL_ERROR: <mod>" followed by the details.
# Any of this repository's mods counts: the testing mod and the content mods it loads.
$modErrorPattern = "MOD_(CRITICAL_)?ERROR: Scrapyard"

# --- 3. Run -----------------------------------------------------------------------------

Write-Step 'In-game tests'

$arguments = "-autostart -nogui -noupdate -testplugin `"$pluginFolder`""
$windowStyle = if ($ShowServer) { 'Normal' } else { 'Hidden' }
$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
$script:server = $null
$script:sessions = 0

function Start-Server {
    $script:server = Start-Process -FilePath $serverExe -ArgumentList $arguments -WorkingDirectory $ServerPath -PassThru -WindowStyle $windowStyle
    $script:sessions++
    Write-Host ("started the server (process {0}), waiting up to {1:n0} s" -f $script:server.Id, ($TimeoutSeconds - $stopwatch.Elapsed.TotalSeconds))
}

# The result file's first line, which names the session that wrote it.
function Get-RunLine([string] $text) {
    return [regex]::Match($text, '^RUN [^\r\n]*').Value
}

# Waits until the result file has a line that starts with one of the given words, and ends
# the server. Returns that word, or why there is none: 'exited', 'mod failed', 'timeout',
# or 'first again' when a session other than $notOf wrote a NEXT line that was not waited for.
function Wait-Server([string[]] $words, [string] $notOf = '') {
    $pattern = '(?m)^(' + ($words -join '|') + ') '
    try {
        while ($stopwatch.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
            Start-Sleep -Seconds 1
            if (Test-Path -LiteralPath $resultFile) {
                $text = Read-FileFrom $resultFile 0
                $found = [regex]::Match($text, $pattern)
                if ($found.Success) {
                    # The game writes the result before Torch flushes its last log lines.
                    # Give that session's summary time to reach disk before the forced stop.
                    # The normal log checks still reject missing or nonzero job counts.
                    $until = [Math]::Min([double]$TimeoutSeconds, $stopwatch.Elapsed.TotalSeconds + 5.0)
                    while (!$script:server.HasExited -and $stopwatch.Elapsed.TotalSeconds -lt $until) {
                        $summaries = [regex]::Matches((Get-RunLog), 'Keen:\s+Scrapyard tests: passed=\d+ failed=\d+')
                        if ($summaries.Count -ge $script:sessions) { break }
                        Start-Sleep -Milliseconds 100
                    }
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
        # End the process this script started, and only that one.
        if (-not $script:server.HasExited) {
            Stop-Process -Id $script:server.Id -Force
            $script:server.WaitForExit(30000) | Out-Null
        }
    }
}

# The first session ends with NEXT when a second is to follow, with DONE when not; the
# list of cases has a second session, so DONE there fails the run in the checks below.
$runStart = [DateTime]::UtcNow
# What a save writes: the world's settings and variables, and its entities.
$worldFiles = @((Join-Path $world 'Sandbox.sbc'), (Join-Path $world 'SANDBOX_0_0_0_.sbs'))
$notSaved = $false
# The result file as the first session left it.
$firstText = ''
Start-Server
$outcome = Wait-Server 'DONE', 'NEXT'
if (Test-Path -LiteralPath $resultFile) { $firstText = Read-FileFrom $resultFile 0 }
if ($outcome -eq 'NEXT') {
    Write-Host "--- FIRST REPORT ---"
    Write-Host $firstText.Trim()
    Write-Host "--- FIRST REPORT ---"
    Write-Host ("the first session ended after {0:n0} s" -f $stopwatch.Elapsed.TotalSeconds)
    # The second session is to load what the first saved. A world file as old as the copy,
    # or none at all, would let it run on the fresh world and prove nothing.
    $stale = @($worldFiles | ForEach-Object {
        if (-not (Test-Path -LiteralPath $_)) { "$_ (missing)" }
        elseif ((Get-Item -LiteralPath $_).LastWriteTimeUtc -le $runStart) { $_ }
    })
    if ($stale.Count -gt 0) {
        $notSaved = $true
    } else {
        if (-not $script:server.HasExited) { Exit-RunFailed 'the first server is still running' }
        # settings-first compares the complete bytes in world storage to the game's renderer.
        # Without its PASS, its FAIL line fails the run: the second session runs all the
        # same, without the fixture and the checks of the settings files, which rest on it.
        $settingsVerified = $firstText -cmatch '(?m)^PASS settings-first\r?$'
        if (-not $settingsVerified) {
            Write-Host 'settings-first did not pass: the second session runs without the settings fixture and the checks of the settings files'
        } else {
            if (-not (Test-Path -LiteralPath $settingsPath -PathType Leaf)) {
                Exit-RunFailed 'the first-use settings file is outside the disposable world or missing'
            }
            $fixturePath = Join-Path (Split-Path -Parent $settingsPath) 'ScrapyardSettingsFixture.xml'
            $hashes = @{}
            foreach ($file in @($settingsPath, "$settingsPath.bak")) {
                if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { Exit-RunFailed "missing $file" }
                $hashes[$file] = (Get-FileHash -LiteralPath $file).Hash
                Write-Host "First start $file $($hashes[$file])"
            }
            if (Test-Path -LiteralPath "$settingsPath.pending") { Exit-RunFailed 'unresolved settings edit' }
            [System.IO.File]::Copy($fixture, $fixturePath)
            $hashes[$fixturePath] = (Get-FileHash -LiteralPath $fixture).Hash
        }
        $firstRun = Get-RunLine $firstText
        # The same world folder again, as the first session left it. The result file still
        # ends with NEXT until the second session rewrites it, so only DONE ends the wait.
        Start-Server
        $outcome = Wait-Server 'DONE' $firstRun
        if ($outcome -eq 'DONE' -and $settingsVerified) {
            foreach ($file in $hashes.Keys) {
                if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or
                    (Get-FileHash -LiteralPath $file).Hash -ne $hashes[$file]) {
                    Exit-RunFailed "unexpected second start bytes in $file"
                }
            }
            foreach ($file in @($settingsPath, $fixturePath)) {
                if (Test-Path -LiteralPath "$file.pending") { Exit-RunFailed "pending edit for $file" }
            }
        }
    }
}
$done = $outcome -eq 'DONE'
$exitedEarly = $outcome -eq 'exited'
$modFailed = $outcome -eq 'mod failed'
Write-Host ("the server ran for {0:n0} s" -f $stopwatch.Elapsed.TotalSeconds)

$result = ''
if (Test-Path -LiteralPath $resultFile) {
    $result = Read-FileFrom $resultFile 0
    Write-Host ''
    Write-Host $result.TrimEnd()
}

if (Test-Path -LiteralPath $measuresFile) {
    Write-Host ''
    Write-Host "the prefab measures differ from mods\ScrapyardTests\Expected\PrefabMeasures.txt; this run's are in $measuresFile"
}

if (Test-Path -LiteralPath $plansFile) {
    Write-Host ''
    Write-Host "the cluster plans are not as in mods\ScrapyardTests\Expected\ClusterPlans.txt, or a job failed (the case's message above says which); what was planned is in $plansFile"
}

if (Test-Path -LiteralPath $standsFile) {
    Write-Host ''
    Write-Host "what the pieces of the spawned clusters did is in $standsFile"
}

$logLines = @((Get-RunLog) -split "`n")
$firstError = -1
for ($i = 0; $i -lt $logLines.Count; $i++) {
    if ($logLines[$i] -match $modErrorPattern) { $firstError = $i; break }
}
if ($modFailed -or $firstError -ge 0) {
    Write-Host ''
    if ($firstError -ge 0) {
        $logLines[$firstError..([Math]::Min($firstError + 8, $logLines.Count - 1))] | ForEach-Object { Write-Host $_.TrimEnd() }
    }
    Exit-RunFailed 'a Scrapyard mod did not compile or load; see the game log lines above'
}

# A result from any other world proves nothing about this run. Every start of the server
# has its own line.
$loaded = [regex]::Matches(($logLines -join "`n"), 'Loading session: ([^\r\n]+)')
foreach ($line in $loaded) {
    if ($line.Groups[1].Value.Trim() -ne $world) {
        Exit-RunFailed "the server loaded '$($line.Groups[1].Value.Trim())', not the test world '$world'"
    }
}
if ($done -and ($loaded.Count -lt $script:sessions)) {
    Exit-RunFailed "the game log says which world the server loaded for $($loaded.Count) of its $($script:sessions) starts"
}

if ($notSaved) { Exit-RunFailed "the first session did not save the world: missing, or no newer than the start of the run: $($stale -join ', ')" }
if ($outcome -eq 'first again') { Exit-RunFailed 'the second session ran the cases of the first: it did not find the first session''s result' }

if (-not $done) {
    if ($exitedEarly) { Exit-RunFailed "the server exited before the tests finished (exit code $($script:server.ExitCode)); see $logFolder" }
    Exit-RunFailed "timed out after $TimeoutSeconds s without a finished result"
}

# Each session's result against the list: one RUN line first, one NEXT or DONE line last
# with the counts of the lines, nothing between but PASS and FAIL lines, and those name
# the session's cases, each once. Whether a case failed comes from the lines checked so.
$check = Test-RunResult $firstText $result $expectedCases
$caseProblems = @($check.Problems)
$inGameFailed = $check.Failed -gt 0
if ($caseProblems.Count -gt 0) {
    Write-Host ''
    Write-Host "the cases that reported are not those of ${casesFile}:"
    foreach ($line in $caseProblems) { Write-Host "  $line" }
}

# The engine catches what the game calls into it and logs it as an error instead of
# throwing; no case can read the log, so an error there fails the run even when every
# case passed. Both sessions' lines are in this run's part of the log.
$engineErrors = @($logLines | Where-Object { $_ -match 'Scrapyard: (error:|settings: (ERROR |WARNING |failed ))' })
if ($engineErrors.Count -gt 0) {
    Write-Host ''
    Write-Host "the game log has $($engineErrors.Count) engine errors or settings diagnostics:"
    foreach ($line in $engineErrors) {
        $text = $line.TrimEnd()
        if ($text.Length -gt 300) { $text = $text.Substring(0, 300) + ' ...' }
        Write-Host $text
    }
}

# The session's own director runs in the test world with no player: each session's part of
# the log, from its "Loading session:" line on, has its start line once and nothing else of
# it, not even a warning of its settings (the shipped ones give none); a director's line
# before the first such line is a problem of its own. The cases' directors write their lines through the case,
# after its own prefix, so a line of the session's has the game's "Keen:" right before it.
$directorProblems = @(Get-DirectorProblems $logLines $script:sessions)
$directorWrong = $directorProblems.Count -gt 0
if ($directorWrong) {
    Write-Host ''
    Write-Host "the session's director: one start line a session and nothing else is expected:"
    foreach ($line in $directorProblems) { Write-Host $line }
}

if ($caseProblems.Count -gt 0) { Exit-RunFailed "the cases that reported are not those of $casesFile; see the lines above" }
# A run that ran no case proves nothing, though nothing in it failed.
if ($check.Passed + $check.Failed -eq 0) { Exit-RunFailed 'the result counts no in-game case: none ran' }

Write-Host ''
if ($unitTestsFailed -or $inGameFailed -or $engineErrors.Count -gt 0 -or $directorWrong) {
    Write-Host 'RESULT: failed' -ForegroundColor Red
    exit 1
}
Write-Host 'RESULT: passed' -ForegroundColor Green
exit 0
