param(
  [Parameter(Mandatory=$true)][string]$Name,
  [string]$Shots = 'overview',
  [int]$Width = 1600,
  [int]$Height = 900,
  [string]$Cam = '',
  [string]$Scene = '',
  [string]$Extra = '',
  [switch]$SkipBuild
)
# Build the Player through the BootBuild contract, launch it, capture real Player frames.
# One Unity process at a time. Evidence goes to Evidence/<Name>/.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'UnityProject'
$ev = Join-Path $root "Evidence\$Name"
New-Item -ItemType Directory -Force -Path $ev | Out-Null

if (-not $SkipBuild) {
  . (Join-Path $PSScriptRoot 'unity_lock.ps1')
  Enter-UnityLock
  try {
    $blog = Join-Path $ev 'unity_build.log'
    $uargs = @('-batchmode','-nographics','-quit','-projectPath',$proj,
      '-executeMethod','BeyondSight.EditorTools.BootBuild.BuildPlayer','-bsBuildName',$Name,'-logFile',$blog)
    if ($Scene) { $uargs += @('-bsScene',$Scene) }
    $p = Start-Process -FilePath 'D:\Unity\Editor\Unity.exe' -PassThru -Wait -ArgumentList $uargs
  } finally { Exit-UnityLock }
  $ncs = (Select-String -LiteralPath $blog -Pattern 'error CS' | Measure-Object).Count
  "build exit=$($p.ExitCode) error_CS=$ncs"
  if ($p.ExitCode -ne 0 -or $ncs -gt 0) { Select-String -LiteralPath $blog -Pattern 'error CS' | Select-Object -First 10 | ForEach-Object { $_.Line }; exit 1 }
}

$exe = Join-Path $root "Builds\PC\$Name\BeyondSight.exe"
$sw = [Diagnostics.Stopwatch]::StartNew()
$argList = @('-screen-width',$Width,'-screen-height',$Height,'-screen-fullscreen','0',
  '-logFile',(Join-Path $ev 'player.log'),'-bsShotDir',$ev,'-bsShots',$Shots)
if ($Cam) { $argList += @('-bsCam',$Cam) }
if ($Extra) { $argList += ($Extra -split ' ') }
$pl = Start-Process -FilePath $exe -PassThru -ArgumentList $argList
if (-not $pl.WaitForExit(120000)) { $pl.Kill(); 'PLAYER KILLED (timeout)' } else { "player exit=$($pl.ExitCode) seconds=$([int]$sw.Elapsed.TotalSeconds)" }
Get-Content (Join-Path $ev 'probe.txt') -ErrorAction SilentlyContinue
Select-String -LiteralPath (Join-Path $ev 'player.log') -Pattern 'Exception|Error|corrupt' -ErrorAction SilentlyContinue | Select-Object -First 8 | ForEach-Object { 'LOG: ' + $_.Line }
# JPEG copies for the vision route (raw PNG reads can be rejected). Do not pipe this script into Select-Object -First:
# an early pipeline stop kills it before this step.
$py = @"
import glob, os
from PIL import Image
for f in glob.glob(r'$ev\*.png'):
    Image.open(f).convert('RGB').save(f[:-4]+'.jpg', quality=90)
"@
$py | & 'D:\miniconda\python.exe' -
