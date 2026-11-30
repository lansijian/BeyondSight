param([string]$Tag = 'tests', [int]$TimeoutMinutes = 8,
      [ValidateSet('EditMode','PlayMode')][string]$Platform = 'EditMode',   # -Platform PlayMode: the simulation tests (AR01)
      [string]$Filter = '')   # -Filter: only the tests whose name contains this (a test, a fixture, a namespace)
# EditMode or PlayMode tests under the shared Unity lock. -runTests without -quit keeps the editor open, so we wait
# for the results file, give Unity a moment to flush, then stop it. Prints pass/fail counts and failures.
$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'unity_lock.ps1')
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'UnityProject'
$log = Join-Path $root "Evidence\unity_$Tag.log"
$res = Join-Path $root "Evidence\$Tag.xml"
Remove-Item -LiteralPath $res -Force -ErrorAction SilentlyContinue
Enter-UnityLock
try {
  $run = @('-batchmode','-nographics','-projectPath',$proj,'-runTests','-testPlatform',$Platform,'-testResults',$res,'-logFile',$log)
  if ($Filter) { $run += @('-testFilter', $Filter) }
  $p = Start-Process -FilePath 'D:\Unity\Editor\Unity.exe' -PassThru -ArgumentList $run
  $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
  while (-not $p.HasExited -and -not (Test-Path -LiteralPath $res) -and (Get-Date) -lt $deadline) { Start-Sleep 2 }
  Start-Sleep 3
  if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force; Start-Sleep 2 }
} finally { Exit-UnityLock }
"error CS: $((Select-String -LiteralPath $log -Pattern 'error CS' | Measure-Object).Count)"
Select-String -LiteralPath $log -Pattern 'error CS' | Select-Object -First 8 | ForEach-Object { $_.Line }
if (Test-Path -LiteralPath $res) {
  $x = [xml](Get-Content -LiteralPath $res -Raw -Encoding UTF8); $r = $x.'test-run'
  "total=$($r.total) passed=$($r.passed) failed=$($r.failed) result=$($r.result)"
  $x.SelectNodes('//test-case') | Where-Object { $_.result -ne 'Passed' } | ForEach-Object { "FAIL $($_.name): $($_.failure.message.InnerText)" }
} else { 'NO RESULTS FILE' }
# A chain joined with "&&" has to stop here. Until 2026-11-27 this script ended with code 0 whatever the tests said,
# and a build went ahead over a failed test (rules_Q80: 29 of 30).
$csErrors = (Select-String -LiteralPath $log -Pattern 'error CS' | Measure-Object).Count
if (-not (Test-Path -LiteralPath $res) -or $csErrors -gt 0 -or [int]$r.failed -gt 0 -or $r.result -ne 'Passed') { exit 1 }
exit 0
