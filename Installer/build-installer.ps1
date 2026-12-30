param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$appCsproj = Join-Path $root "AuraBar.WinUI.csproj"
$setupCsproj = Join-Path $PSScriptRoot "RRZCBar.Setup\RRZCBar.Setup.csproj"
$stagingDir = Join-Path $PSScriptRoot "staging\app"
$payloadZip = Join-Path $PSScriptRoot "RRZCBar.Setup\payload.zip"
$outputDir = Join-Path $PSScriptRoot "Output"

Write-Host "=== 1/4 Limpando pasta temporaria ===" -ForegroundColor Cyan
if (Test-Path $stagingDir) { Remove-Item $stagingDir -Recurse -Force }
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null

$scFlag = if ($SelfContained) { "true" } else { "false" }
Write-Host "=== 2/4 Publicando RRZC BAR (Release x64, SelfContained=$scFlag) ===" -ForegroundColor Cyan
dotnet publish $appCsproj `
    -c Release `
    -r win-x64 `
    -p:Platform=x64 `
    -p:SelfContained=$scFlag `
    -p:WindowsAppSDKSelfContained=$scFlag `
    -o $stagingDir
if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar AuraBar.WinUI" }

# Remove simbolos .pdb para reduzir o tamanho do instalador
Get-ChildItem $stagingDir -Filter *.pdb -Recurse | Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "=== 3/4 Compactando pacote payload.zip ===" -ForegroundColor Cyan
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stagingDir, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "=== 4/4 Compilando RRZC-BAR-Setup.exe ===" -ForegroundColor Cyan
dotnet publish $setupCsproj `
    -c Release `
    -r win-x64 `
    --self-contained $scFlag `
    -p:PublishSingleFile=true `
    -o $outputDir
if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar RRZC-BAR-Setup.exe" }

# Mantem staging\app disponivel para compilacao direta no Inno Setup (RRZC-BAR.iss)
Remove-Item $payloadZip -Force -ErrorAction SilentlyContinue
Get-ChildItem $outputDir -Filter *.pdb | Remove-Item -Force -ErrorAction SilentlyContinue

$iscc = @(
    "C:\Program Files\Inno Setup 7\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 7\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if ($iscc) {
    Write-Host "=== Compilando tambem via Inno Setup ($iscc) ===" -ForegroundColor Cyan
    & $iscc (Join-Path $PSScriptRoot "RRZC-BAR.iss")
}

$setupExe = Join-Path $outputDir "RRZC-BAR-Setup.exe"
$sizeMb = [math]::Round((Get-Item $setupExe).Length / 1MB, 2)
Write-Host "OK! Instalador gerado em: $setupExe ($sizeMb MB)" -ForegroundColor Green

