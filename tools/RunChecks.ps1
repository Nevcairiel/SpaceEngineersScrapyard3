<#
.SYNOPSIS
    The checks Run-Tests.ps1 and Check-Content.ps1 make. Of what a run left: the result
    lines of each session against tools\InGameCases.txt, the lines of each session's own
    director in the game log, and what a graceful stop left. Besides, the shift of the
    test world for a run far from the origin, and the damage to its saved cluster table
    for the session of -DamagedTable. For a check of a content mod: its files against the
    schema, the mods its world lists, and what was found against the accepted lines.

.DESCRIPTION
    Dot-sourced by both scripts. Only functions, no game and no server, so that the checks
    can be fed made-up results and logs:

        . .\tools\RunChecks.ps1
        $expected = Read-ExpectedCases .\tools\InGameCases.txt
        Test-RunResult $firstText $finalText $expected

    Each Get-...Problems function returns the problems it found, one line each; none when
    everything is as expected. Test-RunResult returns them with the final counts.
#>

# The expected case names of each session, from the file:
# @{ first = @(...); second = @(...); damaged = @(...) }.
# Throws when the file can't be read, has a name outside a section, a section other than
# those three, a name twice in a section, or a section missing or empty.
function Read-ExpectedCases([string] $path) {
    $sections = @{}
    $current = $null
    $number = 0
    foreach ($raw in [System.IO.File]::ReadAllLines($path)) {
        $number++
        $line = $raw.Trim()
        if ($line.Length -eq 0 -or $line.StartsWith('#')) { continue }
        if ($line -match '^\[(\w+)\]$') {
            $current = $Matches[1]
            if ('first', 'second', 'damaged' -cnotcontains $current) { throw "${path}: line ${number}: the section [$current] is not [first], [second] or [damaged]" }
            if ($sections.ContainsKey($current)) { throw "${path}: line ${number}: the section [$current] comes twice" }
            $sections[$current] = New-Object System.Collections.Generic.List[string]
            continue
        }
        if ($null -eq $current) { throw "${path}: line ${number}: the name '$line' is in no section" }
        if ($sections[$current].Contains($line)) { throw "${path}: line ${number}: the name '$line' comes twice in [$current]" }
        $sections[$current].Add($line)
    }
    foreach ($name in 'first', 'second', 'damaged') {
        if (-not $sections.ContainsKey($name) -or $sections[$name].Count -eq 0) { throw "${path}: the section [$name] is missing or empty" }
    }
    return @{ first = $sections['first'].ToArray(); second = $sections['second'].ToArray(); damaged = $sections['damaged'].ToArray() }
}

# The lines of a result text, without their line ends: LF or CRLF. The one line end at
# the end of the text is allowed and gives no empty line after it. Blank lines and a
# carriage return that is not part of a CRLF are kept, for Get-ReportProblems to report.
function Get-ReportLines([string] $text) {
    if (-not $text) { return @() }
    $parts = New-Object System.Collections.Generic.List[string]
    $parts.AddRange($text.Split([char]10))
    if ($parts[$parts.Count - 1].Length -eq 0) { $parts.RemoveAt($parts.Count - 1) }
    for ($i = 0; $i -lt $parts.Count; $i++) {
        if ($parts[$i].EndsWith([string][char]13)) { $parts[$i] = $parts[$i].Substring(0, $parts[$i].Length - 1) }
    }
    return $parts.ToArray()
}

# The name a PASS or FAIL line reports, $null for another line. "PASS <name>" or
# "FAIL <name>: <message>"; a name has no ": " in it.
function Get-CaseName([string] $line) {
    if ($line.StartsWith('PASS ')) { return $line.Substring(5) }
    if ($line.StartsWith('FAIL ')) {
        $rest = $line.Substring(5)
        $colon = $rest.IndexOf(': ')
        if ($colon -ge 0) { return $rest.Substring(0, $colon) }
        return $rest
    }
    return $null
}

# Problems of one session's PASS and FAIL lines against its expected names: a name
# missing, one that comes more than once, one not expected.
function Get-SessionCaseProblems([string] $session, [string[]] $lines, [string[]] $expected) {
    $problems = @()
    $seen = New-Object System.Collections.Hashtable ([StringComparer]::Ordinal)
    foreach ($line in $lines) {
        $name = Get-CaseName $line
        if ($seen.ContainsKey($name)) { $seen[$name]++ } else { $seen[$name] = 1 }
    }
    foreach ($name in $expected) {
        if (-not $seen.ContainsKey($name)) { $problems += "the $session session did not report the case '$name'" }
    }
    foreach ($name in $seen.Keys) {
        if ($expected -cnotcontains $name) { $problems += "the $session session reported the case '$name', which is not in its list" }
        elseif ($seen[$name] -gt 1) { $problems += "the $session session reported the case '$name' $($seen[$name]) times" }
    }
    return $problems
}

# Problems of one session's report as a whole: no blank line and no carriage return but
# in a CRLF line end; its first line is its one RUN line, with an identifier; its last its
# one "<word> passed=<n> failed=<n>" line with the counts of its PASS and FAIL lines; and
# every line between is a PASS or a FAIL line.
function Get-ReportProblems([string] $session, [string[]] $lines, [string] $word) {
    if ($lines.Count -eq 0) { return @("the $session session's result is empty") }
    $problems = @()
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i].Length -eq 0) { $problems += "the $session session's result has a blank line $($i + 1)" }
        $cr = $lines[$i].IndexOf([char]13)
        if ($cr -ge 0) { $problems += "the $session session's result has a carriage return in line $($i + 1) that is not part of a line end: '$($lines[$i].Replace([string][char]13, '\r'))'" }
    }
    if (-not ($lines[0] -match '^RUN (.*)$') -or $Matches[1].Trim().Length -eq 0) {
        $problems += "the $session session's result does not begin with a RUN line with an identifier: '$($lines[0])'"
    }
    $last = $lines[$lines.Count - 1]
    $match = [regex]::Match($last, "^$word passed=([0-9]+) failed=([0-9]+)$")
    if ($lines.Count -lt 2 -or -not $match.Success) { $problems += "the $session session's result does not end with a readable $word line: '$last'" }
    $passed = 0
    $failed = 0
    for ($i = 1; $i -lt $lines.Count - 1; $i++) {
        $line = $lines[$i]
        if ($line.StartsWith('PASS ')) { $passed++ }
        elseif ($line.StartsWith('FAIL ')) { $failed++ }
        elseif ($line.Length -gt 0) { $problems += "the $session session's result has a line $($i + 1) that is neither a PASS nor a FAIL line: '$line'" }
    }
    if ($match.Success) {
        $saidPassed = 0L
        $saidFailed = 0L
        if (-not [long]::TryParse($match.Groups[1].Value, [ref] $saidPassed) -or -not [long]::TryParse($match.Groups[2].Value, [ref] $saidFailed)) {
            $problems += "the $session session's $word line has a count too large to read: '$last'"
        }
        elseif ($saidPassed -ne $passed -or $saidFailed -ne $failed) {
            $problems += "the $session session's $word line counts $saidPassed passed and $saidFailed failed, its result lines $passed and $failed"
        }
    }
    return $problems
}

# Checks a whole run of two sessions. $firstText: the result file as the first session
# left it; $finalText: as the second left it, which repeats the first session's PASS and
# FAIL lines, in their order, before its own. $expected: what Read-ExpectedCases gives.
# Returns @{ Problems = the problems, one line each; Passed, Failed = the counts of the
# final result's PASS and FAIL lines }. The counts are those the final DONE line was
# checked against: they mean something only when there is no problem.
function Test-RunResult([string] $firstText, [string] $finalText, $expected) {
    $problems = @()
    $first = @(Get-ReportLines $firstText)
    $final = @(Get-ReportLines $finalText)
    $finalCases = @($final | Where-Object { $_.StartsWith('PASS ') -or $_.StartsWith('FAIL ') })
    $finalPassed = @($finalCases | Where-Object { $_.StartsWith('PASS ') }).Count
    $outcome = @{ Problems = @(); Passed = $finalPassed; Failed = $finalCases.Count - $finalPassed }
    if ($first.Count -eq 0) { $outcome.Problems = @('the first session left no result'); return $outcome }
    if ($final.Count -eq 0) { $outcome.Problems = @('the second session left no result'); return $outcome }

    $problems += @(Get-ReportProblems 'first' $first 'NEXT')
    $problems += @(Get-ReportProblems 'second' $final 'DONE')

    $firstCases = @($first | Where-Object { $_.StartsWith('PASS ') -or $_.StartsWith('FAIL ') })
    $problems += @(Get-SessionCaseProblems 'first' $firstCases $expected.first)

    if ($first[0].StartsWith('RUN ') -and $first[0] -ceq $final[0]) {
        $problems += "both sessions' results have the same RUN line: the second session did not write its own"
    }

    $repeated = $finalCases.Count -ge $firstCases.Count
    for ($i = 0; $repeated -and $i -lt $firstCases.Count; $i++) {
        if ($finalCases[$i] -cne $firstCases[$i]) { $repeated = $false }
    }
    if (-not $repeated) {
        $problems += 'the final result does not begin with the first session''s result lines'
    } else {
        $secondCases = @($finalCases | Select-Object -Skip $firstCases.Count)
        $problems += @(Get-SessionCaseProblems 'second' $secondCases $expected.second)
    }

    $outcome.Problems = $problems
    return $outcome
}

# Problems of the report of the session on a damaged table, which stands for itself.
function Get-DamagedResultProblems([string] $text, $expected) {
    $lines = @(Get-ReportLines $text)
    $problems = @(Get-ReportProblems 'damaged' $lines 'DONE')
    $problems += @(Get-SessionCaseProblems 'damaged' @($lines | Where-Object { $_.StartsWith('PASS ') -or $_.StartsWith('FAIL ') }) $expected.damaged)
    return $problems
}

# The engine's error lines and the settings' diagnostics in the game log that a run must
# not have. $damaged: the number of the session on a damaged table, 0 without one. That
# one must report the table in exactly one error line, which is not among the lines returned.
function Get-EngineErrors([string[]] $logLines, [int] $damaged = 0) {
    $session = 0
    $reported = 0
    foreach ($line in $logLines) {
        if ($line -match 'Loading session: ') { $session++ }
        if ($line -notmatch 'Scrapyard: (error:|settings: (ERROR |WARNING |failed ))') { continue }
        if ($damaged -gt 0 -and $session -eq $damaged -and $line -match "Keen:\s+Scrapyard: error: the saved cluster table can't be read \(") {
            $reported++
            if ($reported -eq 1) { continue }
        }
        $line
    }
    if ($damaged -gt 0 -and $reported -ne 1) { "session ${damaged}: $reported error lines about the damaged table, expected one" }
}

# Problems of the session's own director in the game log: each session's part of the log
# has its start line once and nothing else of it. A session's part runs from its "Loading
# session:" line to the next one. Each start of the server writes "Log Started", then
# "Loading session:", and only then loads the mods, so nothing of a session's director
# can come before its marker: a director's line before the first marker is no session's
# and is a problem of its own, not counted for the first session. $sessions: how often
# the server was started. $damaged: the number of the session on a damaged table, 0
# without one: it has no director, and says so in one line instead of the start line.
function Get-DirectorProblems([string[]] $logLines, [int] $sessions, [int] $damaged = 0) {
    $problems = @()
    $ownPattern = 'Keen:\s+Scrapyard: (warning: )?director: '
    $sessionStarts = @(for ($i = 0; $i -lt $logLines.Count; $i++) { if ($logLines[$i] -match 'Loading session: ') { $i } })
    if ($sessionStarts.Count -ne $sessions) { $problems += "the log has $($sessionStarts.Count) sessions for $sessions starts of the server" }
    $beforeEnd = if ($sessionStarts.Count -gt 0) { $sessionStarts[0] - 1 } else { $logLines.Count - 1 }
    if ($beforeEnd -ge 0) {
        $before = @($logLines[0..$beforeEnd] | Where-Object { $_ -match $ownPattern })
        if ($before.Count -gt 0) {
            $problems += "$($before.Count) lines of a director before the first session's 'Loading session:' line, which belong to no session:"
            $problems += @($before | ForEach-Object { '  ' + $_.TrimEnd() })
        }
    }
    for ($s = 0; $s -lt $sessionStarts.Count; $s++) {
        $from = $sessionStarts[$s]
        $last = if ($s + 1 -lt $sessionStarts.Count) { $sessionStarts[$s + 1] - 1 } else { $logLines.Count - 1 }
        $activity = @($logLines[$from..$last] | Where-Object { $_ -match 'Keen:\s+Scrapyard tests: session jobs started=' })
        $count = if ($s + 1 -eq $damaged) { 'missing' } else { '0' }
        if ($activity.Count -ne 1 -or $activity[0] -notmatch "session jobs started=$count\s*$") {
            $problems += "session $($s + 1): expected one job count of $count, got $($activity.Count) lines: $activity"
        }
        $own = @($logLines[$from..$last] | Where-Object { $_ -match $ownPattern })
        $line = if ($s + 1 -eq $damaged) { 'not started, as the saved cluster table could not be read' } else { 'started, on, [1-9]\d* planets' }
        $starts = @($own | Where-Object { $_ -match "Keen:\s+Scrapyard: director: $line\s*$" })
        if ($starts.Count -ne 1 -or $own.Count -ne 1) {
            $problems += "session $($s + 1): $($own.Count) lines of the session's director, $($starts.Count) of them '$line':"
            $problems += @($own | ForEach-Object { '  ' + $_.TrimEnd() })
        }
    }
    return $problems
}

# Moves the test world: adds $by (x, y, z in metres) to every world position in the text
# of a world's SANDBOX_0_0_0_.sbs. A position with a coordinate over 1 km is one of the
# world; the others are places inside a grid. Nothing else of the text changes.
# Returns @{ Text = the moved text; Moved = how many positions; Problems = why the result
# is no moved world, one line each }: every entity of the world, each a child of
# SectorObjects, must have had its own position moved, and so must every character, which
# is inside a grid when it sits in a cockpit, once there and once as a child of the grid.
function Move-World([string] $text, [double[]] $by) {
    $invariant = [System.Globalization.CultureInfo]::InvariantCulture
    $script:moveCount = 0
    $moved = [regex]::Replace($text, '<Position x="([^"]*)" y="([^"]*)" z="([^"]*)" />', {
        param($m)
        $at = @(1..3 | ForEach-Object { [double]::Parse($m.Groups[$_].Value, $invariant) })
        if (@($at | Where-Object { [Math]::Abs($_) -gt 1000 }).Count -eq 0) { return $m.Value }
        $script:moveCount++
        $to = @(0..2 | ForEach-Object { ($at[$_] + $by[$_]).ToString('R', $invariant) })
        return "<Position x=`"$($to[0])`" y=`"$($to[1])`" z=`"$($to[2])`" />"
    })
    $problems = @()
    $entities = "/*/SectorObjects/* | //Pilot[*] | //*[@*[local-name()='type']='MyObjectBuilder_Character']"
    $before = @(([xml] $text).SelectNodes($entities))
    $after = @(([xml] $moved).SelectNodes($entities))
    if ($before.Count -eq 0) { $problems += 'the world has no entity to move' }
    for ($i = 0; $i -lt $before.Count; $i++) {
        $old = $before[$i].SelectSingleNode('PositionAndOrientation/Position')
        $new = $after[$i].SelectSingleNode('PositionAndOrientation/Position')
        $id = $before[$i].SelectSingleNode('EntityId').InnerText
        if ($null -eq $old) { $problems += "the entity $id has no position"; continue }
        foreach ($axis in 0..2) {
            $name = 'x', 'y', 'z' | Select-Object -Index $axis
            $step = [double]::Parse($new.GetAttribute($name), $invariant) - [double]::Parse($old.GetAttribute($name), $invariant)
            if ([Math]::Abs($step - $by[$axis]) -gt 0.001) { $problems += "the entity $id was moved by $step m along $name, not by $($by[$axis]) m" }
        }
    }
    return @{ Text = $moved; Moved = $script:moveCount; Problems = $problems }
}

# Problems of a graceful stop. $torchLog: this run's part of Torch's own log. The test
# host writes one line that says what the unload left, "clean" for nothing. Torch says
# that the server stopped even when it gave up waiting for the game.
# $saved: the text of the world's Sandbox.sbc after the stop, $null when the stop wrote
# none: the server saves at a stop, after the last case, and so the table with it.
# $before: the same file as the session loaded it. The game keeps the table it loaded until
# the mod sets a new one, so only a later clock shows that the stop saved this session's.
function Get-StopProblems([string] $torchLog, [string] $saved, [string] $before) {
    $problems = @(Get-StopLineProblems $torchLog)
    if (-not $saved) { $problems += 'the server did not save the world at the stop' }
    else {
        $clock = Get-TableClock $saved
        $loaded = Get-TableClock $before
        if ($null -eq $clock) { $problems += 'the world saved at the stop has no Scrapyard.Table' }
        elseif ($null -eq $loaded) { $problems += 'the world the session loaded had no Scrapyard.Table' }
        elseif ($clock -le $loaded) { $problems += "the stop saved an old Scrapyard.Table: its clock is $clock, that of the loaded one $loaded" }
    }
    return $problems
}

# The part of it that Torch's log tells, for one stop.
function Get-StopLineProblems([string] $torchLog) {
    $lines = @([regex]::Matches($torchLog, 'ScrapyardTestHost: stopped: ([^\r\n]*)') | ForEach-Object { $_.Groups[1].Value.Trim() })
    if ($lines.Count -ne 1) { "the test host wrote $($lines.Count) lines about the stop, expected one" }
    foreach ($line in $lines) { if ($line -cne 'clean') { "after the unload: $line" } }
    if ($torchLog -match 'Failed to wait for the game to be stopped') { 'Torch gave up waiting for the game to stop' }
}

# As Get-StopProblems, for the session on a damaged table: the world saved at its stop has
# the damaged text, $cut, unchanged under Scrapyard.Table.Unread, and a table without a
# cluster under Scrapyard.Table.
function Get-DamagedStopProblems([string] $torchLog, [string] $saved, [string] $cut) {
    $problems = @(Get-StopLineProblems $torchLog)
    if (-not $saved) { return $problems + 'the server did not save the world at the stop' }
    $unread = Get-SavedValue $saved 'Scrapyard.Table.Unread'
    if ($null -eq $unread) { $problems += 'the saved world has no Scrapyard.Table.Unread' }
    elseif ($unread -cne $cut) { $problems += "the saved Scrapyard.Table.Unread is not the damaged text: $($unread.Length) characters, the damaged text has $($cut.Length)" }
    $table = Get-SavedValue $saved 'Scrapyard.Table'
    if ($null -eq $table) { $problems += 'the saved world has no Scrapyard.Table' }
    elseif ($table -notmatch '^scrapyard-table\|\d+\s+now\|\d+\|\d+\s*$') { $problems += 'the saved Scrapyard.Table is not a table without a cluster' }
    return $problems
}

# The text of a world variable in the text of a world's Sandbox.sbc, as the file has it but
# for its line ends, $null without the variable.
function Get-SavedValue([string] $saved, [string] $name) {
    $found = [regex]::Match($saved, "<Key>$([regex]::Escape($name))</Key>\s*<Value[^>]*>([^<]*)</Value>")
    if ($found.Success) { return $found.Groups[1].Value.Replace("`r`n", "`n") }
    return $null
}

# Damages the cluster table in the text of a world's Sandbox.sbc as a file cut short would
# be: it ends in the middle of the line in the middle of its rows.
# Returns @{ Text = the text with the cut table; Table = the cut table; Problem = why it
# could not be cut, $null when it was }.
function Edit-DamageTable([string] $saved) {
    $table = Get-SavedValue $saved 'Scrapyard.Table'
    if ($null -eq $table) { return @{ Text = $null; Table = $null; Problem = 'the world has no Scrapyard.Table' } }
    $rows = @($table.TrimEnd("`n").Split([char]10))
    # The first two lines are the header and the clock.
    if ($rows.Count -lt 4) { return @{ Text = $null; Table = $null; Problem = "the table has only $($rows.Count) lines, too few to lose some" } }
    $at = 2 + [int][Math]::Floor(($rows.Count - 2) / 2)
    $half = $rows[$at].Substring(0, [int][Math]::Floor($rows[$at].Length / 2)) -replace '&[^;]*$', ''
    if ($half.Split('|').Count -ge $rows[$at].Split('|').Count) { return @{ Text = $null; Table = $null; Problem = "half of the line '$($rows[$at])' has all its fields" } }
    $cut = (@($rows[0..($at - 1)]) + $half) -join "`n"
    $value = [regex]'(<Key>Scrapyard\.Table</Key>\s*<Value[^>]*>)[^<]*(</Value>)'
    return @{ Text = $value.Replace($saved, { param($m) $m.Groups[1].Value + $cut + $m.Groups[2].Value }, 1); Table = $cut; Problem = $null }
}

# The clock of the cluster table in the text of a world's Sandbox.sbc, $null without one.
function Get-TableClock([string] $saved) {
    $found = [regex]::Match($saved, '<Key>Scrapyard\.Table</Key>\s*<Value[^>]*>scrapyard-table\|\d+\s+now\|(\d+)\|')
    if ($found.Success) { return [long] $found.Groups[1].Value }
    return $null
}

# Why the game did not have the test world's planet where the script put it: $by from the
# world's origin, zeros when it was not moved. positions-precise logs the planet's centre,
# which is half a metre from the origin in the world as committed.
function Get-PlaceProblems([string] $log, [double[]] $by) {
    $invariant = [System.Globalization.CultureInfo]::InvariantCulture
    $found = [regex]::Match($log, 'positions-precise: planet at (\S+) (\S+) ([^\s;]+);')
    if (-not $found.Success) { return 'the log does not say where the planet was' }
    foreach ($axis in 0..2) {
        $at = [double]::Parse($found.Groups[$axis + 1].Value, $invariant)
        if (-not ([Math]::Abs($at - $by[$axis]) -lt 1)) { return "the planet was at $($found.Groups[1..3].Value -join ', '), not near $($by -join ', ')" }
    }
}

# The text of a world's Sandbox.sbc or Sandbox_config.sbc with exactly these mods, by the
# names of their folders, in its one Mods element. Nothing else of the text changes.
# Throws when the text does not have exactly one such element.
function Set-WorldMods([string] $text, [string[]] $mods) {
    $element = [regex] '(?s)<Mods\s*/>|<Mods>.*?</Mods>'
    $count = $element.Matches($text).Count
    if ($count -ne 1) { throw "the world has $count Mods elements, expected one" }
    $items = foreach ($mod in $mods) {
        $name = [System.Security.SecurityElement]::Escape($mod)
        "    <ModItem FriendlyName=`"$name`">`n      <Name>$name</Name>`n      <PublishedServiceName>Steam</PublishedServiceName>`n    </ModItem>`n"
    }
    $list = "<Mods>`n" + (-join $items) + '  </Mods>'
    return $element.Replace($text, { param($m) $list })
}

# Holds what a content check found against the lines someone accepted with a reason.
# $lines: the messages of the content load, of which the warnings count, and the lines of
# Places.txt and Pieces.txt, of which those with " OVER: " count.
# $accepted, one of these forms each, besides blank lines and comments that start with #:
#   <whole text of a warning> | <reason>
#   <structure>[ > <piece>]: <limit>[ up to <bound>] | <reason>
# Without a piece the second is about the structure's own piece alone. A structure or
# a piece in a pose that turns it has ", pose <number>" after its id, and a line without that is
# not about it. A limit with a figure needs a bound, as the figure differs from run to run; the
# others can't have one.
# Returns @{ New = the lines that are not accepted, a line over limits with only those that
# are not; Unused = the accepted lines that nothing found }.
# Throws for an accepted line of another form, one without a reason among them.
function Get-Unaccepted([string[]] $lines, [string[]] $accepted) {
    $invariant = [System.Globalization.CultureInfo]::InvariantCulture
    $figures = 'moved', 'turned', 'static moved', 'static turned', 'others moved', 'still moving', 'blocks lost', 'grids missing', 'grids unlinked', 'static lost', 'sites missed', 'no room'
    $plain = 'dropped', 'no place', 'nowhere', 'never stood'
    $entries = @()
    foreach ($line in $accepted) {
        if (-not $line -or $line.Trim().Length -eq 0 -or $line.StartsWith('#')) { continue }
        $bar = $line.LastIndexOf(' | ')
        if ($bar -lt 0 -or $line.Substring($bar + 3).Trim().Length -eq 0) { throw "an accepted line has no reason: $line" }
        $what = $line.Substring(0, $bar)
        if ($what.StartsWith('WARNING ')) {
            $entries += @{ Line = $line; Key = $what; Bound = $null; Used = $false }
            continue
        }
        $form = [regex]::Match($what, '^([^>:]+?)(?: > ([^>:]+?))?: (.+?)(?: up to (\d+(?:\.\d+)?))?$')
        if (-not $form.Success) { throw "an accepted line is neither a warning nor a limit: $line" }
        $limit = $form.Groups[3].Value
        $bound = $null
        if ($form.Groups[4].Success) { $bound = [double]::Parse($form.Groups[4].Value, $invariant) }
        if ($figures -ccontains $limit) { if ($null -eq $bound) { throw "an accepted limit needs a bound, as in '$limit up to 1.5': $line" } }
        elseif ($plain -ccontains $limit) { if ($null -ne $bound) { throw "an accepted limit has a bound where there is no figure: $line" } }
        else { throw "an accepted line has a limit that is not known, '$limit': $line" }
        $entries += @{ Line = $line; Key = "$($form.Groups[1].Value) > $($form.Groups[2].Value): $limit"; Bound = $bound; Used = $false }
    }

    $new = @()
    foreach ($line in $lines) {
        if ($line.StartsWith('WARNING ')) {
            $same = @($entries | Where-Object { $_.Key -ceq $line })
            foreach ($entry in $same) { $entry.Used = $true }
            if ($same.Count -eq 0) { $new += $line }
            continue
        }
        $at = $line.LastIndexOf(' OVER: ')
        if ($at -lt 0) { continue }
        $head = $line.Substring(0, $at)
        $structure = [regex]::Match($head, '^[^,:]+(?:, pose \d+)?').Value
        # "piece 0 <id>:" is the structure's own. One without a place has no number.
        $of = ''
        if ($head -cmatch '^[^:]*?, piece ([^:]+): (dropped|no place)\b') { $of = $Matches[1] }
        elseif ($head -cmatch '^[^:]*?, piece (\d+) ([^:]+):' -and $Matches[1] -ne '0') { $of = $Matches[2] }
        # A slot of a theme goes by its number too: "Theme Hangar, piece slot 1 Aircraft:".
        elseif ($structure.StartsWith('Theme ') -and $head -cmatch '^[^:]*?, piece ((?:slot \d+|anchor) [^:]+):') { $of = $Matches[1] }
        $left = @()
        foreach ($over in $line.Substring($at + 7) -split '; ') {
            $figure = [regex]::Match($over, "^(.+?) (\d+(?:\.\d+)?)(?: m/s| m| %|$([char]0xB0))?$")
            $limit = if ($figure.Success) { $figure.Groups[1].Value } else { $over }
            $covered = $false
            foreach ($entry in $entries) {
                if ($entry.Key -cne "$structure > ${of}: $limit") { continue }
                $entry.Used = $true
                if (-not $figure.Success -or [double]::Parse($figure.Groups[2].Value, $invariant) -le $entry.Bound) { $covered = $true }
            }
            if (-not $covered) { $left += $over }
        }
        if ($left.Count -gt 0) { $new += "$head OVER: $($left -join '; ')" }
    }
    return @{ New = $new; Unused = @($entries | Where-Object { -not $_.Used } | ForEach-Object { $_.Line }) }
}

# Problems of a content mod's files, before a server is started for them. $mod: its folder.
# $schema: the path of Scrapyard.xsd. The manifest and every file it lists must be there and
# hold to the schema, and no structure, pool or theme may have an id that the lines of a content check or
# its request can't hold: those with a comma, a colon, '=', '|' or '>'.
function Get-ContentFileProblems([string] $mod, [string] $schema) {
    $schemas = New-Object System.Xml.Schema.XmlSchemaSet
    $schemas.XmlResolver = $null
    $schemas.Add($null, (Resolve-Path -LiteralPath $schema).ProviderPath) | Out-Null
    $files = @('Scrapyard/Manifest.xml')
    for ($i = 0; $i -lt $files.Count; $i++) {
        $path = Join-Path $mod $files[$i]
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { "$($files[$i]): the file is not there"; continue }
        $settings = New-Object System.Xml.XmlReaderSettings
        $settings.ValidationType = 'Schema'
        $settings.Schemas = $schemas
        # Without this a file whose root is in a namespace the schema does not know passes unseen.
        $settings.ValidationFlags = $settings.ValidationFlags -bor [System.Xml.Schema.XmlSchemaValidationFlags]::ReportValidationWarnings
        $found = New-Object System.Collections.Generic.List[string]
        $file = $files[$i]
        $settings.add_ValidationEventHandler({ param($from, $e) $found.Add("${file}($($e.Exception.LineNumber)): $($e.Message)") }.GetNewClosure())
        $document = New-Object System.Xml.XmlDocument
        $reader = [System.Xml.XmlReader]::Create($path, $settings)
        try { $document.Load($reader) } catch { "${file}: $($_.Exception.GetBaseException().Message)"; continue } finally { $reader.Dispose() }
        $found
        if ($i -eq 0) { $files += @($document.SelectNodes('/ScrapyardManifest/File') | ForEach-Object { $_.InnerText.Trim() }) }
        foreach ($node in $document.SelectNodes('//Structure | //Entry | //Pool | //Theme')) {
            $id = if ($node.HasAttribute('Id')) { $node.GetAttribute('Id') } else { $node.GetAttribute('Prefab') }
            if ($id -match '[,:=|>]') { "${file}: the id '$id' has a '$($Matches[0])', which the check can't handle" }
        }
    }
}
