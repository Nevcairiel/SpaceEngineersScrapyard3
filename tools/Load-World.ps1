<#
.SYNOPSIS
    Loads a copy of a world once on the Torch dev server, with the shipped mods and no case,
    and tells whether it came through.

.DESCRIPTION
    For a world made with Stage-Tour.py, before anyone plays it, and for one that an older
    build saved. The world itself is only read. Its copy goes into the server's saves and
    stays there to be looked at. It is named after the session, as the game looks for the
    world's settings under that name, and replaces a save that is there under it.

    The core and the content mod come from the working copies, under the names in the world's
    list of mods, which must have both. The game's prefab caches (*.sbcB5) in them are deleted.
    The server runs for a while after the load and is then stopped, which saves.

    Exit code 0: loaded, saved, no grid lost, the engine read its content, and no error of a
                 mod, the content or the engine in the log.
              1: one of these is not so.
              2: the run itself failed.
    The last line of output is "RESULT: passed", "RESULT: failed" or
    "RESULT: run failed: <why>".

.PARAMETER World
    The folder of the world.

.PARAMETER Mod
    The folder of the content mod in the world's list, the one with Scrapyard\Manifest.xml in it.

.PARAMETER ServerPath
    The Torch dev server's folder. Default: the environment variable SCRAPYARD_TORCH, else
    the folder SY-Torch-DevServer next to this repository.

.PARAMETER RunSeconds
    How long the world runs after it is loaded.

.PARAMETER TimeoutSeconds
    How long to wait for the load.

.PARAMETER ShowServer
    Show the server's console window.

.EXAMPLE
    powershell -File tools\Load-World.ps1 -World "C:\Temp\SY Tour" -Mod mods\ScrapyardExample
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $World,
    [Parameter(Mandatory)] [string] $Mod,
    [string] $ServerPath = $env:SCRAPYARD_TORCH,
    [int] $RunSeconds = 60,
    [int] $TimeoutSeconds = 300,
    [switch] $ShowServer
)

$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'RunChecks.ps1')
. (Join-Path $PSScriptRoot 'DevServer.ps1')

trap {
    Write-Host $_.InvocationInfo.PositionMessage
    Exit-RunFailed $_.Exception.Message
}

# The entity ids of the world's grids. A grid's own is the first one in it.
function Get-GridIds([string] $of) {
    $sector = [System.IO.File]::ReadAllText((Join-Path $of 'SANDBOX_0_0_0_.sbs'))
    return [regex]::Matches($sector, '(?s)<MyObjectBuilder_EntityBase xsi:type="MyObjectBuilder_CubeGrid">.*?<EntityId>(-?\d+)</EntityId>') |
        ForEach-Object { $_.Groups[1].Value }
}

$World = (Resolve-Path -LiteralPath $World).ProviderPath.TrimEnd('\')
$Mod = (Resolve-Path -LiteralPath $Mod).ProviderPath.TrimEnd('\')
$modId = ([xml][System.IO.File]::ReadAllText((Join-Path $Mod 'Scrapyard\Manifest.xml'))).DocumentElement.GetAttribute('Id')
if (-not $modId) { Exit-RunFailed "the manifest in $Mod has no Id" }

# The game takes the mods and the session's name from the second file when it is there, the
# name only if it has one (MyLocalCache.LoadCheckpoint).
$checkpoint = ([xml][System.IO.File]::ReadAllText((Join-Path $World 'Sandbox.sbc'))).DocumentElement
$mods = $checkpoint.SelectNodes('Mods/ModItem/Name')
$sessionName = "$($checkpoint.SessionName)"
$configFile = Join-Path $World 'Sandbox_config.sbc'
if (Test-Path -LiteralPath $configFile) {
    $config = ([xml][System.IO.File]::ReadAllText($configFile)).DocumentElement
    $mods = $config.SelectNodes('Mods/ModItem/Name')
    if ("$($config.SessionName)") { $sessionName = "$($config.SessionName)" }
}
$listed = @($mods | ForEach-Object { $_.InnerText })
foreach ($name in 'ScrapyardCore', $modId) {
    if ($listed -cnotcontains $name) { Exit-RunFailed "the world's list of mods has no '$name': $($listed -join ', ')" }
}
if (-not $sessionName -or $sessionName -ne $sessionName.Trim(' .') -or $sessionName.IndexOfAny([System.IO.Path]::GetInvalidFileNameChars()) -ge 0) {
    Exit-RunFailed "the session's name can't be a folder: '$sessionName'"
}

Write-Source
Initialize-Server $ServerPath 'MOD_(CRITICAL_)?ERROR: '
$modsFolder = Join-Path $instance 'Mods'
& (Join-Path $PSScriptRoot 'Link-Mods.ps1') -GameModsPath $modsFolder | Out-Null
if ($LASTEXITCODE -ne 0) { Exit-RunFailed 'the mods could not be linked' }

# One of this repository's mods is linked by now, and stays so.
$link = Join-Path $modsFolder $modId
$linked = Get-ItemOrNull $link
if ($linked) {
    if (-not (Test-IsLink $linked) -or (Get-NormalPath @($linked.Target)[0]) -ne (Get-NormalPath $Mod)) { Exit-RunFailed "in the way: $link" }
}

# The game reads such a cache whatever its date, so an edited prefab would come in its old form.
Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'mods'), $Mod -Recurse -File -Filter *.sbcB5 | Remove-Item -Force

$copy = Join-Path $instance (Join-Path 'Saves' $sessionName)
# Also a backup in the save of that name, which would go with it.
$from = "$(Get-NormalPath $World)\"
$to = "$(Get-NormalPath $copy)\"
if ($from.StartsWith($to, 'OrdinalIgnoreCase') -or $to.StartsWith($from, 'OrdinalIgnoreCase')) {
    Exit-RunFailed "the world is where its copy would go, copy it elsewhere first: $copy"
}
if ((Split-Path -Leaf $World) -ne $sessionName) {
    Write-Host "NOTE: the world's folder is not named '$sessionName'. Played from there it takes its settings from the save of that name" -ForegroundColor Yellow
}
# Copied before the old one goes: the world could be that one under another path.
$new = "$copy.new"
if (Test-Path -LiteralPath $new) { Remove-Item -LiteralPath $new -Recurse -Force }
Copy-Item -LiteralPath $World -Destination $new -Recurse
if (Test-Path -LiteralPath $copy) { Remove-Item -LiteralPath $copy -Recurse -Force }
Move-Item -LiteralPath $new -Destination $copy
$before = @(Get-GridIds $copy)

$ready = $false
$saved = $false
try {
    if (-not $linked) { New-Item -ItemType Junction -Path $link -Target $Mod | Out-Null }
    Set-ServerWorld $copy
    Write-Step 'Load'
    Start-Server
    try {
        while (-not $ready -and -not $server.HasExited -and $stopwatch.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
            Start-Sleep -Seconds 1
            $ready = (Get-RunLog) -match 'Game ready'
        }
        if ($ready) {
            Start-Sleep -Seconds $RunSeconds
            $asked = [DateTime]::UtcNow
            Stop-Server
            $saved = (Get-Item -LiteralPath (Join-Path $copy 'SANDBOX_0_0_0_.sbs')).LastWriteTimeUtc -gt $asked
        }
    } finally {
        End-Server
    }
} finally {
    if (-not $linked -and (Get-ItemOrNull $link)) { Remove-Link $link }
}
if (-not $ready) { Exit-RunFailed 'the world was not loaded' }

Write-Step 'Result'
$lines = (Get-RunLog) -split "`n"
$after = @(Get-GridIds $copy)
$lost = @($before | Where-Object { $after -notcontains $_ })
$modErrors = @(Get-ModErrorLines $lines)
# What the content's own messages look like, with the capitals.
$engineErrors = @(Get-EngineErrors $lines) + @($lines | Where-Object { $_ -cmatch 'Scrapyard: ERROR ' })
$contentRead = @($lines | Where-Object { $_ -cmatch 'Scrapyard content: ' })
Write-Host "the copy: $copy"
Write-Host "loaded: $(@($lines | Where-Object { $_ -match 'Loading session:' } | ForEach-Object { $_.Trim() }) -join '; ')"
if ($contentRead) { $contentRead | ForEach-Object { Write-Host $_.Trim() } } else { Write-Host 'the engine did not run: no line about its content' }
@($lines | Where-Object { $_ -cmatch 'Scrapyard: director: started' }) | ForEach-Object { Write-Host $_.Trim() }
Write-Host "saved by the stop: $saved"
Write-Host "grids: $($before.Count) before, $($after.Count) after, $($lost.Count) lost$(if ($lost) { ": $($lost -join ', ')" })"
if ($modErrors) { $modErrors | ForEach-Object { Write-Host $_ } }
if ($engineErrors) { Write-EngineErrors $engineErrors }

Write-Host ''
if ($saved -and $contentRead -and -not $lost -and -not $modErrors -and -not $engineErrors) {
    Write-Host 'RESULT: passed' -ForegroundColor Green
    exit 0
}
Write-Host 'RESULT: failed' -ForegroundColor Red
exit 1
