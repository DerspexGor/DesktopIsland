param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidatePattern('^[A-Za-z][A-Za-z0-9-]*$')]
    [string]$Name,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string]$OfficialOutput = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = $PSScriptRoot
$pluginDirectory = Join-Path $repoRoot "Plugins\$Name"

if (-not (Test-Path -LiteralPath $pluginDirectory -PathType Container)) {
    throw "Plugin folder not found: $pluginDirectory"
}

$projects = Get-ChildItem -LiteralPath $pluginDirectory -Filter '*.csproj' -File

if ($projects.Count -ne 1) {
    throw "Expected exactly one .csproj in $pluginDirectory, found $($projects.Count)"
}

$project = $projects[0].FullName
Write-Host "Building plugin '$Name' ($Configuration)..." -ForegroundColor Cyan

& dotnet build $project --configuration $Configuration --no-incremental -p:Platform=x64 -nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed for plugin '$Name'"
}

$manifest = Join-Path $pluginDirectory 'manifest.json'
if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) {
    throw "manifest.json not found: $manifest"
}

$manifestJson = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
$assemblyName = [string]$manifestJson.assembly

if (-not $assemblyName -or $assemblyName -ne [IO.Path]::GetFileName($assemblyName)) {
    throw "Invalid assembly in manifest.json: $assemblyName"
}

$assemblyCandidates = @(
    Get-ChildItem -LiteralPath (Join-Path $repoRoot 'bin') -Filter $assemblyName -Recurse -File -ErrorAction SilentlyContinue
    Get-ChildItem -LiteralPath (Join-Path $pluginDirectory 'bin') -Filter $assemblyName -Recurse -File -ErrorAction SilentlyContinue
) | Where-Object { $_.FullName -match "[\\/]$Configuration[\\/]" }

$assemblyFile = $assemblyCandidates | Select-Object -First 1
if (-not $assemblyFile) {
    throw "Built assembly not found: $assemblyName"
}

$targetDir = $assemblyFile.Directory.FullName

$artifactRoot = Join-Path $repoRoot 'artifacts'
$stagingDirectory = Join-Path $artifactRoot $Name
$zipPath = Join-Path $artifactRoot "$Name.zip"

New-Item -ItemType Directory -Path $artifactRoot -Force | Out-Null

if (Test-Path -LiteralPath $stagingDirectory) {
    Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
}
if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}

New-Item -ItemType Directory -Path $stagingDirectory -Force | Out-Null
Copy-Item -Path (Join-Path $targetDir '*') -Destination $stagingDirectory -Recurse -Force

Copy-Item -LiteralPath $manifest -Destination $stagingDirectory -Force

$assets = Join-Path $pluginDirectory 'Assets'
if (Test-Path -LiteralPath $assets -PathType Container) {
    Copy-Item -LiteralPath $assets -Destination $stagingDirectory -Recurse -Force
}

Get-ChildItem -LiteralPath $stagingDirectory -Recurse -File |
    Where-Object {
        $_.Extension -eq '.pdb' -or
        $_.Extension -eq '.xaml' -or
        $_.Name.EndsWith('.deps.json', [StringComparison]::OrdinalIgnoreCase)
    } |
    Remove-Item -Force

Compress-Archive -Path (Join-Path $stagingDirectory '*') -DestinationPath $zipPath -CompressionLevel Optimal

if ($OfficialOutput) {
    $officialDirectory = Join-Path $OfficialOutput "Extensions\$Name"
    New-Item -ItemType Directory -Path $officialDirectory -Force | Out-Null
    Copy-Item -Path (Join-Path $stagingDirectory '*') -Destination $officialDirectory -Recurse -Force
    Write-Host "Official plugin staged to: $officialDirectory" -ForegroundColor Green
}

Write-Host "Plugin ZIP: $zipPath" -ForegroundColor Green
Write-Host "Plugin folder: $stagingDirectory" -ForegroundColor Green
