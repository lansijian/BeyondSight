param(
  [Parameter(Mandatory=$true)][string]$Build,   # output folder name under Builds/PC
  [string]$Tag = '',                              # names the backup (pre<Tag>) and the tests (rules_<Tag>); the build's name when empty
  [int]$Tail = 14                                 # lines of each step's output to show (the whole of it is not kept)
)
# The chain that makes a build, each step only when the one before it exited with 0:
#   compile check outside Unity (Tools\csc_precheck.ps1) -> backup of UnityProject (Tools\backup_unityproject.ps1)
#   -> EditMode tests (Tools\unity_tests.ps1) -> the Player (Tools\build_retry.ps1)
# Written on 2026-11-27 because the same chain typed in a shell, with "| tail" after each step, reports the exit
# code of tail (0) for every step: two builds of that day (Q107, Q108) went ahead over a test step that had
# produced no result (Docs/VERIFICATION_LOG.md 9.40). Here every step's exit code is the exit code of its process.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File Tools\verify_chain.ps1 -Build Q109
# Exit codes: 0 the build exists; 1 a step failed (its name is printed with CHAIN STOPPED AT).
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
if ($Tag -eq '') { $Tag = $Build }
$script:StepExit = 0

function Step([string]$name, [string[]]$stepArgs) {
  "== $name $(Get-Date -Format HH:mm:ss)"
  $out = & powershell -NoProfile -ExecutionPolicy Bypass @stepArgs 2>&1
  $script:StepExit = $LASTEXITCODE
  $out | Select-Object -Last $Tail
  "== $name exit=$($script:StepExit) $(Get-Date -Format HH:mm:ss)"
}

Step 'precheck' @('-File', 'Tools\csc_precheck.ps1')
if ($script:StepExit -ne 0) { 'CHAIN STOPPED AT precheck'; exit 1 }
Step 'backup' @('-File', 'Tools\backup_unityproject.ps1', '-Tag', "pre$Tag")
if ($script:StepExit -ne 0) { 'CHAIN STOPPED AT backup'; exit 1 }
Step 'tests' @('-File', 'Tools\unity_tests.ps1', '-Tag', "rules_$Tag")
if ($script:StepExit -ne 0) { 'CHAIN STOPPED AT tests'; exit 1 }
Step 'build' @('-File', 'Tools\build_retry.ps1', '-Build', $Build)
if ($script:StepExit -ne 0) { 'CHAIN STOPPED AT build'; exit 1 }
# The build step reports scripts that did not compile. A shader that did not compile does not fail the build: it
# only shows in Unity's build log, and the Player then draws nothing where it should have (Q124, 2026-11-28: a name
# given twice in BS_RiftPortal.shader; the chain said OK). So the log is read for that, too.
$buildLog = Join-Path $root "Evidence\$Build\unity_build.log"
if (Test-Path -LiteralPath $buildLog) {
  $shaderErrors = @(Select-String -LiteralPath $buildLog -Pattern 'Shader error' | Select-Object -First 5)
  if ($shaderErrors.Count -gt 0) {
    $shaderErrors | ForEach-Object { $_.Line }
    "CHAIN STOPPED AFTER build: shader errors (see Evidence\$Build\unity_build.log); the Player in Builds\PC\$Build was built without that shader: do not use it"
    exit 1
  }
}
"CHAIN OK: Builds\PC\$Build $(Get-Date -Format HH:mm:ss)"
exit 0
