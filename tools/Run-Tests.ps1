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

    4. After the second session's last case stops that server gracefully: the test host
       plugin finds a request file in the instance folder, stops the game and writes to
       Torch's log what the mod's unload left. Anything left, an error line of the unload,
       or a world not saved at the stop with the cluster table in it fails the run. Torch
       stays up without a session, so its process is ended then. The first session is ended
       without a stop, once the plugin has written the logs out: a stop would save once
       more, over a save that a case made in the middle of a spawn.

    With -FarPlanet the copy of the test world is moved about 10,000 km from the world's
    origin on each axis, where a float has steps of 1 m. A float still holds whole metres
    there, so the offsets are uneven.

    With -DamagedTable a third session follows a run that got through. The script cuts the
    saved cluster table (Scrapyard.Table) in the middle of a line and starts the server on
    that world with the cases under [damaged]. The game log must have exactly one error
    line about the table there, and in place of the director's start line the one that says
    it was not started. After the graceful stop the saved world must have the damaged text
    under Scrapyard.Table.Unread. The result of the first two sessions is kept beside the
    third's, in ScrapyardTestResults.Sessions.txt. Use it at the end of a phase and after a
    change to the tracking.

    The script ends only the server process it started, and one that Torch started in its
    place. Outside the dev server's instance
    folder it changes only files in the repository that git ignores: the build output (bin
    and obj, where the unit tests also write their Actual files), the game's prefab caches
    (*.sbcB5) it deletes under mods, and the links tools\Link-Mods.ps1 makes or replaces
    inside mods\ScrapyardTests. Besides, tools\Test-RunChecks.ps1 writes a file in the
    user's temporary folder and deletes it again.

    Exit code 0: everything passed.
              1: at least one unit test or in-game test failed, or the game log has a
                 "Scrapyard: error:" line, or the session's director's lines are not as
                 expected, or the stop at the end was not clean.
              2: the run itself failed (the run checks failed their own tests, build
                 error, server already running, the mod did not compile, no result,
                 timeout, the cases that reported are not those of tools\InGameCases.txt).
    The last line of output is "RESULT: passed", "RESULT: failed" or
    "RESULT: run failed: <why>".

.PARAMETER ServerPath
    The Torch dev server's folder. Default: the environment variable SCRAPYARD_TORCH, else
    D:\Modding\SpaceEngineers\SY-Torch-DevServer.

.PARAMETER TimeoutSeconds
    How long to wait for the in-game tests to finish, all sessions together. Default 590,
    the time the project's working rules give every run.

.PARAMETER SkipUnitTests
    Build, but don't run the unit tests.

.PARAMETER SkipServer
    Don't run the in-game tests.

.PARAMETER FarPlanet
    Run the in-game tests in the test world moved far from the origin.

.PARAMETER DamagedTable
    After the two sessions start a third on the saved world with its cluster table damaged.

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
    [switch] $FarPlanet,
    [switch] $DamagedTable,
    [switch] $ShowServer
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repoRoot 'Scrapyard.sln'
# The result of the first two sessions, once a third writes its own.
$sessionsFileName = 'ScrapyardTestResults.Sessions.txt'
# Written by the case example-prefabs-measured when the measures are not the recorded ones.
$measuresFileName = 'PrefabMeasures.Actual.txt'
# Written by the case example-clusters-planned when the plans are not the recorded ones.
$plansFileName = 'ClusterPlans.Actual.txt'
# Written by the case example-clusters-stand in every run: what each piece of the spawned clusters did.
$standsFileName = 'ClusterStands.Actual.txt'
# Written by the case positions-precise when a position is not the recorded one.
$positionsFileName = 'Positions.Actual.txt'
# How far -FarPlanet moves the test world, in metres along x, y and z.
$farOffset = 10000123.37, -10000217.61, 10000089.83
# The cases each session must report, kept apart from GameTestList on purpose.
$casesFile = Join-Path $PSScriptRoot 'InGameCases.txt'

. (Join-Path $PSScriptRoot 'RunChecks.ps1')
. (Join-Path $PSScriptRoot 'DevServer.ps1')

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

# A mod that fails to compile or load runs no code, so only the game log can tell. Any of
# this repository's mods counts: the testing mod and the content mods it loads.
Initialize-Server $ServerPath 'MOD_(CRITICAL_)?ERROR: Scrapyard'
try { $expectedCases = Read-ExpectedCases $casesFile } catch { Exit-RunFailed "the list of cases can't be read: $($_.Exception.Message)" }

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
Copy-TestWorld
$by = if ($FarPlanet) { $farOffset } else { 0, 0, 0 }
if ($FarPlanet) {
    $path = Join-Path $world 'SANDBOX_0_0_0_.sbs'
    $shift = Move-World ([System.IO.File]::ReadAllText($path)) $by
    if (@($shift.Problems).Count -gt 0) { Exit-RunFailed "the test world could not be moved: $(@($shift.Problems)[0])" }
    [System.IO.File]::WriteAllText($path, $shift.Text)
    # The binary copy of the entities, if there is one, would be read instead of the text.
    if (Test-Path -LiteralPath "${path}B5") { Remove-Item -LiteralPath "${path}B5" -Force }
    $where = "moved by ($($by -join ', ')) m, $($shift.Moved) positions"
} else { $where = 'at the origin' }
Write-Host "the test world is $where"
$settingsPath = Join-Path $world "Storage\$storageFolder\ScrapyardSettings.xml"
$fixture = Join-Path $repoRoot 'tests\settings\SecondStart.xml'

Set-ServerWorld $world

# Nor may what an earlier run wrote beside its result be read as this run's.
$sessionsFile = Join-Path $storage $sessionsFileName
if (Test-Path -LiteralPath $sessionsFile) { Remove-Item -LiteralPath $sessionsFile -Force }
$measuresFile = Join-Path $storage $measuresFileName
if (Test-Path -LiteralPath $measuresFile) { Remove-Item -LiteralPath $measuresFile -Force }
$plansFile = Join-Path $storage $plansFileName
if (Test-Path -LiteralPath $plansFile) { Remove-Item -LiteralPath $plansFile -Force }
$standsFile = Join-Path $storage $standsFileName
if (Test-Path -LiteralPath $standsFile) { Remove-Item -LiteralPath $standsFile -Force }
$positionsFile = Join-Path $storage $positionsFileName
if (Test-Path -LiteralPath $positionsFile) { Remove-Item -LiteralPath $positionsFile -Force }

# --- 3. Run -----------------------------------------------------------------------------

Write-Step 'In-game tests'

# Stops the server and returns the text of the world's Sandbox.sbc, $null when the stop
# did not save the world.
function Save-ByStop {
    $stopRequested = [DateTime]::UtcNow
    $beforeStop = $stopwatch.Elapsed.TotalSeconds
    Stop-Server
    Write-Host ("the stop took {0:n0} s" -f ($stopwatch.Elapsed.TotalSeconds - $beforeStop))
    $written = @($worldFiles | Where-Object {
        (Test-Path -LiteralPath $_) -and (Get-Item -LiteralPath $_).LastWriteTimeUtc -gt $stopRequested
    })
    if ($written.Count -eq $worldFiles.Count) { return [System.IO.File]::ReadAllText($worldFiles[0]) }
    return $null
}

# The first session ends with NEXT when a second is to follow, with DONE when not; the
# list of cases has a second session, so DONE there fails the run in the checks below.
$runStart = [DateTime]::UtcNow
# What a save writes: the world's settings and variables, and its entities.
$worldFiles = @((Join-Path $world 'Sandbox.sbc'), (Join-Path $world 'SANDBOX_0_0_0_.sbs'))
$notSaved = $false
$stopProblems = @()
# The world's settings and variables as the second session loads them.
$loadedWorld = ''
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
        $loadedWorld = [System.IO.File]::ReadAllText($worldFiles[0])
        # The same world folder again, as the first session left it. The result file still
        # ends with NEXT until the second session rewrites it, so only DONE ends the wait.
        Start-Server
        $outcome = Wait-Server 'DONE' $firstRun 'DONE'
        if ($outcome -eq 'DONE') {
            $saved = Save-ByStop
            $stopProblems = @(Get-StopProblems (Get-RunLog 'Torch') $saved $loadedWorld)
        }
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
$result = ''
if (Test-Path -LiteralPath $resultFile) { $result = Read-FileFrom $resultFile 0 }

# The third session, on the world the second one's stop saved. Its result stands for itself.
$damagedText = ''
$damagedSession = 0
$damage = $null
if ($DamagedTable -and $outcome -eq 'DONE' -and $script:stops -eq 1) {
    # Without a table to damage the run fails, but with all it has to say of the other two.
    $damage = if ($saved) { Edit-DamageTable $saved } else { @{ Problem = 'the stop saved no world' } }
    if ($damage.Problem) { $stopProblems += "no session on a damaged table: $($damage.Problem)" }
}
if ($damage -and -not $damage.Problem) {
    [System.IO.File]::WriteAllText($worldFiles[0], $damage.Text)
    Write-Host "cut the saved cluster table to $($damage.Table.Length) characters, ending '$($damage.Table.Split([char]10)[-1])'"
    # The third session writes its result under the same name.
    Move-Item -LiteralPath $resultFile -Destination $sessionsFile -Force
    Write-Host "the result of the first two sessions is in $sessionsFile"
    [System.IO.File]::WriteAllText($damagedFile, '')
    # Its stop is waited for by itself, also when the one before left no line.
    $script:stops = [regex]::Matches((Get-RunLog 'Torch'), 'ScrapyardTestHost: stopped: [^\r\n]*\r?\n').Count
    $torchBefore = (Get-RunLog 'Torch').Length
    try {
        Start-Server
        $damagedSession = $script:sessions
        $outcome = Wait-Server 'DONE' '' 'DONE'
        if ($outcome -eq 'DONE') {
            $saved = Save-ByStop
            $stopProblems += @(Get-DamagedStopProblems (Get-RunLog 'Torch').Substring($torchBefore) $saved $damage.Table | ForEach-Object { "the session on a damaged table: $_" })
        }
    } finally {
        Remove-Item -LiteralPath $damagedFile -Force
    }
    if (Test-Path -LiteralPath $resultFile) { $damagedText = Read-FileFrom $resultFile 0 }
}
$done = $outcome -eq 'DONE'
$exitedEarly = $outcome -eq 'exited'
$modFailed = $outcome -eq 'mod failed'
Write-Host ("the server ran for {0:n0} s" -f $stopwatch.Elapsed.TotalSeconds)

foreach ($text in $result, $damagedText) {
    if ($text) {
        Write-Host ''
        Write-Host $text.TrimEnd()
    }
}

if (Test-Path -LiteralPath $measuresFile) {
    Write-Host ''
    Write-Host "the prefab measures differ from mods\ScrapyardTests\Expected\PrefabMeasures.txt; this run's are in $measuresFile"
}

if (Test-Path -LiteralPath $plansFile) {
    Write-Host ''
    Write-Host "the cluster plans are not as in mods\ScrapyardTests\Expected\ClusterPlans.txt, or a job failed (the case's message above says which); what was planned is in $plansFile"
}

if (Test-Path -LiteralPath $positionsFile) {
    Write-Host ''
    Write-Host "the positions are not as in mods\ScrapyardTests\Expected\Positions.txt; this run's are in $positionsFile"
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
    if ($damagedSession -gt 0) {
        Write-Host ''
        Write-Host 'the first two sessions finished, with the result above; what follows is about the one on a damaged table, and nothing else of the run was judged'
    }
    if ($exitedEarly) { Exit-RunFailed "the server exited before the tests finished (exit code $($script:server.ExitCode)); see $logFolder" }
    Exit-RunFailed "timed out after $TimeoutSeconds s without a finished result"
}

# Each session's result against the list: one RUN line first, one NEXT or DONE line last
# with the counts of the lines, nothing between but PASS and FAIL lines, and those name
# the session's cases, each once. Whether a case failed comes from the lines checked so.
$check = Test-RunResult $firstText $result $expectedCases
$caseProblems = @($check.Problems)
$inGameFailed = $check.Failed -gt 0
if ($damagedSession -gt 0) {
    $caseProblems += @(Get-DamagedResultProblems $damagedText $expectedCases)
    if ($damagedText -cmatch '(?m)^FAIL ') { $inGameFailed = $true }
}
if ($caseProblems.Count -gt 0) {
    Write-Host ''
    Write-Host "the cases that reported are not those of ${casesFile}:"
    foreach ($line in $caseProblems) { Write-Host "  $line" }
}

# The engine catches what the game calls into it and logs it as an error instead of
# throwing; no case can read the log, so an error there fails the run even when every
# case passed. All sessions' lines are in this run's part of the log.
$engineErrors = @(Get-EngineErrors $logLines $damagedSession)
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
$directorProblems = @(Get-DirectorProblems $logLines $script:sessions $damagedSession)
$directorWrong = $directorProblems.Count -gt 0
if ($directorWrong) {
    Write-Host ''
    Write-Host "the session's director: one start line a session and nothing else is expected:"
    foreach ($line in $directorProblems) { Write-Host $line }
}

if ($stopProblems.Count -gt 0) {
    Write-Host ''
    Write-Host 'the stop at the end was not clean:'
    foreach ($line in $stopProblems) { Write-Host "  $line" }
}

if ($logsLost) { Exit-RunFailed "the test host did not write out the logs of a session within $flushSeconds s, so error lines can be missing" }
if ($caseProblems.Count -gt 0) { Exit-RunFailed "the cases that reported are not those of $casesFile; see the lines above" }
# A run that ran no case proves nothing, though nothing in it failed.
if ($check.Passed + $check.Failed -eq 0) { Exit-RunFailed 'the result counts no in-game case: none ran' }
# With a failed case the run fails anyway, and the case that logs the place may be that one.
$placeProblem = Get-PlaceProblems ($logLines -join "`n") $by
if ($placeProblem -and -not $inGameFailed) { Exit-RunFailed "the test world was not where it was put: $placeProblem" }

Write-Host ''
Write-Host "the test world was $where"
if ($unitTestsFailed -or $inGameFailed -or $engineErrors.Count -gt 0 -or $directorWrong -or $stopProblems.Count -gt 0) {
    Write-Host 'RESULT: failed' -ForegroundColor Red
    exit 1
}
Write-Host 'RESULT: passed' -ForegroundColor Green
exit 0
