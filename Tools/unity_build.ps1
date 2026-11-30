param(
  [Parameter(Mandatory=$true)][string]$Build,        # output folder name under Builds/PC
  [string]$LogDir = '',                              # folder under Evidence/ for unity_build.log (default: same as -Build)
  [int]$TimeoutMinutes = 15,
  [switch]$Dev                                       # a development Player (profiler linked): for measurement only, never for a playtester
)
# Build the PC Player through the BootBuild contract, under the shared Unity lock, and do nothing else.
# Run the result with Tools\player_run.ps1 (battle runs never go through build_and_shoot.ps1).
# This script never deletes UnityProject\Temp\UnityLockfile and never kills Unity.
# Exit codes: 0 build succeeded and the exe exists; 1 Unity failed, reported compile errors or the exe is missing.
$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'unity_lock.ps1')
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'UnityProject'
if (-not $LogDir) { $LogDir = $Build }
$ev = Join-Path $root "Evidence\$LogDir"
New-Item -ItemType Directory -Force -Path $ev | Out-Null
$blog = Join-Path $ev 'unity_build.log'
$exe = Join-Path $root "Builds\PC\$Build\BeyondSight.exe"
$uargs = @('-batchmode', '-nographics', '-quit', '-projectPath', $proj,
  '-executeMethod', 'BeyondSight.EditorTools.BootBuild.BuildPlayer', '-bsBuildName', $Build, '-logFile', $blog)
if ($Dev) { $uargs += @('-bsDevBuild', '1') }

$sw = [Diagnostics.Stopwatch]::StartNew()
$p = $null
$timedOut = $false
Enter-UnityLock
try {
  $p = Start-Process -FilePath 'D:\Unity\Editor\Unity.exe' -PassThru -ArgumentList $uargs
  if (-not $p.WaitForExit($TimeoutMinutes * 60000)) {
    $timedOut = $true
    "TIMEOUT after $TimeoutMinutes min. Unity was NOT killed (pid $($p.Id)); check it before the next run."
  }
} finally { Exit-UnityLock }

$exit = if ($p.HasExited) { $p.ExitCode } else { 'n/a' }
$ncs = if (Test-Path -LiteralPath $blog) { (Select-String -LiteralPath $blog -Pattern 'error CS' | Measure-Object).Count } else { -1 }
"build exit=$exit error_CS=$ncs seconds=$([int]$sw.Elapsed.TotalSeconds)"
Select-String -LiteralPath $blog -Pattern 'error CS' -ErrorAction SilentlyContinue | Select-Object -First 12 | ForEach-Object { $_.Line }
Select-String -LiteralPath $blog -Pattern '^\[BOOTBUILD\]|BUILD FAILED|Build completed with a result|Exception:' -ErrorAction SilentlyContinue |
  Select-Object -First 12 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(240, $_.Line.Length)) }
if (Test-Path -LiteralPath (Join-Path $root "Builds\PC\$Build\build_info.txt")) { Get-Content -LiteralPath (Join-Path $root "Builds\PC\$Build\build_info.txt") }
if (-not $timedOut -and $exit -eq 0 -and $ncs -eq 0 -and (Test-Path -LiteralPath $exe)) { exit 0 } else { exit 1 }
