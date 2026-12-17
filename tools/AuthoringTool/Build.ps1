# Rebuild from source outside the mod. Only copy the runtime files on success.
param(
    [string] $Game = 'E:\Games\Steam\steamapps\common\SpaceEngineers',
    [string] $Blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe',
    [string] $Output = "$PSScriptRoot\..\..\mods\ScrapyardCore"
)
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) ('SYMeter-' + [guid]::NewGuid())
$models = "$work\Content\Models"
$textures = "$work\Content\Textures"
New-Item -ItemType Directory -Path $models,$textures,"$work\Materials" | Out-Null
Write-Output "Intermediate files in $work"
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
Push-Location $work
try {
    & $Blender --background --factory-startup --python-exit-code 1 --python "$PSScriptRoot\Meter.py" -- $work
    if ($LASTEXITCODE) { throw 'Blender failed' }
    foreach ($name in 'SYMeter.png','SYMeter_cm.tga','SYMeter_ng.tga','SYMeter_add.tga') {
        $format = if ($name -notmatch '_ng') { 'BC7_UNORM_SRGB' } else { 'BC7_UNORM' }
        [string[]] $options = if ($name -match '\.tga$') { @('-sepalpha') } else { @() }
        & "$Game\Tools\TexturePacking\Tools\texconv.exe" -f $format -o $textures @options $name
        if ($LASTEXITCODE) { throw "Texture conversion failed for $name" }
    }
    Copy-Item "$PSScriptRoot\SYMeter.xml" $work
    # The standalone x86 builder needs the VRage editor platform before starting Havok.
    $builder = "$Game\Tools\VRageEditor\Plugins\ModelBuilder\MwmBuilder.exe"
    $buildLog = & "$env:windir\SysWOW64\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -File "$PSScriptRoot\Compile.ps1" $builder $work
    $buildLog
    if ($LASTEXITCODE -or $buildLog -match "ERROR:" -or !(Test-Path "$models\SYMeter.mwm")) { throw 'Model build failed' }
    New-Item -ItemType Directory -Force -Path "$Output\Models","$Output\Textures" | Out-Null
    Copy-Item "$models\SYMeter.mwm" "$Output\Models"
    foreach ($name in 'SYMeter','SYMeter_cm','SYMeter_ng','SYMeter_add') {
        Copy-Item "$textures\$name.dds" "$Output\Textures\$name.dds"
    }
} finally { Pop-Location }
