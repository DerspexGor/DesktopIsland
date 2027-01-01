$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent

Remove-Item "$root\publish" -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish "$root\DesktopIsland.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:Platform=x64 `
    -p:WindowsPackageType=None `
    -o "$root\publish"

if ($LASTEXITCODE -ne 0) {
    throw "publish failed"
}

$official = "$root\artifacts\official"
Remove-Item $official -Recurse -Force -ErrorAction SilentlyContinue

foreach ($name in "Music", "Docker") {
    & "$root\build-plugin.ps1" -Name $name -Configuration Release -OfficialOutput $official
}

$iscc = "$env:ProgramFiles\Inno Setup 7\ISCC.exe"
if (-not (Test-Path $iscc)) {
    throw "ISCC.exe not found: $iscc"
}

& $iscc "$PSScriptRoot\setup.iss"
if ($LASTEXITCODE -ne 0) { throw "installer build failed" }
