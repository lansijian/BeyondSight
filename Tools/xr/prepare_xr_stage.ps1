param(
  [Parameter(Mandatory=$true)][string]$SourceRepo,    # the development clone of https://github.com/lansijian/BeyondSight
  [Parameter(Mandatory=$true)][string]$Commit,        # the commit to build (any length sha); the stage is made from it, never from a working tree
  [string]$StageRoot = 'E:\Rokid2027\BeyondSight-XRBuild',   # ASCII only: Unity's Android tools refuse anything else
  [string]$RokidSdk = '3.0.3',                        # com.rokid.xr.unity and com.rokid.openxr, the versions verified in AR01
  [string]$InputSystem = '1.8.1'                      # what com.rokid.openxr 3.0.3 asks for (the PC game keeps 1.7.0)
)
# Makes the Android XR build workspace from a commit (AR02, 2026-12-01): a plain export of the repository at that
# commit, with the XR manifest written over the game's. It is not a second copy of the game to edit: nothing in it
# is to be changed by hand, and it is made again for every build. The PC game's own manifest is not touched.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\xr\prepare_xr_stage.ps1 -SourceRepo <clone> -Commit <sha>
# Prints the stage path. Exit codes: 0 made or already there; 1 a check failed; 2 the folder exists and is not ours.
$ErrorActionPreference = 'Continue'

function Fail([string]$why) { "PREPARE FAILED: $why"; exit 1 }

if (-not (Test-Path -LiteralPath $SourceRepo)) { Fail "source repository not found: $SourceRepo" }
$SourceRepo = (Resolve-Path -LiteralPath $SourceRepo).Path
$sha = (& git -C $SourceRepo rev-parse --verify "$Commit^{commit}" 2>$null)
if (-not $sha) { Fail "commit not found in $SourceRepo : $Commit" }

# What the stage needs from the commit.
$needed = @('UnityProject/Packages/manifest.json', 'UnityProject/Assets/_Game/Scenes/Boot.unity', 'XRSdk/com.beyondsight.rokidxr/package.json',
  'XRSdk/com.beyondsight.rokidxr/Runtime/BeyondSightXrBoot.cs', 'XRSdk/com.beyondsight.rokidxr/Editor/XRStageSetup.cs', 'Tools/unity_lock.ps1')
$tree = & git -C $SourceRepo ls-tree -r --name-only $sha
foreach ($n in $needed) { if ($tree -notcontains $n) { Fail "commit $sha has no $n (is it on or after feature/ar02-spatial?)" } }
if ($StageRoot -match '[^\x00-\x7F]') { Fail "the stage root must contain ASCII characters only: $StageRoot" }

$short = $sha.Substring(0, 12)
$stage = Join-Path $StageRoot $short
$mark = Join-Path $stage '.xr-stage.json'
if (Test-Path -LiteralPath $mark) {
  $old = Get-Content -LiteralPath $mark -Raw | ConvertFrom-Json
  if ($old.commit -ne $sha) { "REFUSED: $stage is the stage of another commit ($($old.commit)): left alone"; exit 2 }
  "stage already made from $sha : $stage"
  exit 0
}
if (Test-Path -LiteralPath $stage) {
  # A folder without the mark is what a run that failed before writing it leaves behind; an empty one is used again.
  if (@(Get-ChildItem -LiteralPath $stage -Force).Count -gt 0) { "REFUSED: $stage exists and is not a managed stage (no .xr-stage.json): left alone"; exit 2 }
}

New-Item -ItemType Directory -Force -Path $StageRoot | Out-Null
New-Item -ItemType Directory -Force -Path $stage | Out-Null
$tar = Join-Path $StageRoot ("_export_$short.tar")
# A plain export: no .git, no Library, no Evidence, no Builds (none of them are tracked).
& git -C $SourceRepo archive --format=tar "--output=$tar" $sha UnityProject XRSdk Tools Docs AGENTS.md README.md .gitattributes .gitignore
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $tar)) { Fail "git archive failed for $sha" }
# Both paths are given relative to the stage root: GNU tar reads "E:" in a file name as a remote host and
# mangles backslashes.
Push-Location $StageRoot
try { & tar -xf (Split-Path -Leaf $tar) -C (Split-Path -Leaf $stage); $tarExit = $LASTEXITCODE } finally { Pop-Location }
if ($tarExit -ne 0) { Fail "extracting the export into $stage failed" }

# ---- the XR manifest: the game's, with the Rokid packages, the registry and the adapter ----
$manifestPath = Join-Path $stage 'UnityProject\Packages\manifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
$deps = [ordered]@{}
foreach ($p in $manifest.dependencies.PSObject.Properties) { $deps[$p.Name] = $p.Value }
$deps['com.unity.inputsystem'] = $InputSystem
$deps['com.rokid.xr.unity'] = $RokidSdk
$deps['com.unity.modules.androidjni'] = '1.0.0'            # used by the SDK, not declared by it (AR01)
$deps['com.unity.modules.unitywebrequesttexture'] = '1.0.0' # used by the SDK, not declared by it (AR01)
$deps['com.beyondsight.rokidxr'] = 'file:../../XRSdk/com.beyondsight.rokidxr'   # the adapter, from the same commit
$sorted = [ordered]@{}
foreach ($k in ($deps.Keys | Sort-Object)) { $sorted[$k] = $deps[$k] }
$out = [ordered]@{ dependencies = $sorted; scopedRegistries = @( [ordered]@{ name = 'Rokid'; url = 'https://npm.rokid.com/'; scopes = @('com.rokid') } ) }
[System.IO.File]::WriteAllText($manifestPath, ($out | ConvertTo-Json -Depth 6) + "`n", (New-Object System.Text.UTF8Encoding($false)))

$summary = [ordered]@{
  source_repository = $SourceRepo
  commit = $sha
  made_utc = [DateTime]::UtcNow.ToString('O')
  manifest = 'UnityProject/Packages/manifest.json (generated by Tools/xr/prepare_xr_stage.ps1)'
  rokid_sdk = "com.rokid.xr.unity $RokidSdk (brings com.rokid.openxr $RokidSdk, XR Management 4.4.1, OpenXR 1.14.3, AR Foundation 5.2.0, XR Hands 1.5.0, XRI 3.0.5)"
  input_system = $InputSystem
  adapter = 'com.beyondsight.rokidxr file:../../XRSdk/com.beyondsight.rokidxr (from the same commit)'
  android = 'ARM64, minSdk 28, IL2CPP, OpenGL ES 3, package com.beyondsight.game (set by the adapter''s XRStageSetup at build time)'
}
[System.IO.File]::WriteAllText($mark, ($summary | ConvertTo-Json -Depth 4) + "`n", (New-Object System.Text.UTF8Encoding($false)))
"stage made from $sha"
"  $stage"
"  rokid sdk $RokidSdk, input system $InputSystem, adapter from the commit, PC manifest untouched"
exit 0
