param(
  [string]$Mode = 'runs',            # runs | loghash | config
  [string]$Out = '',                 # folder name under Evidence/ (runs: results go here; config: config_sets.csv)
  [string]$Sets = 'runtime,gdd,defaults',
  [string]$Strategies = 'all',
  [int]$Seeds = 200,
  [string]$CoreDir = '',             # another copy of the rules core *.cs, e.g. a pre-refactor backup (equivalence check)
  [string]$Variant = 'after',        # name of the build folder under %TEMP%\bs_sim (use one per CoreDir)
  [int]$MaxSeconds = 900,
  [ValidateSet('mono', 'dotnet')][string]$Runtime = 'mono'
)
# Build and run the headless balance simulator on the pure C# rules core.
#   Tools\sim\run.ps1 -Mode runs -Out Balance01
#   Tools\sim\run.ps1 -Mode loghash -Seeds 40 -Variant before -CoreDir <backup of the rules core>
#   Tools\sim\run.ps1 -Mode config -Out Balance01
# No Unity editor process is started. The compiler is the Roslyn csc shipped inside the Unity editor.
#
# Runtime: 'mono' (default) runs on the Mono that ships with the editor, against its unityjit profile. That is
# the Player's own runtime, and it matters: for a variable times a float constant Mono keeps a wider
# intermediate than .NET does, so `(int)Math.Round(55 * 1.1f)` is 61 on Mono and 60 on .NET 6.
# 'dotnet' (the editor's .NET 6) is kept only to show that difference.
# Nothing is deleted: the build output is overwritten in place and an evidence folder that already holds
# summary.csv is refused. The results are [SIM] evidence, never Player or human evidence.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)      # Tools\sim -> Tools -> repo root
$data = 'D:\Unity\Editor\Data'
$mono = Join-Path $data 'MonoBleedingEdge'
$profile = Join-Path $mono 'lib\mono\unityjit-win32'
$core = if ($CoreDir) { $CoreDir } else { Join-Path $root 'UnityProject\Assets\_Game\Runtime\Core\Rules' }
$sources = @(Get-ChildItem -LiteralPath $core -Filter '*.cs' | ForEach-Object { $_.FullName }) +
           @(Get-ChildItem -LiteralPath (Join-Path $root 'Tools\sim') -Filter '*.cs' | ForEach-Object { $_.FullName })
$build = Join-Path $env:TEMP "bs_sim\$Variant-$Runtime"
New-Item -ItemType Directory -Force -Path $build | Out-Null
$app = Join-Path $build 'sim.exe'           # an exe target, so that Main is the entry point

if ($Runtime -eq 'mono') {
  $refs = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Facades\System.ValueTuple.dll', 'Facades\System.Runtime.dll', 'Facades\netstandard.dll') |
          ForEach-Object { '-r:' + (Join-Path $profile $_) }
} else {
  $refs = @('-r:' + (Join-Path $data 'NetStandard\ref\2.1.0\netstandard.dll'))
}
$files = $sources | ForEach-Object { '"' + $_ + '"' }
$lines = & (Join-Path $data 'NetCoreRuntime\dotnet.exe') (Join-Path $data 'DotNetSdkRoslyn\csc.dll') -nologo -noconfig -nostdlib `
  -target:exe -langversion:9.0 -nullable:disable -nowarn:CS1701,CS1702 -warn:0 -out:$app @refs @files 2>&1
$bad = @($lines | Where-Object { "$_" -match 'error CS' })
"[sim build $Variant on $Runtime] rules core: $core | sources: $($sources.Count) | errors=$($bad.Count)"
$bad | Select-Object -First 20 | ForEach-Object { '   ' + $_ }
if ($bad.Count -gt 0) { exit 1 }

$sha = (& git -c safe.directory=* -C $root rev-parse HEAD) -join ''
$dirty = @(& git -c safe.directory=* -C $root status --short).Count
$gitInfo = "git=$sha,uncommitted=$dirty,runtime=$Runtime"
$simArgs = @('-mode', $Mode, '-sets', $Sets, '-strategies', $Strategies, '-seeds', "$Seeds", '-maxSeconds', "$MaxSeconds", '-git', $gitInfo)
if ($Out) {
  $outDir = if ([System.IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $root "Evidence\$Out" }
  $simArgs += @('-out', $outDir)
}
if ($Runtime -eq 'mono') {
  # load the editor's own class libraries, the ones the Player's scripts are compiled against
  $savedMonoPath = $env:MONO_PATH
  $env:MONO_PATH = $profile
  & (Join-Path $mono 'bin\mono.exe') $app @simArgs
  $code = $LASTEXITCODE
  $env:MONO_PATH = $savedMonoPath
} else {
  Set-Content -LiteralPath (Join-Path $build 'sim.runtimeconfig.json') -Encoding Ascii -Value `
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.21"}}}'
  & (Join-Path $data 'NetCoreRuntime\dotnet.exe') $app @simArgs
  $code = $LASTEXITCODE
}
"sim exit=$code"
exit $code
