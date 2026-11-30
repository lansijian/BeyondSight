param(
  [Parameter(Mandatory=$true)][string]$Build,        # output folder name under Builds/Android
  [string]$LogDir = '',                              # folder under Evidence/ for android_build.log (default: same as -Build)
  [int]$TimeoutMinutes = 40,
  [switch]$Dev                                       # a development build, as Tools\unity_build.ps1 -Dev
)
# Build the Android APK through BootBuild.BuildAndroid, with the settings Rokid's UXR SDK 3.0.3 asks for, and do
# nothing else (AR01, 2026-11-30). The XR runtime is not in the game yet: this is the PC battle as an Android app.
# Needs the editor's Android Build Support module with its SDK, NDK (r23b) and JDK 11 (Docs/DEVICE_RUNBOOK.md).
# This script never deletes UnityProject\Temp\UnityLockfile and never kills Unity.
# It leaves the editor on the Android platform: Tools\unity_build.ps1 switches it back for a PC build.
# Exit codes: 0 the APK exists; 1 Unity failed, reported compile errors or the APK is missing.
$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'unity_lock.ps1')
$root = Split-Path -Parent $PSScriptRoot
# Unity's Android tools refuse a project path with characters outside ASCII ("Invalid project path", measured
# 2026-11-30). Nothing is started in that case: build the APK from a clone at an ASCII-only path.
if ($root -match '[^\x00-\x7F]') {
  "PROJECT PATH HAS NON-ASCII CHARACTERS: $root"
  "Unity cannot build an Android APK from here. Clone the repository to a path with ASCII characters only and run this script there (Docs/DEVICE_RUNBOOK.md)."
  exit 1
}
$proj = Join-Path $root 'UnityProject'
if (-not $LogDir) { $LogDir = $Build }
$ev = Join-Path $root "Evidence\$LogDir"
New-Item -ItemType Directory -Force -Path $ev | Out-Null
$blog = Join-Path $ev 'android_build.log'
$apk = Join-Path $root "Builds\Android\$Build\BeyondSight.apk"
$uargs = @('-batchmode', '-nographics', '-quit', '-projectPath', $proj,
  '-executeMethod', 'BeyondSight.EditorTools.BootBuild.BuildAndroid', '-bsBuildName', $Build, '-logFile', $blog)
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
"android build exit=$exit error_CS=$ncs seconds=$([int]$sw.Elapsed.TotalSeconds)"
Select-String -LiteralPath $blog -Pattern 'error CS' -ErrorAction SilentlyContinue | Select-Object -First 12 | ForEach-Object { $_.Line }
Select-String -LiteralPath $blog -Pattern '^\[BOOTBUILD\]|BUILD FAILED|Build completed with a result|Exception:|Shader error' -ErrorAction SilentlyContinue |
  Select-Object -First 12 | ForEach-Object { $_.Line.Substring(0, [Math]::Min(240, $_.Line.Length)) }
if (Test-Path -LiteralPath (Join-Path $root "Builds\Android\$Build\BUILD_INFO.txt")) { Get-Content -LiteralPath (Join-Path $root "Builds\Android\$Build\BUILD_INFO.txt") }
if (-not $timedOut -and $exit -eq 0 -and $ncs -eq 0 -and (Test-Path -LiteralPath $apk)) { exit 0 } else { exit 1 }
