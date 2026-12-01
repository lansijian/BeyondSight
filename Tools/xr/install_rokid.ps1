param(
  [ValidateSet('check','info','install','launch','logcat')][string]$Action = 'check',
  [string]$Serial = '',                                   # one device. Needed when more than one is attached; nothing is ever sent to all devices.
  [string]$Apk = '',                                      # install: the APK to install
  [string]$Adb = 'D:\Android\Sdk\platform-tools\adb.exe', # where adb is on this machine
  [string]$Package = 'com.beyondsight.game',              # the game's package (read from the APK by build_rokid.ps1)
  [string]$Activity = '',                                 # launch: the launcher activity; read from the device when empty
  [int]$LogcatLines = 500,                                # logcat: how many lines at most
  [string]$LogcatFile = ''                                # logcat: where to write (default: beside the APK)
)
# Puts an APK on Rokid AR Studio and reads what the device says (AR02, 2026-11-30; the full list of what to check
# on the device is AR06). One device at a time, named by serial when several are attached; with no device it
# says NOT TESTED once and stops (it does not wait or scan again).
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action check
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action install -Apk <apk> [-Serial <serial>]
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action launch    [-Serial <serial>]
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\install_rokid.ps1 -Action logcat   [-Serial <serial>]
# Exit codes: 0 done; 1 adb or the APK is missing, or the command failed; 2 no device (NOT TESTED); 3 several devices and no serial.
$ErrorActionPreference = 'Continue'
if (-not (Test-Path -LiteralPath $Adb)) { "ADB NOT FOUND: $Adb (pass -Adb <path>)"; exit 1 }
# adb's server is started apart from this script's output. Started by the first adb command, it inherits that
# command's output: inside a captured pipe (a tool, a log file) the pipe never closes and the caller never
# returns (2026-12-01). Started here, hidden and detached, the command after it answers at once.
try { Start-Process -FilePath $Adb -ArgumentList 'start-server' -WindowStyle Hidden -ErrorAction Stop | Out-Null } catch {}
$adbReady = (Get-Date).AddSeconds(15)
while (-not (@(& $Adb version 2>$null)) -and (Get-Date) -lt $adbReady) { Start-Sleep -Milliseconds 250 }

$lines = @(& $Adb devices -l 2>$null | Where-Object { $_ -match '^\S+\s+(device|unauthorized|offline)\b' })
$devices = @($lines | ForEach-Object { $p = $_ -split '\s+'; [pscustomobject]@{ Serial = $p[0]; State = $p[1]; Text = $_ } })
if ($devices.Count -eq 0) { "NOT TESTED: no device is attached ($($Adb) devices)"; exit 2 }
"devices:"
$devices | ForEach-Object { '  ' + $_.Text }

$target = $null
if ($Serial) {
  $target = $devices | Where-Object { $_.Serial -eq $Serial } | Select-Object -First 1
  if (-not $target) { "NOT TESTED: device $Serial is not among those attached"; exit 2 }
} elseif ($devices.Count -gt 1) {
  "REFUSED: $($devices.Count) devices are attached and no -Serial was given: name one (nothing is sent to all devices)"; exit 3
} else { $target = $devices[0] }
if ($target.State -ne 'device') { "NOT TESTED: device $($target.Serial) is $($target.State) (accept USB debugging on the device)"; exit 2 }
$s = $target.Serial
"target: $s"

function Adb { & $Adb -s $s @args }
switch ($Action) {
  'check' {
    "model: $(Adb shell getprop ro.product.model)"
    "release: $(Adb shell getprop ro.build.version.release)  sdk: $(Adb shell getprop ro.build.version.sdk)  abi: $(Adb shell getprop ro.product.cpu.abi)"
    "firmware: $(Adb shell getprop ro.build.display.id)"
  }
  'info' {
    "model: $(Adb shell getprop ro.product.model)   release: $(Adb shell getprop ro.build.version.release)   sdk: $(Adb shell getprop ro.build.version.sdk)   abi: $(Adb shell getprop ro.product.cpu.abi)"
    "firmware: $(Adb shell getprop ro.build.display.id)"
    $installed = Adb shell dumpsys package $Package 2>$null | Select-String -Pattern 'versionName=|versionCode=|firstInstallTime=|lastUpdateTime='
    if ($installed) { "installed: $Package"; $installed | ForEach-Object { '  ' + $_.Line.Trim() } } else { "not installed: $Package" }
  }
  'install' {
    if (-not $Apk -or -not (Test-Path -LiteralPath $Apk)) { "APK NOT FOUND: $Apk"; exit 1 }
    "installing $((Get-Item -LiteralPath $Apk).Length) bytes ..."
    $out = Adb install -r $Apk 2>&1
    $out | ForEach-Object { '  ' + $_ }
    if (($out -join ' ') -notmatch 'Success') { "INSTALL FAILED"; exit 1 }
    Adb shell dumpsys package $Package 2>$null | Select-String -Pattern 'versionName=|versionCode=' | ForEach-Object { '  ' + $_.Line.Trim() }
  }
  'launch' {
    if (-not $Activity) {
      $resolved = (Adb shell cmd package resolve-activity --brief $Package 2>$null | Where-Object { $_ -match '/' } | Select-Object -Last 1)
      if (-not $resolved) { "LAUNCH FAILED: no launcher activity for $Package (is it installed?)"; exit 1 }
      $Activity = $resolved.Trim()
    }
    "launcher activity: $Activity"
    $out = Adb shell am start -n $Activity 2>&1
    $out | ForEach-Object { '  ' + $_ }
    if (($out -join ' ') -match 'Error|Exception|not found') { "LAUNCH FAILED"; exit 1 }
  }
  'logcat' {
    # Read once, never as a stream: on Station Pro a host-side logcat stream stopped by itself about 15 s after this
    # game began to render (2026-12-01, the first device test). While the game runs the WHOLE buffers of its process are
    # read: without glasses on, the runtime logs several head-pose errors a frame, so a line count covers seconds, not the boot.
    if (-not $LogcatFile) { $LogcatFile = Join-Path (Get-Location) ("logcat-{0}-{1}.txt" -f $s, (Get-Date -Format 'yyyyMMdd-HHmmss')) }
    $gamePid = ((Adb shell pidof $Package 2>&1) -join '').Trim()
    if ($gamePid -match '^\d+$') {
      Adb logcat -d -b main -b system -b crash -v threadtime "--pid=$gamePid" | Out-File -LiteralPath $LogcatFile -Encoding utf8
      "logcat: $LogcatFile (the whole buffers of $Package, pid $gamePid)"
    } else {
      Adb logcat -d -b main -b system -b crash -v threadtime -t $LogcatLines | Out-File -LiteralPath $LogcatFile -Encoding utf8
      "logcat: $LogcatFile ($Package is not running: the last $LogcatLines lines of every process)"
    }
    Get-Content -LiteralPath $LogcatFile | Select-String -Pattern '\[XR\]|\[CTRL\]|\[HOST\]|\[CAMERA\]|\[SPATIAL\]|\[WORLD\]|\[AR\]|\[BATTLE\] cmd|FATAL|AndroidRuntime|E Unity' | Select-Object -First 40 | ForEach-Object { '  ' + $_.Line.Substring(0, [Math]::Min(200, $_.Line.Length)) }
  }
}
exit 0
