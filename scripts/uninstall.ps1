#Requires -Version 5
# Removes the startup entry, stops the app, and neutralizes the preamp.
# Leaves config.txt intact (manual step noted below) so any custom EQ is preserved.
$ErrorActionPreference = 'SilentlyContinue'

$startup = [Environment]::GetFolderPath('Startup')
Remove-Item (Join-Path $startup 'DdlVolumeSync.lnk') -Force
Get-Process DdlVolumeSync | Stop-Process -Force

$cfgDir = $env:DDLVOLUMESYNC_CONFIG_DIR
if (-not $cfgDir) {
    $pf = $env:ProgramW6432; if (-not $pf) { $pf = ${env:ProgramFiles} }
    $cfgDir = Join-Path $pf 'EqualizerAPO\config'
}
$vol = Join-Path $cfgDir 'volume.txt'
if (Test-Path $vol) { 'Preamp: 0 dB' | Set-Content $vol -Encoding ASCII }

Write-Host "Removed startup entry, stopped DdlVolumeSync, reset volume.txt to 0 dB."
Write-Host "Manual (optional): remove the 'Include: volume.txt' line from $($cfgDir)\config.txt,"
Write-Host "and/or detach Equalizer APO from the endpoint via DeviceSelector.exe."
