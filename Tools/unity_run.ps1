param(
  [Parameter(Mandatory=$true)][string]$Method,        # e.g. BeyondSight.EditorTools.MaterialBuilder.Run
  [Parameter(Mandatory=$true)][string]$LogName,       # file name under Evidence/, e.g. unity_materials.log
  [int]$TimeoutMinutes = 12,
  [string]$Extra = ''
)
# Run one Unity editor method in batch mode under the shared lock. Prints exit code, compile errors and
# every [TAG] line of the log. Unity is killed (and reported) if it exceeds the timeout.
$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'unity_lock.ps1')
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'UnityProject'
$log = Join-Path $root "Evidence\$LogName"
Enter-UnityLock
try {
  Remove-Item -LiteralPath (Join-Path $proj 'Temp\UnityLockfile') -Force -ErrorAction SilentlyContinue
  $a = @('-batchmode','-nographics','-quit','-projectPath',$proj,'-executeMethod',$Method,'-logFile',$log)
  if ($Extra) { $a += ($Extra -split ' ') }
  $sw = [Diagnostics.Stopwatch]::StartNew()
  $p = Start-Process -FilePath 'D:\Unity\Editor\Unity.exe' -ArgumentList $a -PassThru
  if (-not $p.WaitForExit($TimeoutMinutes * 60000)) { Stop-Process -Id $p.Id -Force; "TIMEOUT after $TimeoutMinutes min: Unity killed" }
} finally { Exit-UnityLock }
"unity exit=$($p.ExitCode) seconds=$([int]$sw.Elapsed.TotalSeconds)"
"error CS: $((Select-String -LiteralPath $log -Pattern 'error CS' | Measure-Object).Count)"
Select-String -LiteralPath $log -Pattern 'error CS' | Select-Object -First 8 | ForEach-Object { $_.Line }
Select-String -LiteralPath $log -Pattern '^\[[A-Z0-9_]+\]|Exception:' | Select-Object -First 40 | ForEach-Object { $_.Line.Substring(0,[Math]::Min(220,$_.Line.Length)) }
