# Exercise the checks of tools\RunChecks.ps1 with made-up results, logs and lists of cases,
# without starting Torch: each clean input must be accepted and each bad one refused.
# Throws at the first check that does not hold; Run-Tests.ps1 runs it before the build.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RunChecks.ps1"
$ran = 0

# --- Get-DirectorProblems: the empty-server activity checks ---
$start = @('Keen: Loading session: SYTest', 'Keen: Scrapyard: director: started, on, 1 planets')
$zero = 'Keen: Scrapyard tests: session jobs started=0'
$good = $start + $zero
if (@(Get-DirectorProblems ($good + $good) 2).Count) { throw 'Rejected a clean run' }
$ran++
$bad = @{
    missing = $start
    duplicate = $good + $zero
    nonzero = $start + 'Keen: Scrapyard tests: session jobs started=1'
    unavailable = $start + 'Keen: Scrapyard tests: session jobs started=missing'
    unexpected = $good + 'Keen: Scrapyard: director: job 1'
    noStart = @($start[0], $zero)
}
foreach ($name in $bad.Keys) {
    $lines = $bad[$name]
    if (!@(Get-DirectorProblems ($lines + $good) 2).Count) { throw "Accepted $name in session one" }
    if (!@(Get-DirectorProblems ($good + $lines) 2).Count) { throw "Accepted $name in session two" }
    $ran += 2
}

# A third session on a damaged table: no director, and its one line says so.
$none = @('Keen: Loading session: SYTest', 'Keen: Scrapyard: director: not started, as the saved cluster table could not be read', 'Keen: Scrapyard tests: session jobs started=missing')
if (@(Get-DirectorProblems ($good + $good + $none) 3 3).Count) { throw 'Rejected a clean run with a damaged table' }
$ran++
foreach ($lines in @($good, ($none + $none[1]), @($none[0], $none[2]), @($none[0], $none[1]), @($none[0], $start[1], $none[2]))) {
    if (!@(Get-DirectorProblems ($good + $good + $lines) 3 3).Count) { throw "Accepted a session on a damaged table with: $lines" }
    $ran++
}
if (!@(Get-DirectorProblems ($good + $none) 2).Count) { throw 'Accepted a session without a director' }
$ran++

# --- Get-EngineErrors: the error lines of a run ---
$tableError = "Keen: Scrapyard: error: the saved cluster table can't be read (line 36: x); 1801 characters, starting 'scrapyard-table|2'"
$otherError = 'Keen: Scrapyard: error: tracking the close of a grid failed: x'
$session = 'Keen: Loading session: SYTest'
$noErrors = @(
    @{ Lines = @($session, 'Keen: Scrapyard: warning: x', $session); Damaged = 0 }
    @{ Lines = @($session, $session, $session, $tableError); Damaged = 3 }
)
foreach ($case in $noErrors) {
    if (@(Get-EngineErrors $case.Lines $case.Damaged).Count) { throw "Get-EngineErrors refused: $($case.Lines)" }
    $ran++
}
$someErrors = @{
    error = @(@($session, $otherError), 0)
    settings = @(@($session, 'Keen: Scrapyard: settings: WARNING x'), 0)
    tableInANormalRun = @(@($session, $tableError), 0)
    tableInAnotherSession = @(@($session, $tableError, $session, $session), 3)
    tableTwice = @(@($session, $session, $session, $tableError, $tableError), 3)
    tableNotReported = @(@($session, $session, $session), 3)
    otherBesides = @(@($session, $session, $session, $tableError, $otherError), 3)
}
foreach ($name in $someErrors.Keys) {
    if (!@(Get-EngineErrors $someErrors[$name][0] $someErrors[$name][1]).Count) { throw "Get-EngineErrors accepted $name" }
    $ran++
}

# --- Test-RunResult: whole two-session results against the real list of cases ---
$expected = Read-ExpectedCases "$PSScriptRoot/InGameCases.txt"
$ran++
$nFirst = $expected.first.Count
$nAll = $nFirst + $expected.second.Count
$aFirst = $expected.first[$nFirst - 1]
$aSecond = $expected.second[0]
# The two names as patterns for -creplace.
$eFirst = [regex]::Escape($aFirst)
$eSecond = [regex]::Escape($aSecond)

# The first session's and the final result text, every case passed.
function New-Run([string[]] $firstNames, [string[]] $secondNames) {
    $f = @('RUN a') + ($firstNames | ForEach-Object { "PASS $_" }) + "NEXT passed=$($firstNames.Count) failed=0"
    $s = @('RUN b') + ($firstNames | ForEach-Object { "PASS $_" }) + ($secondNames | ForEach-Object { "PASS $_" }) + "DONE passed=$($firstNames.Count + $secondNames.Count) failed=0"
    return @{ first = ($f -join "`n") + "`n"; final = ($s -join "`n") + "`n" }
}
$g = New-Run $expected.first $expected.second

# Accepted: no problem, and the counts of the final result.
$accepted = @(
    @{ Name = 'clean'; First = $g.first; Final = $g.final; Passed = $nAll; Failed = 0 }
    @{ Name = 'CRLF line ends'; First = ($g.first -replace "`n", "`r`n"); Final = ($g.final -replace "`n", "`r`n"); Passed = $nAll; Failed = 0 }
    @{ Name = 'no last line end'; First = $g.first.TrimEnd(); Final = $g.final.TrimEnd(); Passed = $nAll; Failed = 0 }
    @{ Name = 'a FAIL whose message has ": "'; First = $g.first
       Final = ($g.final -creplace "PASS $eSecond`n", "FAIL ${aSecond}: a: b`n" -creplace "passed=$nAll failed=0", "passed=$($nAll - 1) failed=1"); Passed = $nAll - 1; Failed = 1 }
    @{ Name = 'a FAIL without a message'; First = $g.first
       Final = ($g.final -creplace "PASS $eSecond`n", "FAIL $aSecond`n" -creplace "passed=$nAll failed=0", "passed=$($nAll - 1) failed=1"); Passed = $nAll - 1; Failed = 1 }
    @{ Name = 'a FAIL of the first session, carried into the final result'
       First = ($g.first -creplace "PASS $eFirst`n", "FAIL ${aFirst}: x`n" -creplace "passed=$nFirst failed=0", "passed=$($nFirst - 1) failed=1")
       Final = ($g.final -creplace "PASS $eFirst`n", "FAIL ${aFirst}: x`n" -creplace "passed=$nAll failed=0", "passed=$($nAll - 1) failed=1"); Passed = $nAll - 1; Failed = 1 }
)
foreach ($case in $accepted) {
    $r = Test-RunResult $case.First $case.Final $expected
    if (@($r.Problems).Count) { throw "Test-RunResult refused '$($case.Name)': $(@($r.Problems)[0])" }
    if ($r.Passed -ne $case.Passed -or $r.Failed -ne $case.Failed) { throw "Test-RunResult counted '$($case.Name)' as $($r.Passed) passed and $($r.Failed) failed" }
    $ran++
}

# Refused: at least one problem, and one of them matches the pattern.
$m1 = New-Run ($expected.first | Select-Object -Skip 1) $expected.second
$m2 = New-Run ($expected.first + $expected.first[0]) $expected.second
$m3 = New-Run ($expected.first + $aSecond) ($expected.second | Where-Object { $_ -cne $aSecond })
$refused = @(
    @{ Name = 'a first-session case missing'; First = $m1.first; Final = $m1.final; Pattern = 'did not report the case' }
    @{ Name = 'a first-session case twice'; First = $m2.first; Final = $m2.final; Pattern = '2 times' }
    @{ Name = 'a second-session case in the first'; First = $m3.first; Final = $m3.final; Pattern = 'which is not in its list' }
    @{ Name = 'a FAIL of the first session turned PASS in the final'
       First = ($g.first -creplace "PASS $eFirst`n", "FAIL ${aFirst}: x`n" -creplace "passed=$nFirst failed=0", "passed=$($nFirst - 1) failed=1"); Final = $g.final
       Pattern = 'does not begin with the first session' }
    @{ Name = 'a trailing space in a name'; First = ($g.first -creplace "PASS $eFirst`n", "PASS $aFirst `n"); Final = ($g.final -creplace "PASS $eFirst`n", "PASS $aFirst `n"); Pattern = 'which is not in its list' }
    @{ Name = 'a name in other case'; First = ($g.first -creplace "PASS $eFirst`n", "PASS $($aFirst.ToUpperInvariant())`n"); Final = ($g.final -creplace "PASS $eFirst`n", "PASS $($aFirst.ToUpperInvariant())`n"); Pattern = 'which is not in its list' }
    @{ Name = 'the same RUN line in both sessions'; First = $g.first; Final = ($g.final -creplace '^RUN b', 'RUN a'); Pattern = 'same RUN line' }
    @{ Name = 'the final result equal to the first'; First = $g.first; Final = $g.first; Pattern = 'readable DONE line' }
    @{ Name = 'a line after DONE'; First = $g.first; Final = ($g.final + "PASS extra`n"); Pattern = 'readable DONE line' }
    @{ Name = 'a byte order mark'; First = ([string][char]0xFEFF + $g.first); Final = $g.final; Pattern = 'begin with a RUN line' }
    @{ Name = 'a lower-case pass'; First = $g.first; Final = ($g.final -creplace "PASS $eSecond`n", "pass $aSecond`n"); Pattern = 'neither a PASS nor a FAIL line' }
    @{ Name = 'an empty first result'; First = ''; Final = $g.final; Pattern = 'first session left no result' }
    @{ Name = 'an empty final result'; First = $g.first; Final = ''; Pattern = 'second session left no result' }
    @{ Name = 'PASS followed by a tab'; First = $g.first; Final = ($g.final -creplace "PASS $eSecond`n", "PASS`t$aSecond`n"); Pattern = 'neither a PASS nor a FAIL line' }
    @{ Name = 'RUN twice'; First = $g.first; Final = ($g.final -creplace "RUN b`n", "RUN b`nRUN c`n"); Pattern = 'neither a PASS nor a FAIL line' }
    @{ Name = 'a wrong count on DONE'; First = $g.first; Final = ($g.final -creplace "passed=$nAll", "passed=$($nAll - 1)"); Pattern = 'DONE line counts' }
    @{ Name = 'an empty name'; First = $g.first; Final = ($g.final -creplace "PASS $eSecond`n", "PASS `n"); Pattern = "did not report the case '$aSecond'" }
    @{ Name = 'a FAIL that DONE counts as passed'; First = $g.first; Final = ($g.final -creplace "PASS $eSecond`n", "FAIL $aSecond`n"); Pattern = 'DONE line counts' }
)
foreach ($case in $refused) {
    $problems = @((Test-RunResult $case.First $case.Final $expected).Problems)
    if (!$problems.Count) { throw "Test-RunResult accepted '$($case.Name)'" }
    if (!@($problems | Where-Object { $_ -match $case.Pattern }).Count) { throw "Test-RunResult refused '$($case.Name)' for another reason: $($problems[0])" }
    $ran++
}

# --- Get-DamagedResultProblems: the report of the session on a damaged table ---
$third = "RUN c`nPASS $($expected.damaged -join "`nPASS ")`nDONE passed=$($expected.damaged.Count) failed=0`n"
if (@(Get-DamagedResultProblems $third $expected).Count) { throw 'Get-DamagedResultProblems refused a clean report' }
$ran++
foreach ($text in '', $third.Replace('DONE', 'NEXT'), $third.Replace("PASS $($expected.damaged[0])", 'PASS other'), $g.final) {
    if (!@(Get-DamagedResultProblems $text $expected).Count) { throw "Get-DamagedResultProblems accepted '$text'" }
    $ran++
}

# --- Get-ReportProblems: one session's report as a whole ---
$report = @('RUN x', 'PASS one', 'FAIL two: why', 'NEXT passed=1 failed=1')
if (@(Get-ReportProblems 'first' $report 'NEXT').Count) { throw 'Get-ReportProblems refused a clean report' }
$ran++
$badReports = @{
    empty = @()
    blankLine = @('RUN x', 'PASS one', '', 'NEXT passed=1 failed=0')
    strayReturn = @('RUN x', "PASS o`rne", 'NEXT passed=1 failed=0')
    noRun = @('PASS one', 'NEXT passed=1 failed=0')
    runWithoutId = @('RUN  ', 'PASS one', 'NEXT passed=1 failed=0')
    otherWord = @('RUN x', 'PASS one', 'DONE passed=1 failed=0')
    onlyRun = @('RUN x')
    wrongCount = @('RUN x', 'PASS one', 'NEXT passed=1 failed=1')
    otherLine = @('RUN x', 'PASS one', 'note', 'NEXT passed=1 failed=0')
    countTooLarge = @('RUN x', 'PASS one', 'NEXT passed=99999999999999999999 failed=0')
    textAfterCounts = @('RUN x', 'PASS one', 'NEXT passed=1 failed=0 more')
}
foreach ($name in $badReports.Keys) {
    if (!@(Get-ReportProblems 'first' $badReports[$name] 'NEXT').Count) { throw "Get-ReportProblems accepted $name" }
    $ran++
}

# --- Read-ExpectedCases: the list of cases ---
$listFile = [System.IO.Path]::GetTempFileName()
try {
    [System.IO.File]::WriteAllText($listFile, "# a comment`n`n[first]`none`n  two  `n[second]`nthree`n[damaged]`nfour`n")
    $list = Read-ExpectedCases $listFile
    if (($list.first -join ',') -cne 'one,two' -or ($list.second -join ',') -cne 'three' -or ($list.damaged -join ',') -cne 'four') { throw 'Read-ExpectedCases read a clean list wrong' }
    $ran++
    $badLists = @{
        nameOutsideSection = "one`n[first]`ntwo`n[second]`nthree`n[damaged]`nfour`n"
        otherSection = "[first]`none`n[third]`ntwo`n[second]`nthree`n[damaged]`nfour`n"
        sectionTwice = "[first]`none`n[first]`ntwo`n[second]`nthree`n[damaged]`nfour`n"
        nameTwice = "[first]`none`none`n[second]`nthree`n[damaged]`nfour`n"
        nameTwiceInSecond = "[first]`none`n[second]`nthree`nthree`n[damaged]`nfour`n"
        sectionMissing = "[first]`none`n[damaged]`nfour`n"
        damagedMissing = "[first]`none`n[second]`nthree`n"
        sectionEmpty = "[first]`none`n[second]`n[damaged]`nfour`n"
        sectionInOtherCase = "[First]`none`n[second]`nthree`n[damaged]`nfour`n"
    }
    foreach ($name in $badLists.Keys) {
        [System.IO.File]::WriteAllText($listFile, $badLists[$name])
        $threw = $false
        try { Read-ExpectedCases $listFile | Out-Null } catch { $threw = $true }
        if (!$threw) { throw "Read-ExpectedCases accepted $name" }
        $ran++
    }
} finally {
    Remove-Item -LiteralPath $listFile -Force
}
$threw = $false
try { Read-ExpectedCases "$listFile.missing" | Out-Null } catch { $threw = $true }
if (!$threw) { throw 'Read-ExpectedCases read a file that does not exist' }
$ran++

# --- Move-World: the shift of the test world ---
function New-Entity([string] $id, [string] $position, [string] $inside = '') {
    return "    <MyObjectBuilder_EntityBase>`r`n      <EntityId>$id</EntityId>`r`n      <PositionAndOrientation>`r`n        $position`r`n        <Forward x=`"0`" y=`"0`" z=`"-1`" />`r`n      </PositionAndOrientation>`r`n$inside    </MyObjectBuilder_EntityBase>`r`n"
}
function New-World([string] $entities) { return "<?xml version=`"1.0`"?>`r`n<MyObjectBuilder_Sector xmlns:xsi=`"http://www.w3.org/2001/XMLSchema-instance`">`r`n  <SectorObjects>`r`n$entities  </SectorObjects>`r`n</MyObjectBuilder_Sector>" }
$corner = '<Position x="-131072" y="-131072" z="-131072" />'
$grid = '<Position x="36512.640039920974" y="-44662.158134101766" z="20668.3906314544" />'
$pilot = '<Position x="36513.5" y="-44661.25" z="20667.75" />'
$local = '<Position x="2.7453861236572266" y="-2.0216634273529053" z="-1.6178793907165527" />'
$by = 10000123.5, -10000217.75, 10000089.25
# A grid with a pilot, whose place the world holds twice: in the cockpit and as a child of the grid.
function New-Crewed([string] $inCockpit, [string] $asChild) {
    $place = '<EntityId>5</EntityId><PositionAndOrientation>{0}</PositionAndOrientation>'
    $child = '<MyObjectBuilder_EntityBase xsi:type="MyObjectBuilder_Character">' + ($place -f $asChild) + '</MyObjectBuilder_EntityBase>'
    return New-World ((New-Entity '1' $corner) + (New-Entity '2' $grid "      <Children>$child</Children><Block>$local<Pilot>$($place -f $inCockpit)</Pilot><Pilot xsi:nil=`"true`" /></Block>`r`n"))
}
$small = New-Crewed $pilot $pilot
$shift = Move-World $small $by
if (@($shift.Problems).Count) { throw "Move-World refused a clean world: $(@($shift.Problems)[0])" }
if ($shift.Moved -ne 4) { throw "Move-World moved $($shift.Moved) positions, expected 4" }
$ran++
foreach ($place in '<Position x="9869051.5" y="-10131289.75" z="9869017.25" />', '<Position x="10036637" y="-10044879" z="10020757" />', $local) {
    if (-not $shift.Text.Contains($place)) { throw "Move-World left out $place" }
    $ran++
}
# Moved back it is the same text but for the last digits of a double.
$back = Move-World $shift.Text @(-$by[0], -$by[1], -$by[2])
if (-not $back.Text.Contains($corner) -or -not $back.Text.Contains($pilot) -or $back.Text.Length -lt $small.Length - 20) { throw 'Move-World changed more than the positions' }
$ran++
$badWorlds = @{
    noEntity = New-World ''
    entityWithoutAPosition = New-World "    <MyObjectBuilder_EntityBase><EntityId>3</EntityId></MyObjectBuilder_EntityBase>"
    entityNearTheOrigin = New-World (New-Entity '4' $local)
    pilotInTheCockpitLeft = New-Crewed $pilot.Replace(' />', '/>') $pilot
    pilotAsAChildLeft = New-Crewed $pilot $pilot.Replace(' />', '/>')
    pilotNearTheOrigin = New-Crewed $local $pilot
}
foreach ($name in $badWorlds.Keys) {
    if (!@((Move-World $badWorlds[$name] $by).Problems).Count) { throw "Move-World accepted $name" }
    $ran++
}

# --- Get-StopProblems: what a graceful stop left ---
$clean = "14:00:00 [INFO] ScrapyardTestHost.Plugin: ScrapyardTestHost: stopped: clean`r`n"
function New-Saved([string] $now) { return "<Key>Scrapyard.Table</Key>`r`n          <Value xsi:type=`"xsd:string`">scrapyard-table|2`nnow|$now|68`nended|1|2|3|0|1103`n</Value>" }
$first = New-Saved '10989'
$table = New-Saved '11511'
if (@(Get-StopProblems $clean $table $first).Count) { throw 'Get-StopProblems refused a clean stop' }
$ran++
$badStops = @{
    noLine = @('', $table)
    twoLines = @(($clean + $clean), $table)
    left = @($clean.Replace('clean', 'Director is still set'), $table)
    gaveUp = @(("Torch: Failed to wait for the game to be stopped`r`n" + $clean), $table)
    notSaved = @($clean, $null)
    noTable = @($clean, '<Key>Other</Key>')
    emptyTable = @($clean, '<Key>Scrapyard.Table</Key><Value xsi:type="xsd:string" />')
    otherKey = @($clean, $table.Replace('Scrapyard.Table', 'Scrapyard.Table.Unread'))
    tableOfTheFirstSession = @($clean, $first)
}
foreach ($name in $badStops.Keys) {
    if (!@(Get-StopProblems $badStops[$name][0] $badStops[$name][1] $first).Count) { throw "Get-StopProblems accepted $name" }
    $ran++
}
if (!@(Get-StopProblems $clean $table '<Key>Other</Key>').Count) { throw 'Get-StopProblems accepted a first save without a table' }
$ran++

# --- Edit-DamageTable and Get-DamagedStopProblems: the session on a damaged table ---
function New-World2([string] $table, [string] $more = '') {
    return "<item>`r`n  <Key>Other</Key>`r`n  <Value>a</Value>`r`n</item>`r`n<item>`r`n  <Key>Scrapyard.Table</Key>`r`n  <Value xsi:type=`"xsd:string`">$table</Value>`r`n</item>$more"
}
$rows = "scrapyard-table|2`nnow|11810|69`nended|-57939.078125|18877.08984375|-2773.203125|0|1103`nended|6251.4414384490265|60078.347213225585|12735.499469395128|120|11602`nended|1|2|3|0|5`n"
$damage = Edit-DamageTable (New-World2 $rows)
$cut = "scrapyard-table|2`nnow|11810|69`nended|-57939.078125|18877.08984375|-2773.203125|0|1103`nended|6251.4414384490265|60078.347213225"
if ($damage.Problem) { throw "Edit-DamageTable refused a table: $($damage.Problem)" }
if (-not $cut.StartsWith($damage.Table) -or $damage.Table.Split("`n").Count -ne 4 -or $damage.Table.Split("`n")[3].Split('|').Count -ge 6) { throw "Edit-DamageTable cut the table to '$($damage.Table)'" }
if ($damage.Text -cne (New-World2 $damage.Table)) { throw 'Edit-DamageTable changed more than the table' }
$ran += 3
foreach ($text in '<Key>Other</Key>', (New-World2 "scrapyard-table|2`nnow|1|1`n"), (New-World2 "scrapyard-table|2`nnow|1|1`nended|1|2|3|0|5`n")) {
    if (!(Edit-DamageTable $text).Problem) { throw "Edit-DamageTable cut '$text'" }
    $ran++
}
$empty = "scrapyard-table|2`nnow|40|1`n"
function New-Unread([string] $text) { return "<item>`r`n  <Key>Scrapyard.Table.Unread</Key>`r`n  <Value xsi:type=`"xsd:string`">$text</Value>`r`n</item>" }
$kept = New-World2 $empty (New-Unread $damage.Table)
if (@(Get-DamagedStopProblems $clean $kept $damage.Table).Count) { throw 'Get-DamagedStopProblems refused a clean stop' }
$ran++
$badKept = @{
    noLine = @('', $kept)
    notSaved = @($clean, $null)
    noUnread = @($clean, (New-World2 $empty))
    otherUnread = @($clean, (New-World2 $empty (New-Unread $rows)))
    noTable = @($clean, (New-Unread $damage.Table))
    tableWithClusters = @($clean, (New-World2 $rows (New-Unread $damage.Table)))
    tableStillDamaged = @($clean, (New-World2 $damage.Table (New-Unread $damage.Table)))
}
foreach ($name in $badKept.Keys) {
    if (!@(Get-DamagedStopProblems $badKept[$name][0] $badKept[$name][1] $damage.Table).Count) { throw "Get-DamagedStopProblems accepted $name" }
    $ran++
}

# --- Get-PlaceProblems: where the game had the test world ---
$near = "14:00:00 [INFO]   Keen: ScrapyardTests: positions-precise: planet at 0.5 0.5 0.5; largest distance`r`n"
$far = $near.Replace('0.5 0.5 0.5', '10000124 -10000217.25 10000089.749999999')
if (@(Get-PlaceProblems $near @(0, 0, 0)).Count) { throw 'Get-PlaceProblems refused the world at the origin' }
if (@(Get-PlaceProblems $far $by).Count) { throw 'Get-PlaceProblems refused the moved world' }
$ran += 2
$badPlaces = @{
    noLine = @('', @(0, 0, 0))
    notMoved = @($near, $by)
    moved = @($far, @(0, 0, 0))
    oneAxis = @($far.Replace('-10000217.25', '10000217.25'), $by)
}
foreach ($name in $badPlaces.Keys) {
    if (!@(Get-PlaceProblems $badPlaces[$name][0] $badPlaces[$name][1]).Count) { throw "Get-PlaceProblems accepted $name" }
    $ran++
}

# --- Set-WorldMods: the mods a world lists ---
function New-ModItem([string] $name) { return "    <ModItem FriendlyName=`"$name`">`n      <Name>$name</Name>`n      <PublishedServiceName>Steam</PublishedServiceName>`n    </ModItem>`n" }
$modsBefore = "<World>`n  <ModsAllowed>true</ModsAllowed>`n  <Name>A `$0 world</Name>`n  "
$modsAfter = "`n  <ModsAllowed>true</ModsAllowed>`n</World>`n"
$wanted = $modsBefore + "<Mods>`n" + (New-ModItem 'ScrapyardTests') + (New-ModItem 'Scrapyard') + '  </Mods>' + $modsAfter
$modLists = @{
    three = "<Mods>`n" + (New-ModItem 'A') + (New-ModItem 'B') + (New-ModItem 'C') + '  </Mods>'
    none = '<Mods />'
    noneInTwoTags = '<Mods></Mods>'
}
foreach ($name in $modLists.Keys) {
    $got = Set-WorldMods ($modsBefore + $modLists[$name] + $modsAfter) @('ScrapyardTests', 'Scrapyard')
    if ($got -cne $wanted) { throw "Set-WorldMods made of ${name}: $got" }
    $ran++
}
$got = Set-WorldMods ($modsBefore + $modLists.three + $modsAfter) @('A & $0')
if (([xml] $got).World.Mods.ModItem.Name -cne 'A & $0') { throw "Set-WorldMods wrote a name wrong: $got" }
$ran++
foreach ($text in @(($modsBefore + $modsAfter), ($modsBefore + $modLists.none + $modLists.three + $modsAfter), ($modsBefore + $modLists.three + $modLists.three + $modsAfter))) {
    $threw = $false
    try { Set-WorldMods $text @('Scrapyard') | Out-Null } catch { if ($_.Exception.Message -notmatch 'Mods elements') { throw }; $threw = $true }
    if (-not $threw) { throw "Set-WorldMods accepted: $text" }
    $ran++
}

# --- Get-Unaccepted: what a content check found against the accepted lines ---
$deg = [string][char]0xB0
$warning = "WARNING A: Scrapyard/Themes.xml(12): Pool 'Cars': nothing uses it, 3 entries"
$hangar = "(NPC-SY) Hangar #01, place 17, slope 3.1$deg, piece 0 (NPC-SY) Hangar #01: moved 1.32 m, turned 0.4$deg, blocks 87 then 87, parts 1"
$truck = "(NPC-SY) Hangar #01, place 17, slope 3.1$deg, piece 1 Truck: moved 1.32 m, turned 16.0$deg, blocks 87 then 84, parts 1"
$tipped = "Flatliner #01, pose 2, place 3, slope 1.0$deg, piece 0 Flatliner #01, pose 2: moved 0.10 m, turned 8.0$deg, blocks 87 then 87, parts 1"
$load = "Flatliner #01, place 3, slope 1.0$deg, yaw 180, piece 1 Skuda #01, pose 3: moved 0.10 m, turned 8.0$deg, blocks 87 then 87, parts 1"
$aircraft = 'Theme Hangar, piece slot 1 Aircraft: rolled 0.434 a cluster, 222 at the sites, 160 stood'
$cases = @(
    @{ Name = 'the same warning'; Line = $warning; Accepted = "$warning | no themes yet"; New = 0; Unused = 0 }
    @{ Name = 'a warning with another number'; Line = $warning.Replace('3 entries', '4 entries'); Accepted = "$warning | no themes yet"; New = 1; Unused = 1 }
    @{ Name = 'a warning with another case'; Line = $warning.Replace('Cars', 'cars'); Accepted = "$warning | no themes yet"; New = 1; Unused = 1 }
    @{ Name = 'a warning with a bar in it'; Line = 'WARNING A: x | y'; Accepted = 'WARNING A: x | y | why'; New = 0; Unused = 0 }
    @{ Name = 'a figure under its bound'; Line = "$hangar OVER: moved 1.32 m"; Accepted = '(NPC-SY) Hangar #01: moved up to 1.5 | wheels'; New = 0; Unused = 0 }
    @{ Name = 'a figure at its bound'; Line = "$hangar OVER: moved 1.5 m"; Accepted = '(NPC-SY) Hangar #01: moved up to 1.5 | wheels'; New = 0; Unused = 0 }
    @{ Name = 'a figure over its bound'; Line = "$hangar OVER: moved 1.62 m"; Accepted = '(NPC-SY) Hangar #01: moved up to 1.5 | wheels'; New = 1; Unused = 0 }
    @{ Name = 'others moved is not moved'; Line = "$hangar OVER: others moved 1.32 m"; Accepted = '(NPC-SY) Hangar #01: moved up to 1.5 | wheels'; New = 1; Unused = 1 }
    @{ Name = 'degrees'; Line = "$truck OVER: turned 16.0$deg"; Accepted = '(NPC-SY) Hangar #01 > Truck: turned up to 20 | leans'; New = 0; Unused = 0 }
    @{ Name = 'blocks'; Line = "$truck OVER: blocks lost 3"; Accepted = '(NPC-SY) Hangar #01 > Truck: blocks lost up to 3 | mirrors'; New = 0; Unused = 0 }
    @{ Name = 'a line of the hangar for its truck'; Line = "$truck OVER: moved 1.32 m"; Accepted = '(NPC-SY) Hangar #01: moved up to 1.5 | wheels'; New = 1; Unused = 1 }
    @{ Name = 'a line of the truck for the hangar'; Line = "$hangar OVER: moved 1.32 m"; Accepted = '(NPC-SY) Hangar #01 > Truck: moved up to 1.5 | wheels'; New = 1; Unused = 1 }
    @{ Name = 'a dropped piece'; Line = '(NPC-SY) Hangar #01, piece Truck: dropped, no room, 3 tries OVER: dropped'; Accepted = '(NPC-SY) Hangar #01 > Truck: dropped | too long'; New = 0; Unused = 0 }
    @{ Name = 'a dropped piece with a number in its id'; Line = 'Silo, piece 8 Wheeler: dropped, no room OVER: dropped'; Accepted = 'Silo > 8 Wheeler: dropped | too long'; New = 0; Unused = 0 }
    @{ Name = 'a dropped piece whose id starts with 0'; Line = 'Silo, piece 0 Wheeler: dropped, no room OVER: dropped'; Accepted = 'Silo: dropped | too long'; New = 1; Unused = 1 }
    @{ Name = 'a static grid'; Line = "$hangar OVER: static moved 0.02 m; static turned 0.2$([char]0xB0)"; Accepted = '(NPC-SY) Hangar #01: moved up to 1 | loose'; New = 1; Unused = 1 }
    @{ Name = 'an accepted static grid'; Line = "$hangar OVER: static moved 0.02 m"; Accepted = '(NPC-SY) Hangar #01: static moved up to 0.05 | on a rotor'; New = 0; Unused = 0 }
    @{ Name = 'unlinked grids'; Line = "$hangar OVER: grids unlinked 2; static lost 1"; Accepted = '(NPC-SY) Hangar #01: grids unlinked up to 2 | loose wheels'; New = 1; Unused = 0 }
    @{ Name = 'a lost static grid'; Line = "$hangar OVER: static lost 1"; Accepted = '(NPC-SY) Hangar #01: static lost up to 1 | falls over'; New = 0; Unused = 0 }
    @{ Name = 'a piece without a place'; Line = 'Silo, piece 8 Wheeler: no place, slope 9 OVER: no place'; Accepted = 'Silo > 8 Wheeler: no place | too long'; New = 0; Unused = 0 }
    @{ Name = 'its own piece without a place'; Line = 'Silo: no place, slope 9: too steep OVER: no place'; Accepted = 'Silo: no place | too wide'; New = 0; Unused = 0 }
    @{ Name = 'grids'; Line = "$hangar OVER: grids missing 1"; Accepted = '(NPC-SY) Hangar #01: grids missing up to 1 | why'; New = 0; Unused = 0 }
    @{ Name = 'other grids'; Line = "$hangar OVER: others moved 2.7 m"; Accepted = '(NPC-SY) Hangar #01: others moved up to 3 | why'; New = 0; Unused = 0 }
    @{ Name = 'a piece that does not come to rest'; Line = "$truck OVER: still moving 0.32 m/s"; Accepted = '(NPC-SY) Hangar #01 > Truck: still moving up to 0.5 | rolls'; New = 0; Unused = 0 }
    @{ Name = 'an id in other letters'; Line = "$truck OVER: moved 1.32 m"; Accepted = '(NPC-SY) Hangar #01 > truck: moved up to 1.5 | wheels'; New = 1; Unused = 1 }
    @{ Name = 'a reason with the mark of a limit'; Line = 'Silo: no place, OVER: that OVER: no place'; Accepted = 'Silo: no place | too wide'; New = 0; Unused = 0 }
    @{ Name = 'nowhere'; Line = 'Silo: stands at 0 of 200; Slope 31 OVER: nowhere'; Accepted = 'Silo: nowhere | too wide'; New = 0; Unused = 0 }
    @{ Name = 'a line without a limit'; Line = $hangar; Accepted = 'Silo: nowhere | too wide'; New = 0; Unused = 1 }
    @{ Name = 'a blank line and a comment'; Line = $hangar; Accepted = @('', '# Buildings'); New = 0; Unused = 0 }
    @{ Name = 'a slot without room'; Line = "$aircraft OVER: no room 28 %"; Accepted = 'Theme Hangar > slot 1 Aircraft: no room up to 35 | slopes'; New = 0; Unused = 0 }
    @{ Name = 'a slot without room over its bound'; Line = "$aircraft OVER: no room 28 %"; Accepted = 'Theme Hangar > slot 1 Aircraft: no room up to 25 | slopes'; New = 1; Unused = 0 }
    @{ Name = 'a slot of the same pool'; Line = "$aircraft OVER: no room 28 %"; Accepted = 'Theme Hangar > slot 2 Aircraft: no room up to 35 | slopes'; New = 1; Unused = 1 }
    @{ Name = 'a slot of another theme'; Line = "$aircraft OVER: no room 28 %"; Accepted = 'Theme Silo > slot 1 Aircraft: no room up to 35 | slopes'; New = 1; Unused = 1 }
    @{ Name = 'a slot for its theme'; Line = "$aircraft OVER: no room 28 %"; Accepted = 'Theme Hangar: no room up to 35 | slopes'; New = 1; Unused = 1 }
    @{ Name = 'the line of an anchor'; Line = 'Theme PowerLine, piece anchor Pylons: rolled 3.000 a cluster, 2700 at the sites, 1800 stood OVER: no room 34 %'; Accepted = 'Theme PowerLine > anchor Pylons: no room up to 35 | hills'; New = 0; Unused = 0 }
    @{ Name = 'a theme without a site'; Line = 'Theme Hangar: sites at 512 of 1000, 41 candidates on average OVER: sites missed 49 %'; Accepted = 'Theme Hangar: sites missed up to 55 | wide'; New = 0; Unused = 0 }
    @{ Name = 'a theme for the structure of its name'; Line = 'Theme Hangar: sites at 512 of 1000, 41 candidates on average OVER: sites missed 49 %'; Accepted = 'Hangar: sites missed up to 55 | wide'; New = 1; Unused = 1 }
    @{ Name = 'a piece of a cluster'; Line = "$($truck.Replace(', place', ', theme Yard seed 2, place')) OVER: moved 1.32 m"; Accepted = '(NPC-SY) Hangar #01 > Truck: moved up to 1.5 | wheels'; New = 0; Unused = 0 }
    @{ Name = 'a dropped piece of a cluster'; Line = '(NPC-SY) Hangar #01, theme Yard seed 2, place 17, piece Truck: dropped, no room OVER: dropped'; Accepted = '(NPC-SY) Hangar #01 > Truck: dropped | too long'; New = 0; Unused = 0 }
    @{ Name = 'a structure that never stood'; Line = '(NPC-SY) Hangar #01: never stood OVER: never stood'; Accepted = '(NPC-SY) Hangar #01: never stood | for a moon'; New = 0; Unused = 0 }
    @{ Name = 'a cluster without a site'; Line = 'Theme Yard, seed 2: no place, no site in 96 candidates: players 0, the ground 96 OVER: no place'; Accepted = 'Theme Yard: no place | wide'; New = 0; Unused = 0 }
    @{ Name = 'a pose'; Line = "$tipped OVER: turned 8.0$deg"; Accepted = 'Flatliner #01, pose 2: turned up to 9 | rocks'; New = 0; Unused = 0 }
    @{ Name = 'a pose over its bound'; Line = "$tipped OVER: turned 9.5$deg"; Accepted = 'Flatliner #01, pose 2: turned up to 9 | rocks'; New = 1; Unused = 0 }
    @{ Name = 'a line of a pose for another pose'; Line = "$($tipped.Replace('pose 2', 'pose 3')) OVER: turned 8.0$deg"; Accepted = 'Flatliner #01, pose 2: turned up to 9 | rocks'; New = 1; Unused = 1 }
    @{ Name = 'a line of a pose for the structure as built'; Line = "$($tipped.Replace(', pose 2', '')) OVER: turned 8.0$deg"; Accepted = 'Flatliner #01, pose 2: turned up to 9 | rocks'; New = 1; Unused = 1 }
    @{ Name = 'a line of the structure as built for a pose'; Line = "$tipped OVER: turned 8.0$deg"; Accepted = 'Flatliner #01: turned up to 9 | rocks'; New = 1; Unused = 1 }
    @{ Name = 'a piece in a pose'; Line = "$load OVER: turned 8.0$deg"; Accepted = 'Flatliner #01 > Skuda #01, pose 3: turned up to 9 | rocks'; New = 0; Unused = 0 }
    @{ Name = 'a line of a piece as built for one in a pose'; Line = "$load OVER: turned 8.0$deg"; Accepted = 'Flatliner #01 > Skuda #01: turned up to 9 | rocks'; New = 1; Unused = 1 }
    @{ Name = 'a piece on a structure in a pose'; Line = "$($load.Replace('#01, place', '#01, pose 2, place')) OVER: turned 8.0$deg"; Accepted = 'Flatliner #01, pose 2 > Skuda #01, pose 3: turned up to 9 | rocks'; New = 0; Unused = 0 }
    @{ Name = 'a line of the structure as built for a piece on a pose'; Line = "$($load.Replace('#01, place', '#01, pose 2, place')) OVER: turned 8.0$deg"; Accepted = 'Flatliner #01 > Skuda #01, pose 3: turned up to 9 | rocks'; New = 1; Unused = 1 }
    @{ Name = 'a pose in a cluster'; Line = "$($tipped.Replace(', place', ', theme Yard seed 2, place')) OVER: turned 8.0$deg"; Accepted = 'Flatliner #01, pose 2: turned up to 9 | rocks'; New = 0; Unused = 0 }
    @{ Name = 'a pose without room'; Line = 'Hangar, piece Flatliner #01, pose 2: dropped, no room OVER: dropped'; Accepted = 'Hangar > Flatliner #01, pose 2: dropped | too high'; New = 0; Unused = 0 }
    @{ Name = 'a pose that never stood'; Line = 'Flatliner #01, pose 2: never stood OVER: never stood'; Accepted = 'Flatliner #01, pose 2: never stood | no theme takes it'; New = 0; Unused = 0 }
    @{ Name = 'a pose that never stood for the structure'; Line = 'Flatliner #01, pose 2: never stood OVER: never stood'; Accepted = 'Flatliner #01: never stood | no theme takes it'; New = 1; Unused = 1 }
    @{ Name = 'a pose without a place'; Line = 'Flatliner #01, pose 2: no place, slope 9 OVER: no place'; Accepted = 'Flatliner #01, pose 2: no place | too wide'; New = 0; Unused = 0 }
    @{ Name = 'a pose that no longer comes up'; Line = $tipped; Accepted = 'Flatliner #01, pose 2: turned up to 9 | rocks'; New = 0; Unused = 1 }
    @{ Name = 'nothing accepted'; Line = $warning; Accepted = @(); New = 1; Unused = 0 }
)
foreach ($case in $cases) {
    $got = Get-Unaccepted @($case.Line) $case.Accepted
    if (@($got.New).Count -ne $case.New -or @($got.Unused).Count -ne $case.Unused) { throw "Get-Unaccepted, $($case.Name): new '$($got.New)', unused '$($got.Unused)'" }
    $ran++
}
# Of two limits only the one that is not accepted is told, and none hides behind another.
$got = Get-Unaccepted @("$truck OVER: moved 1.32 m; turned 16.0$deg") @('(NPC-SY) Hangar #01 > Truck: moved up to 1.5 | wheels')
if (@($got.New).Count -ne 1 -or -not $got.New[0].EndsWith(" OVER: turned 16.0$deg")) { throw "Get-Unaccepted told: $($got.New)" }
$ran++
$got = Get-Unaccepted @("$truck OVER: moved 1.32 m; turned 16.0$deg; blocks lost 3") @('(NPC-SY) Hangar #01 > Truck: moved up to 1.5 | wheels')
if (@($got.New).Count -ne 1 -or -not $got.New[0].EndsWith(" OVER: turned 16.0$deg; blocks lost 3")) { throw "Get-Unaccepted told of two limits: $($got.New)" }
$ran++
# Every line is looked at, whatever came before it, and all that is new is told, in order.
$got = Get-Unaccepted @($warning, "$warning, new", "$warning, newer", $hangar, "$truck OVER: moved 1.32 m", 'ERROR A: x', 'Silo: stands at 0 of 200 OVER: nowhere') @("$warning | why", '(NPC-SY) Hangar #01 > Truck: moved up to 1.5 | wheels')
if (($got.New -join "`n") -cne "$warning, new`n$warning, newer`nSilo: stands at 0 of 200 OVER: nowhere" -or @($got.Unused).Count) { throw "Get-Unaccepted told of several lines: $($got.New -join "`n")" }
$ran++
foreach ($line in @('Silo: nowhere', 'Silo: nowhere | ', 'Silo: moved | wheels', 'Silo: nowhere up to 3 | wide', 'Silo: jumped up to 3 | wide', 'Silo | wide', $warning)) {
    $threw = $false
    try { Get-Unaccepted @() @($line) | Out-Null } catch { if (-not $_.Exception.Message.Contains($line)) { throw }; $threw = $true }
    if (-not $threw) { throw "Get-Unaccepted took the accepted line '$line'" }
    $ran++
}

# --- Get-ContentFileProblems: a content mod's files before a server is started ---
$modFolder = Join-Path ([System.IO.Path]::GetTempPath()) "ScrapyardRunChecks-$PID"
$schema = Join-Path $PSScriptRoot '..\mods\ScrapyardCore\Scrapyard\Scrapyard.xsd'
$manifest = '<ScrapyardManifest SchemaVersion="1" Id="A"><File>Scrapyard/B.xml</File></ScrapyardManifest>'
$contents = '<ScrapyardContent><Structure Prefab="(NPC-SY) Truck #1" /><Pool Id="P"><Entry Prefab="Car" Id="Red car" /></Pool></ScrapyardContent>'
$modFiles = @{
    good = @($manifest, $contents, '')
    noFile = @($manifest, $null, 'Scrapyard/B.xml')
    noManifest = @($null, $contents, 'Manifest.xml')
    notXml = @($manifest, '<ScrapyardContent>', 'Scrapyard/B.xml')
    unknownAttribute = @($manifest, $contents.Replace('<Pool Id', '<Pool Odds="1" Id'), 'Odds')
    wrongManifest = @($manifest.Replace(' Id="A"', ''), $contents, 'Manifest.xml')
    otherRoot = @($manifest, '<Content />', 'Scrapyard/B.xml')
    otherNamespace = @($manifest, '<ScrapyardContent xmlns="urn:x" />', 'Scrapyard/B.xml')
    secondFile = @($manifest.Replace('</File>', '</File><File>Scrapyard/C.xml</File>'), $contents, 'Scrapyard/C.xml')
    idInTheManifest = @($manifest.Replace('</File>', '</File><Pool Id="P"><Entry Prefab="Red, car" /></Pool>'), $contents, 'Red')
    idInASlot = @($manifest, $contents.Replace('"(NPC-SY) Truck #1" />', '"Truck"><Slot><Entry Prefab="Red, car" /><Pinned><Offset x="0" y="1" z="0" /></Pinned></Slot></Structure>'), 'Red')
}
foreach ($char in ',', ':', '=', '|', '&gt;') {
    $modFiles["prefab$char"] = @($manifest, $contents.Replace('Truck #1', "Truck${char}1"), 'Truck')
    $modFiles["id$char"] = @($manifest, $contents.Replace('Red car', "Red${char}car"), 'Red')
    $modFiles["pool$char"] = @($manifest, $contents.Replace('Id="P"', "Id=`"Cars${char}`""), 'Cars')
    $modFiles["theme$char"] = @($manifest, $contents.Replace('<Pool', "<Theme Id=`"Farm${char}`"><Anchor Ref=`"Red car`" /></Theme><Pool"), 'Farm')
}
# With an id of its own the prefab's name is no id.
$modFiles['prefabWithAnId'] = @($manifest, $contents.Replace('"Car"', '"Car, red"'), '')
try {
    New-Item -ItemType Directory -Path (Join-Path $modFolder 'Scrapyard') -Force | Out-Null
    foreach ($name in $modFiles.Keys) {
        $texts = @{ 'Manifest.xml' = $modFiles[$name][0]; 'B.xml' = $modFiles[$name][1] }
        foreach ($file in $texts.Keys) {
            $path = Join-Path $modFolder "Scrapyard\$file"
            if ($null -eq $texts[$file]) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path } }
            else { [System.IO.File]::WriteAllText($path, $texts[$file]) }
        }
        $got = @(Get-ContentFileProblems $modFolder $schema)
        $want = $modFiles[$name][2]
        if (-not $want -and $got.Count) { throw "Get-ContentFileProblems refused ${name}: $got" }
        if ($want -and ($got.Count -ne 1 -or -not $got[0].Contains($want))) { throw "Get-ContentFileProblems on ${name}: '$got'" }
        $ran++
    }
} finally {
    Remove-Item -LiteralPath $modFolder -Recurse -Force
}

Write-Output "Passed $ran checks of RunChecks.ps1: clean and bad director logs, results, reports, lists of cases, moved worlds, damaged tables, stops, places, mod lists, accepted lines and content files"
