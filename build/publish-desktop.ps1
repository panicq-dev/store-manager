# Gera o instalador do app desktop localmente (Windows).
# Uso: .\build\publish-desktop.ps1 -Version 0.1.0
param(
    [Parameter(Mandatory = $true)][string]$Version
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root # a pasta pode ter colchetes no nome

npm --prefix whatsapp ci --ignore-scripts
if ($LASTEXITCODE) { throw "npm ci falhou" }
npm --prefix whatsapp run build
if ($LASTEXITCODE) { throw "O robô do WhatsApp não montou" }

if (Test-Path -LiteralPath "$root\publish") { Remove-Item -Recurse -Force -LiteralPath "$root\publish" }
# Pasta de montagem própria: funciona mesmo com o Vendaí aberto.
dotnet publish src/StoreManager.Desktop --artifacts-path artifacts -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -p:DebugType=none -p:Version=$Version -o publish
if ($LASTEXITCODE) { throw "O Vendaí não montou" }

$iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Falta o Inno Setup 6: winget install JRSoftware.InnoSetup" }
& $iscc /Qp "/DVersao=$Version" instalador\vendai.iss
if ($LASTEXITCODE) { throw "O instalador não montou" }

Write-Host "Instalador gerado em .\releases\Instalar-Vendai-$Version.exe"
