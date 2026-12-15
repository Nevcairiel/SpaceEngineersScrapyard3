# Exercise the empty-server activity checks without starting Torch.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/RunChecks.ps1"
$start = @('Keen: Loading session: SYTest', 'Keen: Scrapyard: director: started, on, 1 planets')
$zero = 'Keen: Scrapyard tests: session jobs started=0'
$good = $start + $zero
if (@(Get-DirectorProblems ($good + $good) 2).Count) { throw 'Rejected a clean run' }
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
}
Write-Output 'Passed clean log and 12 invalid two-session logs'
