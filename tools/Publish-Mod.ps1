<#
.SYNOPSIS
    Stages a mod for the Workshop, and checks or uploads what was staged.

.DESCRIPTION
    How to use it is in projects\WorkshopUpload\README.md. For Scrapyard read docs\Testing.md,
    "Workshop", first: its rules and items are there. This script knows none of the items.

    -Mode stage writes the mod into the folder -Package, from the last commit and not from the
    working copy, and its manifest beside it as <Package>.sha256. Each prefab file gets a fresh
    .sbcB5 beside it, and without all of them there is no package. Then it lists the files and
    prints the SHA-256 of the manifest. Every other mode takes that as -Approved, so that what
    goes up is what was approved. Those modes are the ones of projects\WorkshopUpload, which
    are described in projects\WorkshopUpload\README.md.

    Account ids are masked in the output. Exit code 0: done. 1: refused or failed.

.PARAMETER Mod
    For stage: the mod's folder. It can be in any repository.

.PARAMETER Package
    The folder of the package, outside the mod's repository and this one. The mode stage makes
    it, and refuses if it is there already.

.PARAMETER Approved
    The SHA-256 of the manifest, as the mode stage printed it.

.PARAMETER Id
    The item's id on the Workshop.

.PARAMETER Title
    The item's title. An upload is refused when the item with the id has another one.

.PARAMETER Description
    The item's description. Needed for submit-empty. Without it an update leaves it as it is.

.PARAMETER Preview
    For update and submit-empty: the item's preview image, a JPG, PNG or GIF under 1 MB. Without
    it the item keeps the one it has.

.PARAMETER ChangeNote
    For update and submit-empty: a text file in UTF-8 with what players read about this update
    under Change Notes. Without it the note of the update stays empty.

.EXAMPLE
    powershell -File tools\Publish-Mod.ps1 -Mode stage -Mod mods\ScrapyardCore -Package C:\Temp\Core
.EXAMPLE
    powershell -File tools\Publish-Mod.ps1 -Mode verify -Package C:\Temp\Core -Approved <SHA-256> -Id <id> -Title "<title>"
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('stage', 'inspect', 'verify', 'update', 'preflight', 'allocate', 'submit-empty')] [string] $Mode,
    [Parameter(Mandatory)] [string] $Package,
    [string] $Mod,
    [string] $Approved,
    [string] $Id,
    [string] $Title,
    [string] $Description,
    [string] $Preview,
    [string] $ChangeNote
)

$ErrorActionPreference = 'Stop'

function Exit-Refused([string] $why) {
    Write-Host "error: $why" -ForegroundColor Red
    exit 1
}

# Absolute and with PowerShell's idea of the current folder, which .NET doesn't share.
function Get-FullPath([string] $path) {
    return [System.IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path)).TrimEnd('\')
}

function Test-Inside([string] $path, [string] $folder) {
    return "$path\".StartsWith("$folder\", [System.StringComparison]::OrdinalIgnoreCase)
}

# Builds one of the programs in projects and runs it. Returns whether it did what was asked.
function Invoke-Project([string] $name, [string[]] $arguments) {
    # Native programs write to the error stream without having failed.
    $ErrorActionPreference = 'Continue'
    $project = Join-Path $repoRoot "projects\$name"
    $built = & dotnet build $project -c Release -v q --nologo 2>&1
    if ($LASTEXITCODE -ne 0) { $built | Write-Host; Write-Host "$name does not build"; return $false }
    $folder = Join-Path $project 'bin\x64\Release\net48'
    # Steam looks for steam_appid.txt in the current folder.
    Push-Location $folder
    try {
        & (Join-Path $folder "$name.exe") @arguments 2>&1 |
            Where-Object { "$_" -notmatch 'SteamInternal|breakpad' } |
            ForEach-Object { "$_" -replace '\b\d{17,20}\b', '[id]' } | Write-Host
        return $LASTEXITCODE -eq 0
    } finally {
        Pop-Location
    }
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$Package = Get-FullPath $Package
$manifest = "$Package.sha256"
if (Test-Inside $Package $repoRoot) { Exit-Refused 'the package is inside this repository' }

if ($Mode -eq 'stage') {
    if (-not $Mod) { Exit-Refused 'stage needs -Mod' }
    $Mod = Get-FullPath $Mod
    if (-not (Test-Path -LiteralPath $Mod -PathType Container)) { Exit-Refused "no such folder: $Mod" }
    $archive = "$Package.zip"
    foreach ($path in $Package, $manifest, $archive) {
        if (Test-Path -LiteralPath $path) { Exit-Refused "there is something already: $path" }
    }
    $top = & git -C $Mod rev-parse --show-toplevel
    if ($LASTEXITCODE -ne 0) { Exit-Refused "not in a git repository: $Mod" }
    if (Test-Inside $Package (Get-FullPath $top)) { Exit-Refused "the package is inside the mod's repository" }
    $prefix = "$(& git -C $Mod rev-parse --show-prefix)".TrimEnd('/')

    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Package) | Out-Null
    & git -C $top archive --format=zip -o $archive "HEAD:$prefix"
    if ($LASTEXITCODE -ne 0) {
        if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
        Exit-Refused "the last commit has nothing at $Mod"
    }
    Expand-Archive -LiteralPath $archive -DestinationPath $Package
    Remove-Item -LiteralPath $archive
    # What only keeps a folder in git, and what the Mods screen and the game write into a mod.
    Get-ChildItem -LiteralPath $Package -Recurse -Force -File |
        Where-Object { $_.Name -in '.gitkeep', 'modinfo.sbmi' -or $_.Extension -eq '.sbcB5' } | Remove-Item -Force
    # The game reads only these, and an update leaves old ones where they are. In the package they replace them.
    if (-not (Invoke-Project 'PrefabCaches' @($Package))) {
        Remove-Item -LiteralPath $Package -Recurse -Force
        Exit-Refused 'the .sbcB5 files of the prefabs could not be written'
    }

    $files = @(Get-ChildItem -LiteralPath $Package -Recurse -Force -File | Sort-Object FullName)
    $lines = @($files | ForEach-Object { "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash)  $($_.FullName.Substring($Package.Length + 1))" })
    [System.IO.File]::WriteAllLines($manifest, [string[]] $lines)
    $Approved = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash
    $files | ForEach-Object { Write-Host ("{0,10:n0}  {1}" -f $_.Length, $_.FullName.Substring($Package.Length + 1)) }
    Write-Host "mod $Mod, commit $(& git -C $top rev-parse HEAD)"
    $changed = @(& git -C $Mod status --porcelain -- .).Count
    if ($changed) { Write-Host "NOT in the package: $changed paths of the mod that are changed or new since that commit" -ForegroundColor Yellow }
    Write-Host "manifest $Approved"
    $Mode = 'inspect'
}
if (-not $Approved) { Exit-Refused 'the SHA-256 of the approved manifest is missing: -Approved' }
if ($Mode -in 'update', 'submit-empty' -and (Get-Process -Name 'Torch.Server' -ErrorAction SilentlyContinue)) {
    Exit-Refused 'a Torch server runs'
}
if ($Preview) { $Preview = Get-FullPath $Preview }
if ($ChangeNote) { $ChangeNote = Get-FullPath $ChangeNote }
$options = @('--package', $Package, '--manifest', $Approved)
foreach ($option in @('--id', $Id), @('--title', $Title), @('--description', $Description), @('--preview', $Preview), @('--change-note', $ChangeNote)) {
    # PowerShell 5 would pass both on wrongly.
    if ($option[1].Contains('"') -or $option[1].EndsWith('\')) { Exit-Refused "no quotes and no \ at the end in $($option[0])" }
    if ($option[1]) { $options += $option }
}

if (-not (Invoke-Project 'WorkshopUpload' (@($Mode) + $options))) { Exit-Refused "$Mode failed" }
exit 0
