<#
.SYNOPSIS
    Stages the package of a test item, and checks or uploads it.

.DESCRIPTION
    Read docs\Testing.md, "Workshop", first. Hendrik approves each upload: the package and
    the item.

    -Mode stage writes the package into <Staging>\<Item>, from the last commit and not from
    the working copy, and its manifest beside it. Then it lists the files and prints the
    SHA-256 of the manifest. Every other mode takes that as -Approved, so that what goes up
    is what was approved. Those modes are the ones of projects\WorkshopUpload, which are
    described in docs\notes\testing.md.

    Account ids are masked in the output. Exit code 0: done. 1: refused or failed.

.PARAMETER Staging
    A folder outside the repository. The mode stage makes it, and refuses if it already has
    a package of the item.

.PARAMETER Approved
    The SHA-256 of the manifest, as the mode stage printed it.

.EXAMPLE
    powershell -File tools\Workshop\Publish-TestItem.ps1 -Mode stage -Item ScrapyardCore -Staging C:\Temp\Upload
.EXAMPLE
    powershell -File tools\Workshop\Publish-TestItem.ps1 -Mode verify -Item ScrapyardCore -Staging C:\Temp\Upload -Approved <SHA-256>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('stage', 'inspect', 'verify', 'update', 'preflight', 'allocate', 'submit-empty')] [string] $Mode,
    [Parameter(Mandatory)] [ValidateSet('ScrapyardCore', 'ScrapyardExample')] [string] $Item,
    [Parameter(Mandatory)] [string] $Staging,
    [string] $Approved
)

$ErrorActionPreference = 'Stop'

function Exit-Refused([string] $why) {
    Write-Host "error: $why" -ForegroundColor Red
    exit 1
}

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$registry = Join-Path $PSScriptRoot 'WorkshopTestItems.json'
$project = Join-Path $repoRoot 'projects\WorkshopUpload'
$Staging = [System.IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Staging)).TrimEnd('\')
$package = Join-Path $Staging $Item
$manifest = "$package.sha256"

if ("$Staging\".StartsWith("$repoRoot\", [System.StringComparison]::OrdinalIgnoreCase)) { Exit-Refused 'the staging folder is inside the repository' }

if ($Mode -eq 'stage') {
    if ((Test-Path -LiteralPath $package) -or (Test-Path -LiteralPath $manifest)) { Exit-Refused "there is a package already: $package" }
    New-Item -ItemType Directory -Force -Path $package | Out-Null
    $archive = "$package.zip"
    & git -C $repoRoot archive --format=zip -o $archive "HEAD:mods/$Item"
    if ($LASTEXITCODE -ne 0) { Exit-Refused 'git archive failed' }
    Expand-Archive -LiteralPath $archive -DestinationPath $package
    Remove-Item -LiteralPath $archive
    # Git tracks this one only to keep a folder. What the game and its Mods screen write isn't tracked.
    Get-ChildItem -LiteralPath $package -Recurse -Force -File -Filter '.gitkeep' | Remove-Item -Force

    $files = @(Get-ChildItem -LiteralPath $package -Recurse -Force -File | Sort-Object FullName)
    $lines = @($files | ForEach-Object { "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash)  $($_.FullName.Substring($package.Length + 1))" })
    [System.IO.File]::WriteAllLines($manifest, [string[]] $lines)
    $Approved = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash
    $files | ForEach-Object { Write-Host ("{0,10:n0}  {1}" -f $_.Length, $_.FullName.Substring($package.Length + 1)) }
    Write-Host "commit $(& git -C $repoRoot rev-parse HEAD)"
    Write-Host "manifest $Approved"
    $Mode = 'inspect'
}
if (-not $Approved) { Exit-Refused 'the SHA-256 of the approved manifest is missing: -Approved' }
if ($Mode -in 'update', 'submit-empty' -and (Get-Process -Name 'Torch.Server' -ErrorAction SilentlyContinue)) {
    Exit-Refused 'a Torch server runs'
}

# Native programs write to the error stream without having failed.
$ErrorActionPreference = 'Continue'
$built = & dotnet build $project -c Release -v q --nologo 2>&1
if ($LASTEXITCODE -ne 0) { $built | Write-Host; Exit-Refused 'the upload tool does not build' }
$folder = Join-Path $project 'bin\x64\Release\net48'
# Steam looks for steam_appid.txt in the current folder.
Push-Location $folder
try {
    & (Join-Path $folder 'WorkshopUpload.exe') $Mode $registry $Item $Staging $Approved 2>&1 |
        Where-Object { "$_" -notmatch 'SteamInternal|breakpad' } |
        ForEach-Object { "$_" -replace '\b\d{17,20}\b', '[id]' } | Write-Host
    $code = $LASTEXITCODE
} finally {
    Pop-Location
}
if ($code -ne 0) { Exit-Refused "$Mode failed" }
exit 0
