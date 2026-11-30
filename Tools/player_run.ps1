param(
  [Parameter(Mandatory=$true)][string]$Build,        # folder name under Builds/PC (must already exist)
  [Parameter(Mandatory=$true)][string]$Evidence,     # folder name under Evidence/ (receives shots, metadata, player.log)
  [string]$Shots = 'overview',
  [string]$Cam = '',
  [int]$Width = 1600,
  [int]$Height = 900,
  [int]$TimeoutSeconds = 300,
  [string]$Extra = ''
)
# Launch an EXISTING Player build directly (no build step) and capture real Player frames.
# This is the script to use for battle runs. It does not build, and unlike
# build_and_shoot.ps1 -SkipBuild a missing exe is an error (exit 2), never a silent success.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\player_run.ps1 -Build Battle04 -Evidence Shots01 `
#       -Shots "deployment@deploy+2.5,rift@riftsel+4" -Extra "-bsBattle -bsAuto"
#
# Shot syntax: name | name@gate | name@gate+delay   (see Runtime/Boot/ShotRunner.cs).
# Exit codes: 0 player exited on its own; 1 player timed out and was closed; 2 exe missing;
#             3 the evidence folder already holds PNG files (evidence is write-once, pick a new folder name).
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root "Builds\PC\$Build\BeyondSight.exe"
$ev = Join-Path $root "Evidence\$Evidence"

if (-not (Test-Path -LiteralPath $exe)) { "MISSING EXE: $exe"; exit 2 }
New-Item -ItemType Directory -Force -Path $ev | Out-Null
if (Get-ChildItem -LiteralPath $ev -Filter '*.png' -ErrorAction SilentlyContinue) {
  "EVIDENCE FOLDER ALREADY HAS PNG FILES (write-once): $ev"; exit 3
}

$argList = @('-screen-width', $Width, '-screen-height', $Height, '-screen-fullscreen', '0',
  '-logFile', (Join-Path $ev 'player.log'), '-bsBuild', $Build, '-bsShotDir', $ev, '-bsShots', $Shots)
if ($Cam) { $argList += @('-bsCam', $Cam) }
if ($Extra) { $argList += ($Extra -split ' ') }

"launch: $exe"
"args : $($argList -join ' ')"
# The Player is not a Unity editor process, so this script does not take the Unity mutex. A running editor is
# only reported: a build started from it could overwrite Builds\PC\<Build> while the Player is running.
$stray = Get-Process -Name Unity -ErrorAction SilentlyContinue
if ($stray) { "WARNING: Unity.exe is running (pid $($stray.Id -join ',')). Do not rebuild '$Build' until this run is over." }
# This machine is shared (2026-11-27). The Player keeps running when its window is not in front (runInBackground is
# set in the project) and its pictures are taken from what it renders, not from the screen. So, as soon as its
# window exists, it is put behind whatever the person at the machine is looking at, and the keyboard goes back to
# the window that had it: a Player that stays on top for the three minutes of a run is in the way, and one that
# keeps the focus unseen takes the person's keys. The window is not minimised (a minimised Player may stop drawing).
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class WinZ {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool altTab);
  [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
}
"@
$wasFront = [WinZ]::GetForegroundWindow()
$sw = [Diagnostics.Stopwatch]::StartNew()
$pl = $null
try {
  $pl = Start-Process -FilePath $exe -PassThru -ArgumentList $argList
  $deadlineZ = (Get-Date).AddSeconds(60)
  while ((Get-Date) -lt $deadlineZ) {
    $pl.Refresh()
    if ($pl.HasExited -or $pl.MainWindowHandle -ne 0) { break }
    Start-Sleep -Milliseconds 100
  }
  if (-not $pl.HasExited -and $pl.MainWindowHandle -ne 0) {
    # HWND_BOTTOM = 1; SWP_NOSIZE 0x1 | SWP_NOMOVE 0x2 | SWP_NOACTIVATE 0x10
    [void][WinZ]::SetWindowPos($pl.MainWindowHandle, [IntPtr]1, 0, 0, 0, 0, 0x13)
    if ([WinZ]::GetForegroundWindow() -eq $pl.MainWindowHandle -and $wasFront -ne [IntPtr]::Zero -and [WinZ]::IsWindow($wasFront)) {
      [void][WinZ]::SetForegroundWindow($wasFront)
      if ([WinZ]::GetForegroundWindow() -eq $pl.MainWindowHandle) {
        [WinZ]::SwitchToThisWindow($wasFront, $true)
        Start-Sleep -Milliseconds 200
      }
      if ([WinZ]::GetForegroundWindow() -eq $pl.MainWindowHandle) {
        $wp = [uint32]0; $wf = [uint32]0
        [void][WinZ]::GetWindowThreadProcessId($pl.MainWindowHandle, [ref]$wp)
        [void][WinZ]::GetWindowThreadProcessId($wasFront, [ref]$wf)
        $me = [uint32][System.Threading.Thread]::CurrentThread.ManagedThreadId
        $ok = [WinZ]::AttachThreadInput($me, $wp, $true)
        [void][WinZ]::SetForegroundWindow($wasFront)
        if ($ok) { [void][WinZ]::AttachThreadInput($me, $wp, $false) }
      }
    }
    if ([WinZ]::GetForegroundWindow() -eq $pl.MainWindowHandle) { 'WARNING: the Player''s window keeps the keyboard focus (it is behind, but keys would reach it)' }
    else { 'player window put behind the other windows; it keeps running (runInBackground)' }
  }
  if (-not $pl.WaitForExit($TimeoutSeconds * 1000)) { $pl.Kill(); 'PLAYER TIMED OUT AND WAS CLOSED' }
} finally { }
if ($pl.HasExited) { "player exit=$($pl.ExitCode) seconds=$([int]$sw.Elapsed.TotalSeconds)" }

Get-Content -LiteralPath (Join-Path $ev 'probe.txt') -Encoding UTF8 -ErrorAction SilentlyContinue
Select-String -LiteralPath (Join-Path $ev 'player.log') -Pattern '\[AUTO\] RESULT|Exception|Error|corrupt|\[SHOT\] REFUSE' -ErrorAction SilentlyContinue |
  Select-Object -First 12 | ForEach-Object { 'LOG: ' + $_.Line }
if (Test-Path -LiteralPath $exe) {
  # JPEG copies for the vision route (raw PNG reads can be rejected).
  $py = @"
import glob
from PIL import Image
for f in glob.glob(r'$ev\*.png'):
    Image.open(f).convert('RGB').save(f[:-4] + '.jpg', quality=90)
"@
  $py | & 'D:\miniconda\python.exe' -
  & 'D:\miniconda\python.exe' (Join-Path $root 'Tools\py\measure_exposure.py') (Get-ChildItem -LiteralPath $ev -Filter '*.png' | ForEach-Object { $_.FullName })
}
if ($pl.HasExited -and $pl.ExitCode -eq 0) { exit 0 } else { exit 1 }
