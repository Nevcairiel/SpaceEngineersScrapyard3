<#
.SYNOPSIS
    Checks a content mod in the game, on the Torch dev server.

.DESCRIPTION
    1. Holds the manifest and the files it lists to Scrapyard.xsd, before any server starts.
    2. Links the mod into the dev server as ContentCheck-<manifest id> and starts the server on
       a fresh copy of the test world with only the testing mod and this one. The testing mod
       has the engine's scripts in it, so the core mod is not needed.
    3. Has the testing mod run the steps asked for, waits for its result and ends the server:
         load     the content loads without an error. Always run, as the others rest on it.
         measure  writes how the engine measured every structure.
         places   looks at 200 places all around the planet whether each structure can stand
                  there.
         pieces   spawns every structure in each of its poses with everything its pinned slots
                  can give, in each pose and at each yaw of the slot. Leaves it alone for 900
                  ticks and writes what each piece did. A structure without a static grid is
                  spawned on steep ground too.
         themes   looks for a site for every theme, five times at each of the places, as the
                  director does for a player there. Tells how often there was one, how many
                  pieces each slot rolls and how many of them found room.
         clusters spawns whole clusters: three of each theme, and more until every structure
                  stood once in each of its poses. Leaves them alone and writes what each piece
                  did, as in pieces.
         rows     no check, and only run when asked for: stands every structure once in each of
                  its poses, in rows
                  by the files they are defined in, and saves the world for someone to look at.
         tour     no check, and only run when asked for: stands three clusters of every theme in
                  the savannah, far apart, and saves the world. The first is an
                  ordinary one, and the others show the rare slots.
    4. Copies the files the steps wrote to the output folder: Messages.txt with everything the
       content load had to say, Measures.txt, Places.txt, Pieces.txt, Themes.txt,
       Clusters.txt, Rows.txt and Tour.txt. Then judges the warnings and what is over a limit
       against the accepted lines.
    5. After the step rows or tour, puts the saved world into the folder Rows or Tour in the
       output folder. It lists ScrapyardCore and, under its manifest id, this mod in place of
       the testing mod. A world that an earlier run left there is deleted at the start,
       whatever the steps are.

    The mod's folder is only read, but for the game's prefab caches (*.sbcB5) in it, which are
    deleted. The link is removed at the end, whatever happened; one that a killed run left is
    replaced.

    Exit code 0: everything passed.
              1: the files don't hold to the schema, a step failed, the game log has a
                 "Scrapyard: error:" line, or a warning or a limit passed is not accepted.
              2: the run itself failed: the dev server can't be used, a mod did not compile or
                 load, no result, timeout.
    The last line of output is "RESULT: passed", "RESULT: failed" or
    "RESULT: run failed: <why>".

.PARAMETER Mod
    The content mod's folder, the one with Scrapyard\Manifest.xml in it.

.PARAMETER Accepted
    A file with the findings that are explained, one a line. Blank lines and lines that start
    with # are skipped.
        <whole text of a warning> | <reason>
        <structure>: <limit> | <reason>
        <structure> > <piece in one of its slots>: <limit> | <reason>
        Theme <theme>: <limit> | <reason>
        Theme <theme> > <slot, as in Themes.txt>: <limit> | <reason>
    A limit is one of dropped, no place, nowhere and never stood, or a figure with the most it may be, as
    in "Truck: moved up to 1.5 | it sinks into its wheels": moved, turned, static moved,
    static turned, others moved, still moving, blocks lost, grids missing, grids unlinked,
    static lost, and in percent sites missed and no room, as in
    "Theme Hangar > slot 1 Aircraft: no room up to 35 | the hangars stand on slopes".
    A structure or piece in a pose that turns it is named with it, as in
    "Truck, pose 2: turned up to 20 | it lies on its cab". A line without a pose is not about one.

.PARAMETER Only
    The ids of the structures and themes to check, separated by commas. Default: all. The load
    and the measures are always those of the whole mod.

.PARAMETER Steps
    The steps to run, separated by commas. Default: all but rows and tour, of which only one
    can be run at a time.

.PARAMETER Output
    Where the files go. Default: the folder "check" beside the mod's folder.

.PARAMETER ServerPath
    The Torch dev server's folder. Default: the environment variable SCRAPYARD_TORCH, else
    the folder SY-Torch-DevServer next to this repository.

.PARAMETER TimeoutSeconds
    How long to wait for the steps to finish.

.PARAMETER ShowServer
    Show the server's console window.

.EXAMPLE
    powershell -File tools\Check-Content.ps1 -Mod mods\ScrapyardExample -Steps load,measure -Output C:\Temp\check
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Mod,
    [string] $Accepted,
    [string] $Only = '',
    [string] $Steps = 'load,measure,places,pieces,themes,clusters',
    [string] $Output,
    [string] $ServerPath = $env:SCRAPYARD_TORCH,
    [int] $TimeoutSeconds = 3600,
    [switch] $ShowServer
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$modsRoot = Join-Path $repoRoot 'mods'
# The case that runs each step and the file it writes.
$allSteps = @{
    load = @{ Case = 'content-loads'; File = 'Messages.txt' }
    measure = @{ Case = 'content-measured'; File = 'Measures.txt' }
    places = @{ Case = 'content-places'; File = 'Places.txt' }
    pieces = @{ Case = 'content-pieces'; File = 'Pieces.txt' }
    themes = @{ Case = 'content-themes'; File = 'Themes.txt' }
    clusters = @{ Case = 'content-clusters'; File = 'Clusters.txt' }
    rows = @{ Case = 'content-rows'; File = 'Rows.txt' }
    tour = @{ Case = 'content-tour'; File = 'Tour.txt' }
}
# The steps that save the world for someone to look at, and the folder it goes into.
$worldSteps = [ordered]@{ rows = 'Rows'; tour = 'Tour' }

. (Join-Path $PSScriptRoot 'RunChecks.ps1')
. (Join-Path $PSScriptRoot 'DevServer.ps1')

# Whatever throws ends the run with a RESULT line too, after where it was thrown.
trap {
    Write-Host $_.InvocationInfo.PositionMessage
    Exit-RunFailed $_.Exception.Message
}

function Exit-Failed {
    Write-Host ''
    Write-Host 'RESULT: failed' -ForegroundColor Red
    exit 1
}

function Get-FullPath([string] $path) {
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)
}

# --- 1. The request and the mod's files -------------------------------------------------

Write-Source
$Mod = (Get-FullPath $Mod).TrimEnd('\')
if (-not $Output) { $Output = Join-Path (Split-Path -Parent $Mod) 'check' }
$Output = Get-FullPath $Output
Write-Host "content mod: $Mod"

$stepNames = @('load') + @($Steps.Split(',') | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ -ne 'load' } | Select-Object -Unique)
foreach ($step in $stepNames) {
    if (-not $allSteps.ContainsKey($step)) { Exit-RunFailed "there is no step '$step'; the steps are $(($allSteps.Keys | Sort-Object) -join ', ')" }
}
if (@($worldSteps.Keys | Where-Object { $stepNames -contains $_ }).Count -gt 1) { Exit-RunFailed 'rows and tour each need a world of their own: run one of them at a time' }
$onlyIds = @($Only.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })

$acceptedLines = @()
if ($Accepted) {
    try {
        $acceptedLines = [System.IO.File]::ReadAllLines((Get-FullPath $Accepted))
        Get-Unaccepted @() $acceptedLines | Out-Null
    } catch { Exit-RunFailed "the accepted lines can't be used: $($_.Exception.Message)" }
}

Write-Step 'The files against the schema'
$problems = @(Get-ContentFileProblems $Mod (Join-Path $modsRoot 'ScrapyardCore\Scrapyard\Scrapyard.xsd'))
if ($problems.Count -gt 0) {
    foreach ($problem in $problems) { Write-Host $problem }
    Exit-Failed
}
$manifest = New-Object System.Xml.XmlDocument
$manifest.Load((Join-Path $Mod 'Scrapyard\Manifest.xml'))
$modId = $manifest.DocumentElement.GetAttribute('Id')
Write-Host "'$modId' holds to the schema"

# --- 2. Prepare the dev server ----------------------------------------------------------

Write-Step 'Prepare the dev server'
# Any mod in the world counts: it is only the testing mod and the one under check.
Initialize-Server $ServerPath 'MOD_(CRITICAL_)?ERROR: '

if (-not (Test-Path -LiteralPath $Output -PathType Container)) { New-Item -ItemType Directory -Path $Output | Out-Null }
# What an earlier check wrote must not be read as this one's.
foreach ($folder in $storage, $Output) {
    foreach ($step in $allSteps.Values) {
        $path = Join-Path $folder $step.File
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
    }
}
foreach ($folder in $worldSteps.Values) {
    $savedWorld = Join-Path $Output $folder
    if (-not (Test-Path -LiteralPath $savedWorld)) { continue }
    if (-not (Test-Path -LiteralPath (Join-Path $savedWorld 'Sandbox.sbc'))) { Exit-RunFailed "something that is no world is in the way of a saved one: $savedWorld" }
    Remove-Item -LiteralPath $savedWorld -Recurse -Force
}

$serverMods = Join-Path $instance 'Mods'
if (-not (Test-Path -LiteralPath $serverMods -PathType Container)) { New-Item -ItemType Directory -Path $serverMods | Out-Null }
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Link-Mods.ps1') -GameModsPath $serverMods
if ($LASTEXITCODE -ne 0) { Exit-RunFailed 'the mods could not be linked into the server' }

# The game reads the cache of a prefab file whatever the dates; see Run-Tests.ps1.
Get-ChildItem -LiteralPath $modsRoot, $Mod -Recurse -File -Filter '*.sbcB5' | Remove-Item -Force

$linkName = "ContentCheck-$modId"
$link = Join-Path $serverMods $linkName
$inTheWay = Get-ItemOrNull $link
if ($inTheWay) {
    if (-not (Test-IsLink $inTheWay)) { Exit-RunFailed "a real file or folder is in the way of the link to the mod: $link" }
    Remove-Link $link
}

# --- 3. Run -----------------------------------------------------------------------------

try {
    New-Item -ItemType Junction -Path $link -Target $Mod | Out-Null
    Write-Host "linked: $link -> $Mod"
    Copy-TestWorld 'ScrapyardTests', $linkName
    Set-ServerWorld $world
    if (-not (Test-Path -LiteralPath $storage -PathType Container)) { New-Item -ItemType Directory -Path $storage | Out-Null }
    [System.IO.File]::WriteAllText($requestFile, "Mod=$modId`nOnly=$($onlyIds -join ',')`nSteps=$($stepNames -join ',')`n")

    Write-Step "Content check: $($stepNames -join ', ')"
    Start-Server
    $outcome = Wait-Server 'DONE'
    Write-Host ("the server ran for {0:n0} s" -f $stopwatch.Elapsed.TotalSeconds)
} finally {
    # The server has ended: Wait-Server sees to that.
    if (Test-Path -LiteralPath $requestFile) { Remove-Item -LiteralPath $requestFile -Force }
    if (Get-ItemOrNull $link) { Remove-Link $link }
}

# --- 4. Judge ---------------------------------------------------------------------------

$found = @()
$missing = @()
foreach ($step in $stepNames) {
    $name = $allSteps[$step].File
    $path = Join-Path $storage $name
    if (-not (Test-Path -LiteralPath $path)) { $missing += $name; continue }
    Copy-Item -LiteralPath $path -Destination $Output -Force
    Write-Host "wrote $(Join-Path $Output $name)"
    if ('measure', 'rows', 'tour' -notcontains $step) { $found += [System.IO.File]::ReadAllLines($path) }
}
$result = ''
if (Test-Path -LiteralPath $resultFile) { $result = Read-FileFrom $resultFile 0 }
if ($result) {
    Write-Host ''
    Write-Host $result.TrimEnd()
}

$logLines = @((Get-RunLog) -split "`n")
$modErrorLines = @(Get-ModErrorLines $logLines)
if ($outcome -eq 'mod failed' -or $modErrorLines.Count -gt 0) {
    Write-Host ''
    foreach ($line in $modErrorLines) { Write-Host $line }
    Exit-RunFailed 'a mod did not compile or load; see the game log lines above'
}
if ($outcome -eq 'exited') { Exit-RunFailed "the server exited before the check finished (exit code $($server.ExitCode)); see $logFolder" }
if ($outcome -ne 'DONE') { Exit-RunFailed "timed out after $TimeoutSeconds s without a finished result" }
if ($logsLost) { Exit-RunFailed "the test host did not write out the logs within $flushSeconds s, so error lines can be missing" }

$loaded = @([regex]::Matches(($logLines -join "`n"), 'Loading session: ([^\r\n]+)') | ForEach-Object { $_.Groups[1].Value.Trim() })
if ($loaded.Count -ne 1 -or $loaded[0] -ne $world) { Exit-RunFailed "the server loaded '$($loaded -join "', '")', not the test world '$world'" }

$resultLines = @(Get-ReportLines $result)
$reports = @($resultLines | Where-Object { $_.StartsWith('PASS ') -or $_.StartsWith('FAIL ') })
$problems = @(Get-ReportProblems 'content' $resultLines 'DONE') + @(Get-SessionCaseProblems 'content' $reports @($stepNames | ForEach-Object { $allSteps[$_].Case }))
if ($problems.Count -gt 0) {
    Write-Host ''
    foreach ($problem in $problems) { Write-Host $problem }
    Exit-RunFailed 'the result is not one of the steps asked for; see the lines above'
}

$failed = @($reports | Where-Object { $_.StartsWith('FAIL ') }).Count -gt 0
# A step that failed may have none. Without one of a step that passed nothing it found is known.
if ($missing.Count -gt 0 -and -not $failed) { Exit-RunFailed "the steps passed but left no $($missing -join ', ') in $storage" }

$contentErrors = @($found | Where-Object { $_.StartsWith('ERROR ') })
if ($contentErrors.Count -gt 0) {
    $failed = $true
    Write-Host ''
    Write-Host "errors of the content, $($contentErrors.Count):"
    foreach ($line in $contentErrors) { Write-Host "  $line" }
}

$engineErrors = @(Get-EngineErrors $logLines)
if ($engineErrors.Count -gt 0) {
    $failed = $true
    Write-EngineErrors $engineErrors
}

$judged = Get-Unaccepted $found $acceptedLines
if (@($judged.New).Count -gt 0) {
    $failed = $true
    Write-Host ''
    Write-Host "findings that are not accepted, $(@($judged.New).Count):"
    foreach ($line in $judged.New) { Write-Host "  $line" }
}
if (@($judged.Unused).Count -gt 0) {
    Write-Host ''
    Write-Host "accepted lines that fit nothing this check found, $(@($judged.Unused).Count):"
    foreach ($line in $judged.Unused) { Write-Host "  $line" }
}

foreach ($step in $worldSteps.Keys) {
    if ($stepNames -notcontains $step -or $reports -cnotcontains "PASS $($allSteps[$step].Case)") { continue }
    $savedWorld = Join-Path $Output $worldSteps[$step]
    Copy-Item -LiteralPath $world -Destination $savedWorld -Recurse
    foreach ($file in 'Sandbox_config.sbc', 'Sandbox.sbc') {
        $path = Join-Path $savedWorld $file
        [System.IO.File]::WriteAllText($path, (Set-WorldMods ([System.IO.File]::ReadAllText($path)) 'ScrapyardCore', $modId))
    }
    Write-Host ''
    Write-Host "wrote the world of the step ${step}: $savedWorld"
}

if ($failed) { Exit-Failed }
Write-Host ''
Write-Host 'RESULT: passed' -ForegroundColor Green
exit 0
