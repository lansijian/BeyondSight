param(
  [string]$Out = '',              # folder for the WAVs and clips.txt: a name under Evidence\ (made once), or a full path
  [int]$Rate = 48000
)
# Makes every clip of SoundKit (the battle's sounds) outside Unity and writes it to WAV: for looking at the sounds
# before a build.   Tools\sim\soundkit\soundkit.ps1 -Out Sound01_Q177
# No Unity editor process is started. The compiler is the Roslyn csc shipped inside the editor; it runs on the editor's
# Mono. Nothing is deleted; a folder that already holds clips.txt is refused (evidence folders are write-once).
# The output is [AUTO] evidence: a console program's, not the Player's, and nobody has heard it.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))      # Tools\sim\soundkit -> Tools -> repo root
$data = 'D:\Unity\Editor\Data'
$mono = Join-Path $data 'MonoBleedingEdge'
$profile = Join-Path $mono 'lib\mono\unityjit-win32'
$kit = Join-Path $root 'UnityProject\Assets\_Game\Runtime\Battle\SoundKit.cs'
$sources = @($kit, (Join-Path $PSScriptRoot 'Harness.cs'))
if (-not (Test-Path -LiteralPath $kit)) { "missing: $kit"; exit 2 }
if (-not $Out) { "-Out is required"; exit 2 }
$dir = if ([System.IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $root $Out }      # a full path, or a name under the repository root
if (Test-Path -LiteralPath (Join-Path $dir 'clips.txt')) { "exists: $Out already holds clips.txt (write-once; use a new name)"; exit 3 }
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$build = Join-Path $env:TEMP 'bs_sim\soundkit'
New-Item -ItemType Directory -Force -Path $build | Out-Null
$app = Join-Path $build 'soundkit.exe'
$refs = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Facades\System.ValueTuple.dll', 'Facades\System.Runtime.dll', 'Facades\netstandard.dll') |
        ForEach-Object { '-r:' + (Join-Path $profile $_) }
$files = $sources | ForEach-Object { '"' + $_ + '"' }
$lines = & (Join-Path $data 'NetCoreRuntime\dotnet.exe') (Join-Path $data 'DotNetSdkRoslyn\csc.dll') -nologo -noconfig -nostdlib `
  -target:exe -langversion:9.0 -nullable:disable -nowarn:CS1701,CS1702 -warn:0 -out:$app @refs @files 2>&1
$bad = @($lines | Where-Object { "$_" -match 'error CS' })
"[soundkit build] errors=$($bad.Count)"
$bad | Select-Object -First 30 | ForEach-Object { '   ' + $_ }
if ($bad.Count -gt 0) { exit 1 }
$savedMonoPath = $env:MONO_PATH
$env:MONO_PATH = $profile
& (Join-Path $mono 'bin\mono.exe') $app $dir $Rate
$code = $LASTEXITCODE
$env:MONO_PATH = $savedMonoPath
"soundkit exit=$code  -> $dir"
exit $code
