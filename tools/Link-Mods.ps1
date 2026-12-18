<#
.SYNOPSIS
    Links the mods of this repository into the game's Mods folder.

.DESCRIPTION
    Creates directory junctions, which need no admin rights:
      <GameModsPath>\ScrapyardCore     -> mods\ScrapyardCore
      <GameModsPath>\ScrapyardExample       -> mods\ScrapyardExample
      <GameModsPath>\ScrapyardExampleAddOn  -> mods\ScrapyardExampleAddOn
      <GameModsPath>\ScrapyardTests    -> mods\ScrapyardTests
    and, inside the testing mod, a link to the core's scripts, so the game compiles the
    core and the in-game tests into one assembly:
      mods\ScrapyardTests\Data\Scripts\ScrapyardTests\Core -> mods\ScrapyardCore\Data\Scripts\Scrapyard
    and a link to the core's prefabs (the engine's placeholders), because the core mod itself
    is not loaded next to the testing mod:
      mods\ScrapyardTests\Data\Prefabs\Core -> mods\ScrapyardCore\Data\Prefabs
    and links to the core's authoring definitions, models and textures, which the testing
    mod needs at the same paths at run time:
      mods\ScrapyardTests\Data\Authoring -> mods\ScrapyardCore\Data\Authoring
      mods\ScrapyardTests\Models         -> mods\ScrapyardCore\Models
      mods\ScrapyardTests\Textures       -> mods\ScrapyardCore\Textures

    A real folder or file in the way is never touched. Removing a link never deletes what
    it points to.

.PARAMETER GameModsPath
    The game's Mods folder. Default: %AppData%\SpaceEngineers\Mods.

.PARAMETER Remove
    Remove the links instead of creating them.
#>
[CmdletBinding()]
param(
    [string] $GameModsPath = (Join-Path $env:APPDATA 'SpaceEngineers\Mods'),
    [switch] $Remove
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$modsRoot = Join-Path $repoRoot 'mods'

# PowerShell and .NET resolve a relative path against different folders after a cd. Make the
# path absolute once, PowerShell's way, so every later call means the same folder.
$GameModsPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($GameModsPath)

if (-not (Test-Path -LiteralPath $GameModsPath -PathType Container)) {
    Write-Host "error: the game's Mods folder does not exist: $GameModsPath" -ForegroundColor Red
    exit 1
}

$links = @(
    @{ Link = Join-Path $GameModsPath 'ScrapyardCore';    Target = Join-Path $modsRoot 'ScrapyardCore' }
    @{ Link = Join-Path $GameModsPath 'ScrapyardExample'; Target = Join-Path $modsRoot 'ScrapyardExample' }
    @{ Link = Join-Path $GameModsPath 'ScrapyardExampleAddOn'; Target = Join-Path $modsRoot 'ScrapyardExampleAddOn' }
    @{ Link = Join-Path $GameModsPath 'ScrapyardTests';   Target = Join-Path $modsRoot 'ScrapyardTests' }
    @{ Link = Join-Path $modsRoot 'ScrapyardTests\Data\Scripts\ScrapyardTests\Core'
       Target = Join-Path $modsRoot 'ScrapyardCore\Data\Scripts\Scrapyard' }
    @{ Link = Join-Path $modsRoot 'ScrapyardTests\Data\Authoring'
       Target = Join-Path $modsRoot 'ScrapyardCore\Data\Authoring' }
    @{ Link = Join-Path $modsRoot 'ScrapyardTests\Models'
       Target = Join-Path $modsRoot 'ScrapyardCore\Models' }
    @{ Link = Join-Path $modsRoot 'ScrapyardTests\Textures'
       Target = Join-Path $modsRoot 'ScrapyardCore\Textures' }
    @{ Link = Join-Path $modsRoot 'ScrapyardTests\Data\Prefabs\Core'
       Target = Join-Path $modsRoot 'ScrapyardCore\Data\Prefabs' }
)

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

# Deletes the link itself. The non-recursive delete can't reach into the target.
function Remove-Link([string] $path) {
    [System.IO.Directory]::Delete($path, $false)
}

$failed = $false

foreach ($entry in $links) {
    $link = $entry.Link
    $target = Get-NormalPath $entry.Target
    $item = Get-ItemOrNull $link

    if ($item -and -not (Test-IsLink $item)) {
        Write-Host "error: a real file or folder is in the way, left untouched: $link" -ForegroundColor Red
        $failed = $true
        continue
    }

    if ($Remove) {
        if ($item) {
            Remove-Link $link
            Write-Host "removed: $link"
        } else {
            Write-Host "ok (no link): $link"
        }
        continue
    }

    if (-not (Test-Path -LiteralPath $target -PathType Container)) {
        Write-Host "error: the folder to link to does not exist: $target" -ForegroundColor Red
        $failed = $true
        continue
    }

    if ($item) {
        $current = @($item.Target)[0]
        if ($current -and (Get-NormalPath $current) -eq $target) {
            Write-Host "ok: $link"
            continue
        }
        Remove-Link $link
        Write-Host "replaced (pointed to $current): $link"
    }

    $parent = Split-Path -Parent $link
    if (-not (Test-Path -LiteralPath $parent -PathType Container)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }
    New-Item -ItemType Junction -Path $link -Target $target | Out-Null
    Write-Host "linked: $link -> $target"
}

if ($failed) { exit 1 }
exit 0
