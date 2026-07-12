param(
    [string]$GorillaTagDir = 'C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag',
    [string]$Assets = (Join-Path $PSScriptRoot 'RuntimeAssets')
)

$ErrorActionPreference = 'Stop'
$pluginDirectory = Join-Path $GorillaTagDir 'BepInEx\plugins\GorillaOG'
dotnet build (Join-Path $PSScriptRoot 'GorillaOG.csproj') -c Release -p:GorillaTagDir="$GorillaTagDir"

# Non-destructive: the installed OldAssets folder contains textures/audio/models that are
# not all reproducible from RuntimeAssets, so it is merged into, never deleted.
New-Item -ItemType Directory -Force -Path $pluginDirectory | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\Release\netstandard2.1\GorillaOG.dll') -Destination $pluginDirectory -Force
if (Test-Path -LiteralPath $Assets) {
    $assetDestination = Join-Path $pluginDirectory 'OldAssets'
    New-Item -ItemType Directory -Force -Path $assetDestination | Out-Null
    Get-ChildItem -LiteralPath $Assets | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $assetDestination -Recurse -Force
    }
}
Write-Host "Installed GorillaOG to $pluginDirectory"
