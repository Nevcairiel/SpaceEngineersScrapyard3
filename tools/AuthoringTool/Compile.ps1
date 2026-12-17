# Run in a private 32-bit process. Leave the game installation untouched.
param([string] $Builder, [string] $Work)
$ErrorActionPreference = 'Stop'
$folder = Split-Path $Builder
$editor = (Resolve-Path "$folder\..\..\Bin").Path
$env:PATH = "$folder;$editor;$env:PATH"
[Environment]::CurrentDirectory = $Work
$assembly = [Reflection.Assembly]::LoadFrom($Builder)
[void][Reflection.Assembly]::LoadFrom("$editor\VRage.Platform.Windows.dll")
[VRage.Platform.Windows.MyVRageWindows]::Init('SYMeter', $null, $Work, $false, $false)
$arguments = [string[]]@("/s:$Work\SYMeter.fbx", "/o:$Work\Content\Models", '/m:SYMeter.fbx', '/f', '/gss:false', '/pbrMaterial')
exit $assembly.EntryPoint.Invoke($null, (, $arguments))
