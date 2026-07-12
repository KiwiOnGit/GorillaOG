param(
    [Parameter(Mandatory = $true)]
    [string]$AssetRipperUnityProject,
    [string]$UnityEditor = 'C:\Program Files\Unity\Hub\Editor\2021.3.33f1\Editor\Unity.exe',
    [string]$Destination = (Join-Path $PSScriptRoot 'RuntimeAssets\Models')
)

$ErrorActionPreference = 'Stop'
$source = Join-Path (Resolve-Path -LiteralPath $AssetRipperUnityProject).Path 'ExportedProject\Assets\Mesh'
if (-not (Test-Path -LiteralPath $source)) { throw "AssetRipper Mesh directory was not found: $source" }
if (-not (Test-Path -LiteralPath $UnityEditor)) { throw "Unity editor was not found: $UnityEditor" }

$project = Join-Path $PSScriptRoot '.mesh-export'
$meshDestination = Join-Path $project 'Assets\OldMeshes'
if (-not (Test-Path -LiteralPath $meshDestination)) {
    Copy-Item -LiteralPath $source -Destination $meshDestination -Recurse
}
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$log = Join-Path $PSScriptRoot '.analysis\mesh-export.log'
New-Item -ItemType Directory -Force -Path (Split-Path $log) | Out-Null

$process = Start-Process -FilePath $UnityEditor -ArgumentList @(
    '-batchmode', '-nographics', '-quit',
    '-projectPath', ('"' + $project + '"'),
    '-executeMethod', 'GorillaOGMeshExporter.Export',
    '-gorillaOgOutput', ('"' + (Resolve-Path -LiteralPath $Destination).Path + '"'),
    '-logFile', ('"' + $log + '"')
) -Wait -PassThru -WindowStyle Hidden

Get-Content -LiteralPath $log | Select-String 'GorillaOG mesh export complete|Could not export mesh'
if ($process.ExitCode -ne 0) { throw "Unity mesh conversion failed with exit code $($process.ExitCode). See $log" }
