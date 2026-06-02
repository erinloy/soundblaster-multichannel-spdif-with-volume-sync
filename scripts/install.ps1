#Requires -Version 5
# Installs DdlVolumeSync: builds it, wires Equalizer APO to read volume.txt,
# adds a login startup entry, and launches it. Safe to re-run.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $repo 'src\DdlVolumeSync\DdlVolumeSync.csproj'

# --- Resolve Equalizer APO config dir ---
$cfgDir = $env:DDLVOLUMESYNC_CONFIG_DIR
if (-not $cfgDir) {
    $pf = $env:ProgramW6432; if (-not $pf) { $pf = ${env:ProgramFiles} }
    $cfgDir = Join-Path $pf 'EqualizerAPO\config'
}
if (-not (Test-Path $cfgDir)) {
    throw "Equalizer APO config dir not found: $cfgDir`nInstall Equalizer APO first, or set DDLVOLUMESYNC_CONFIG_DIR."
}
Write-Host "Equalizer APO config: $cfgDir"

# --- Build ---
Write-Host "Building (Release)..."
dotnet build $proj -c Release | Out-Host
$exe = Join-Path $repo 'src\DdlVolumeSync\bin\Release\net8.0\DdlVolumeSync.exe'
if (-not (Test-Path $exe)) { throw "Build did not produce $exe" }

# --- Wire config.txt -> volume.txt (idempotent, preserves existing EQ) ---
$cfg = Join-Path $cfgDir 'config.txt'
if (-not (Test-Path $cfg)) { '' | Set-Content $cfg -Encoding ASCII }
$lines = @(Get-Content $cfg -ErrorAction SilentlyContinue)
$has = $lines | Where-Object { $_ -match '^\s*Include:\s*volume\.txt\s*$' }
if (-not $has) {
    Add-Content $cfg "`r`nInclude: volume.txt" -Encoding ASCII
    Write-Host "Added 'Include: volume.txt' to config.txt"
} else {
    Write-Host "config.txt already includes volume.txt"
}
$vol = Join-Path $cfgDir 'volume.txt'
if (-not (Test-Path $vol)) { 'Preamp: 0 dB' | Set-Content $vol -Encoding ASCII }

# --- Login startup shortcut (windowless) ---
$startup = [Environment]::GetFolderPath('Startup')
$lnk = Join-Path $startup 'DdlVolumeSync.lnk'
$ws = New-Object -ComObject WScript.Shell
$sc = $ws.CreateShortcut($lnk)
$sc.TargetPath = $exe
$sc.WorkingDirectory = Split-Path $exe
$sc.WindowStyle = 7
$sc.Description = 'DdlVolumeSync - mirrors Windows volume onto the Equalizer APO preamp'
$sc.Save()
Write-Host "Startup shortcut: $lnk"

# --- (Re)launch ---
Get-Process DdlVolumeSync -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Process $exe
Write-Host ""
Write-Host "Installed and running. Move the Windows volume slider to test."
