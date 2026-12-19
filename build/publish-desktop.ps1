# Gera o instalador do app desktop localmente (Windows).
# Uso: .\build\publish-desktop.ps1 -Version 0.1.0
param(
    [Parameter(Mandatory = $true)][string]$Version
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

dotnet publish src/StoreManager.Desktop -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -p:Version=$Version -o publish
dotnet tool update -g vpk
vpk pack -u StoreManager -v $Version -p publish -e StoreManager.exe --packTitle "Store Manager" --packAuthors "Store Manager" -o releases

Write-Host "Instalador gerado em .\releases (StoreManager-win-Setup.exe)"
