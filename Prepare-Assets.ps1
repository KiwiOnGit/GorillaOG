param(
    [Parameter(Mandatory = $true)]
    [string[]]$AssetRipperExport,
    [string]$Destination = (Join-Path $PSScriptRoot 'RuntimeAssets')
)

$ErrorActionPreference = 'Stop'
$sources = @($AssetRipperExport | ForEach-Object { (Resolve-Path -LiteralPath $_).Path })
if (Test-Path -LiteralPath $Destination) {
    throw "Destination already exists: $Destination"
}

$categories = @{
    '.png' = 'Textures'; '.jpg' = 'Textures'; '.jpeg' = 'Textures'
    '.wav' = 'Audio'; '.ogg' = 'Audio'
    '.obj' = 'Models'; '.glb' = 'Models'
}
$seen = @{}
$counts = @{ Textures = 0; Audio = 0; Models = 0 }

foreach ($file in Get-ChildItem -LiteralPath $sources -Recurse -File) {
    if ($file.Length -eq 0) { continue }
    $extension = $file.Extension.ToLowerInvariant()
    if (-not $categories.ContainsKey($extension)) { continue }
    $category = $categories[$extension]
    $targetDirectory = Join-Path $Destination $category
    if (-not (Test-Path -LiteralPath $targetDirectory)) {
        New-Item -ItemType Directory -Path $targetDirectory | Out-Null
    }

    $base = [IO.Path]::GetFileNameWithoutExtension($file.Name)
    $key = "$category|$base|$extension"
    $suffix = 0
    if ($seen.ContainsKey($key)) { $suffix = ++$seen[$key] } else { $seen[$key] = 0 }
    $name = if ($suffix -eq 0) { $file.Name } else { "${base}__${suffix}${extension}" }
    Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $targetDirectory $name)
    $counts[$category]++
}

$counts.GetEnumerator() | Sort-Object Name | Format-Table Name, Value -AutoSize
