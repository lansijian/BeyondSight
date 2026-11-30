# Launches ONE foreground Blender window for a modelling script and returns at once.
#
# Blender skill rules: modelling runs in a foreground window (never --background), started detached. This
# script records PID, start time, binary and project paths and NEVER stops the process. The window is closed
# through the host's UI tool or by the user, never by killing.
#
#   BS_ROOT must be set (repo root).
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\blender\launch_gui.ps1 -Script <py> -Record <txt> [-Blend <blend>]
param(
    [Parameter(Mandatory = $true)][string]$Script,
    [Parameter(Mandatory = $true)][string]$Record,
    [string]$Blend = ""
)
$ErrorActionPreference = "Stop"
if (-not $env:BS_ROOT) { throw "BS_ROOT is not set" }
$running = @(Get-Process -Name blender -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) { throw ("blender.exe is already running (PID " + ($running.Id -join ",") + "); close that window first") }
$bin = "D:\blender\blender.exe"
if (-not (Test-Path -LiteralPath $bin)) { throw "blender.exe not found at $bin" }
if (-not (Test-Path -LiteralPath $Script)) { throw "script not found: $Script" }
if ($Blend -ne "" -and -not (Test-Path -LiteralPath $Blend)) { throw "blend not found: $Blend" }

$dir = Split-Path -Parent $Record
if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
$out = [System.IO.Path]::ChangeExtension($Record, "out.log")
$err = [System.IO.Path]::ChangeExtension($Record, "err.log")

$list = @("--no-window-focus", "--window-geometry", "40", "40", "1280", "760")
if ($Blend -ne "") { $list += $Blend }
$list += @("--python", $Script)
$quoted = ($list | ForEach-Object { if ($_ -match "\s") { '"' + $_ + '"' } else { $_ } }) -join " "

$launched = (Get-Date).ToUniversalTime().ToString("o")
$p = Start-Process -FilePath $bin -ArgumentList $quoted -WorkingDirectory $env:BS_ROOT -RedirectStandardOutput $out -RedirectStandardError $err -PassThru
$lines = @(
    "pid=" + $p.Id,
    "launched_utc=" + $launched,
    "binary=" + $bin,
    "script=" + $Script,
    "blend=" + $Blend,
    "project_root=" + $env:BS_ROOT,
    "stdout=" + $out,
    "stderr=" + $err
)
[System.IO.File]::WriteAllLines($Record, $lines, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ("pid=" + $p.Id + " launched_utc=" + $launched + " record=" + $Record)
