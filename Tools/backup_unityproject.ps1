param(
  [Parameter(Mandatory=$true)][string]$Tag,             # folder suffix, e.g. preQ24
  [string]$Root = '',                                  # repository root; default: the folder above Tools\
  [string]$Dest = ''                                   # optional target folder; default: %TEMP%\bs_unityproj_backup_<date>_<Tag>
)
# Copy UnityProject's source folders (Assets, Packages, ProjectSettings, UserSettings; not Library) to a new
# folder, as required before every build. The copy is plain: no /MIR, no /PURGE, nothing is ever deleted.
# An existing target folder is refused (backups are write-once): pick another -Tag.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\backup_unityproject.ps1 -Tag preQ24
#
# Exit codes: 0 copied; 2 source folder missing; 3 target already exists; 4 a copy failed (robocopy >= 8).
$ErrorActionPreference = 'Continue'
if (-not $Root) { $Root = Split-Path -Parent $PSScriptRoot }
$src = Join-Path $Root 'UnityProject'
if (-not (Test-Path -LiteralPath $src -PathType Container)) { "MISSING SOURCE: $src"; exit 2 }
if (-not $Dest) { $Dest = Join-Path $env:TEMP ("bs_unityproj_backup_{0}_{1}" -f (Get-Date -Format 'yyyy-MM-dd'), $Tag) }
if (Test-Path -LiteralPath $Dest) { "TARGET ALREADY EXISTS (write-once): $Dest"; exit 3 }
New-Item -ItemType Directory -Force -Path $Dest | Out-Null
$failed = 0
foreach ($d in 'Assets', 'Packages', 'ProjectSettings', 'UserSettings') {
  $from = Join-Path $src $d
  if (-not (Test-Path -LiteralPath $from)) { "skip (not present): $d"; continue }
  robocopy $from (Join-Path $Dest $d) /E /NFL /NDL /NJH /NJS /NP | Out-Null
  $rc = $LASTEXITCODE
  if ($rc -ge 8) { $failed = 1; "COPY FAILED: $d (robocopy $rc)" } else { "copied: $d (robocopy $rc)" }
}
$count = (Get-ChildItem -LiteralPath (Join-Path $Dest 'Assets') -Recurse -File -ErrorAction SilentlyContinue | Measure-Object).Count
$srcCount = (Get-ChildItem -LiteralPath (Join-Path $src 'Assets') -Recurse -File -ErrorAction SilentlyContinue | Measure-Object).Count
"backup: $Dest   Assets files: $count of $srcCount in the source"
if ($failed) { exit 4 }
exit 0
