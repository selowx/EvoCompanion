$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    Write-Host "=== Step 1: Build & Standard Test Suite ===" -ForegroundColor Cyan
    & "$repoRoot\build.ps1"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "=== Step 2: 10-Hour Virtual Soak Test ===" -ForegroundColor Cyan
    dotnet test -c Release --no-build --filter "Category=Soak"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $publishDir = Join-Path $repoRoot "artifacts\publish\win-x64"
    $zipPath = Join-Path $repoRoot "artifacts\EvoCompanion-win-x64.zip"

    if (Test-Path $publishDir) { Remove-Item -Recurse -Force $publishDir }
    if (Test-Path $zipPath) { Remove-Item -Force $zipPath }

    Write-Host "=== Step 3: Publish Self-Contained Single-File Win-x64 ===" -ForegroundColor Cyan
    dotnet publish src\EvoCompanion.App\EvoCompanion.App.csproj `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $publishDir
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    $vjoyDll = Join-Path $repoRoot "lib\vjoy\vJoyInterface.dll"
    if (Test-Path $vjoyDll) {
        Write-Host "Copying optional vJoyInterface.dll..." -ForegroundColor Yellow
        Copy-Item $vjoyDll -Destination $publishDir
    }

    Write-Host "=== Step 4: Create Release Archive ===" -ForegroundColor Cyan
    Compress-Archive -Path "$publishDir\*" -DestinationPath $zipPath -Force
    Write-Host "Published archive: $zipPath" -ForegroundColor Green
}
finally {
    Pop-Location
}
