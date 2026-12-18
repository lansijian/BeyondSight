param(
  [Parameter(Mandatory=$true)][string]$Stage,          # the workspace Tools\xr\prepare_xr_stage.ps1 made
  [string]$Name = 'rokid',                              # output folder under <stage>\Builds\Android
  [string]$BuildTemp = 'E:\Rokid2027\BeyondSight-BuildTemp',   # TEMP/TMP of the Unity processes: kept out of the system's temporary folder
  [int]$TimeoutMinutes = 45,
  [switch]$Dev                                          # a development build (the simulator proxies and the overlay)
)
# Builds the Rokid XR APK of the game from a staged workspace (AR02, 2026-11-30), in two Unity runs:
#   1. the adapter's XRStageSetup.Prepare  (Android settings, OpenXR loader and Rokid features, the XR launch scene)
#   2. the adapter's XRStageSetup.BuildApk
# and accepts the result only on evidence: the APK and its BUILD_INFO written by this run, no compile error, no
# shader error, no failed build in the logs, the package name read from the APK itself, the XR native libraries in it.
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\build_rokid.ps1 -Stage E:\Rokid2027\BeyondSight-XRBuild\<sha12>
# Exit codes: 0 APK BUILT and checked; 1 a step failed or a check did not pass. Never kills Unity: on a timeout the
# process is named and left for a person to look at.
$ErrorActionPreference = 'Continue'
if (-not (Test-Path -LiteralPath $Stage)) { "REFUSED: there is no stage at $Stage (Tools\xr\prepare_xr_stage.ps1 makes one)"; exit 1 }
$Stage = (Resolve-Path -LiteralPath $Stage).Path
$mark = Join-Path $Stage '.xr-stage.json'
if (-not (Test-Path -LiteralPath $mark)) { "REFUSED: $Stage is not a managed stage (no .xr-stage.json)"; exit 1 }
$info = Get-Content -LiteralPath $mark -Raw | ConvertFrom-Json
if ($Stage -match '[^\x00-\x7F]') { "FAILED: the stage path must contain ASCII characters only (Unity's Android tools refuse it): $Stage"; exit 1 }
. (Join-Path $Stage 'Tools\unity_lock.ps1')
$proj = Join-Path $Stage 'UnityProject'
$outDir = Join-Path $Stage "Builds\Android\$Name"
$apk = Join-Path $outDir 'BeyondSight.apk'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
New-Item -ItemType Directory -Force -Path $BuildTemp | Out-Null
$env:TEMP = $BuildTemp; $env:TMP = $BuildTemp          # for the Unity processes started below
# Unity Package Manager constructs its Windows machine config path from this variable.
if (-not $env:ALLUSERSPROFILE) {
  $env:ALLUSERSPROFILE = [Environment]::GetFolderPath('CommonApplicationData')
}
$env:BS_XR_BUILD_NAME = $Name
$env:BS_XR_DEV = if ($Dev) { '1' } else { '0' }
$env:BS_XR_COMMIT = $info.commit
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'

function RunUnity([string]$method, [string]$log) {
  $args = @('-batchmode', '-nographics', '-quit', '-projectPath', $proj, '-executeMethod', $method, '-logFile', $log)
  $p = $null
  Enter-UnityLock
  try {
    $p = Start-Process -FilePath 'D:\Unity\Editor\Unity.exe' -PassThru -ArgumentList $args
    if (-not $p.WaitForExit($TimeoutMinutes * 60000)) { return "TIMEOUT after $TimeoutMinutes min; Unity (pid $($p.Id)) was NOT killed: look at $log" }
  } finally { Exit-UnityLock }
  return "exit=$($p.ExitCode)"
}
function Problems([string]$log) {
  $lines = @(Select-String -LiteralPath $log -Pattern 'error CS\d+|Shader error|Failed to resolve packages|BUILD FAILED|BuildFailedException|executeMethod .* threw exception|Invalid project path|OutOfMemory|Cr!!!|Aborting batchmode' -ErrorAction SilentlyContinue |
    Where-Object { $_.Line -notmatch 'Licensing::' })
  $lines | Select-Object -First 12 | ForEach-Object { Write-Host ('  LOG: ' + $_.Line.Substring(0, [Math]::Min(220, $_.Line.Length))) }
  return $lines.Count
}

"== prepare  $(Get-Date -Format HH:mm:ss)"
$r1 = RunUnity 'BeyondSight.XR.Editor.XRStageSetup.Prepare' (Join-Path $outDir "prepare-$stamp.log")
"== prepare $r1 $(Get-Date -Format HH:mm:ss)"
$n1 = Problems (Join-Path $outDir "prepare-$stamp.log")
Select-String -LiteralPath (Join-Path $outDir "prepare-$stamp.log") -Pattern '\[XRSTAGE\]|^  (ON|off) ' | Select-Object -First 24 | ForEach-Object { '  ' + $_.Line }
if ($r1 -ne 'exit=0' -or $n1 -gt 0) { "FAILED at prepare ($r1, $n1 problem line(s))"; exit 1 }

"== build    $(Get-Date -Format HH:mm:ss)"
$began = Get-Date
$buildLog = Join-Path $outDir "build-$stamp.log"
$r2 = RunUnity 'BeyondSight.XR.Editor.XRStageSetup.BuildApk' $buildLog
"== build $r2 $(Get-Date -Format HH:mm:ss)"
$n2 = Problems $buildLog
if ($r2 -ne 'exit=0' -or $n2 -gt 0) { "FAILED at build ($r2, $n2 problem line(s))"; exit 1 }

# ---- acceptance: only what this run made ----
$ok = $true
if (-not (Test-Path -LiteralPath $apk)) { "CHECK FAILED: no APK at $apk"; $ok = $false }
elseif ((Get-Item -LiteralPath $apk).LastWriteTime -lt $began.AddSeconds(-2)) { "CHECK FAILED: the APK is older than this build (not made by it)"; $ok = $false }
else {
  $item = Get-Item -LiteralPath $apk
  "APK: $apk"
  "  bytes: $($item.Length)  written: $($item.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss'))"
  "  sha256: $((Get-FileHash -LiteralPath $apk -Algorithm SHA256).Hash.ToLower())"
  $buildInfo = Join-Path $outDir 'BUILD_INFO.txt'
  if ((Test-Path -LiteralPath $buildInfo) -and (Get-Item -LiteralPath $buildInfo).LastWriteTime -ge $began.AddSeconds(-2)) { Get-Content -LiteralPath $buildInfo | ForEach-Object { '  ' + $_ } }
  else { "CHECK FAILED: BUILD_INFO.txt was not written by this build"; $ok = $false }
  # What is inside: the package, the XR runtime's native libraries, the game's data.
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  $zip = [System.IO.Compression.ZipFile]::OpenRead($apk)
  try {
    $names = $zip.Entries | ForEach-Object { $_.FullName }
    foreach ($need in 'lib/arm64-v8a/librokid_openxr_api.so', 'lib/arm64-v8a/libopenxr_loader.so', 'lib/arm64-v8a/libUnityOpenXR.so', 'lib/arm64-v8a/libil2cpp.so') {
      if ($names -notcontains $need) { "CHECK FAILED: the APK has no $need"; $ok = $false }
    }
    $data = @($names | Where-Object { $_ -like 'assets/bin/Data/*' }).Count
    "  entries: $($names.Count), assets/bin/Data: $data, native libraries: $(@($names | Where-Object { $_ -like 'lib/*' }).Count)"
    if ($data -lt 5) { "CHECK FAILED: the game's data is not in the APK ($data entries under assets/bin/Data)"; $ok = $false }
  } finally { $zip.Dispose() }
  $aapt = Get-ChildItem -Path 'D:\Android\Sdk\build-tools\*\aapt.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
  if ($aapt) {
    $badging = & $aapt.FullName dump badging $apk 2>$null
    $package = ($badging | Select-String -Pattern "^package: name='([^']+)' versionCode='([^']+)' versionName='([^']+)'").Matches
    if ($package) { "  package: " + $package[0].Groups[1].Value + " versionCode=" + $package[0].Groups[2].Value + " versionName=" + $package[0].Groups[3].Value }
    if (-not $package) { "CHECK FAILED: could not read the package identity"; $ok = $false }
    if ($package -and $package[0].Groups[1].Value -ne 'com.beyondsight.game') { "CHECK FAILED: the package is not com.beyondsight.game"; $ok = $false }
    $badging | Select-String -Pattern '^sdkVersion|^targetSdkVersion|^native-code|^launchable-activity' | ForEach-Object { '  ' + $_.Line }
  }
}
if ($ok) { "APK BUILT: $apk (commit $($info.commit))"; exit 0 } else { exit 1 }
