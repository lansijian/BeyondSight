param(
  [Parameter(Mandatory=$true)][string]$Build,   # output folder name under Builds/PC
  [int]$Attempts = 40,
  [int]$WaitSeconds = 15,
  [switch]$Dev                                   # a development Player, for measurement only (see unity_build.ps1 -Dev)
)
# Build the PC Player through Tools\unity_build.ps1, waiting for a moment when no Unity editor is running.
# The shared lock is also taken by another project's editor. This script never ends any process: it waits
# and retries. It also never deletes UnityProject\Temp\UnityLockfile.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File Tools/build_retry.ps1 -Build Q15
# Exit codes: 0 the exe exists after an attempt; 1 it does not exist after the last attempt.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "Builds\PC\$Build\BeyondSight.exe"
$builder = Join-Path $PSScriptRoot 'unity_build.ps1'
$bargs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $builder, '-Build', $Build)
if ($Dev) { $bargs += '-Dev' }
$ok = $false
for ($i = 1; $i -le $Attempts -and -not $ok; $i++) {
  if (Get-Process Unity -ErrorAction SilentlyContinue) { Start-Sleep $WaitSeconds; continue }
  "attempt $i $(Get-Date -Format HH:mm:ss)"
  $began = Get-Date
  # A child process, so the builder's own exit code cannot end this loop.
  & powershell @bargs 2>&1 | Select-Object -Last 3
  # The exe has to come from this attempt. Until 2026-11-27 any exe in the folder counted, so a failed rebuild over
  # an existing build was reported as done.
  if ((Test-Path -LiteralPath $exe) -and (Get-Item -LiteralPath $exe).LastWriteTime -ge $began.AddSeconds(-2)) { $ok = $true } else { Start-Sleep 25 }
}
"done ok=$ok $(Get-Date -Format HH:mm:ss)"
if ($ok) { exit 0 } else { exit 1 }
