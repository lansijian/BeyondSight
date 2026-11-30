# Compile the project's three assemblies with the Roslyn compiler shipped inside the Unity editor.
# This is a PRE-CHECK only: it never starts a Unity editor process, touches no project file and writes to %TEMP%.
# Gate A evidence still has to come from a real Unity batch compile (unity_tests.ps1 / BootBuild logs).
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\csc_precheck.ps1
# Exit codes: 0 every assembly compiled and its .dll was written by this run; 1 otherwise.
#
# Until 2026-11-25 this script printed OK whatever the compiler said: Compile() returned its log lines together
# with the boolean, the caller received an array (always true) and the error lines were never shown. Messages now
# go straight to the console and the function returns only the verdict; a compiler that produced no output file
# counts as a failure.
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$game = Join-Path $root 'UnityProject\Assets\_Game'
$data = 'D:\Unity\Editor\Data'
$out = Join-Path $env:TEMP 'bs_precompile'
# Nothing is ever deleted here: the folder is created if missing and the compiler overwrites its own .dll outputs.
New-Item -ItemType Directory -Force -Path $out | Out-Null

$engine = @(Get-ChildItem -LiteralPath (Join-Path $data 'Managed\UnityEngine') -Filter 'UnityEngine.*Module.dll' | ForEach-Object { $_.FullName })
# The editor's modules only. Adding the monolithic UnityEditor.dll as well makes every editor type "defined in
# two assemblies" (CS0433), which is what hid the real result before.
$editor = @(Get-ChildItem -LiteralPath (Join-Path $data 'Managed\UnityEngine') -Filter 'UnityEditor.*Module.dll' | ForEach-Object { $_.FullName })
$netstd = Join-Path $data 'NetStandard\ref\2.1.0\netstandard.dll'
# Package assemblies (URP and its dependencies) as Unity last compiled them into the project's Library. The
# editor code uses them (UnityEngine.Rendering.Universal); they are absent only in a project never opened.
$sa = Join-Path $root 'UnityProject\Library\ScriptAssemblies'
$packages = @()
if (Test-Path -LiteralPath $sa) {
  $packages = @(Get-ChildItem -LiteralPath $sa -Filter 'Unity*.dll' | Where-Object { $_.Name -notmatch 'TestRunner|TestFramework' } | ForEach-Object { $_.FullName })
}
[Console]::WriteLine("refs: engine=$($engine.Count) editor=$($editor.Count) packages=$($packages.Count)")

function Compile([string]$name, [string[]]$sources, [string[]]$extraRefs) {
  $refs = @($netstd) + $engine + $extraRefs | ForEach-Object { '-r:' + $_ }
  $files = $sources | ForEach-Object { '"' + $_ + '"' }
  $dll = Join-Path $out ($name + '.dll')
  $started = Get-Date
  $lines = & (Join-Path $data 'NetCoreRuntime\dotnet.exe') (Join-Path $data 'DotNetSdkRoslyn\csc.dll') -nologo -noconfig -nostdlib `
    -target:library -langversion:9.0 -nullable:disable -nowarn:CS1701,CS1702 -warn:0 -out:$dll @refs @files 2>&1
  $bad = @($lines | Where-Object { "$_" -match 'error CS' })
  $fresh = (Test-Path -LiteralPath $dll) -and ((Get-Item -LiteralPath $dll).LastWriteTime -ge $started.AddSeconds(-2))
  [Console]::WriteLine("[$name] files=$($sources.Count) errors=$($bad.Count) dll_written=$fresh")
  $bad | Select-Object -First 30 | ForEach-Object { [Console]::WriteLine('   ' + $_) }
  if (-not $fresh) { [Console]::WriteLine('   no output from the compiler: ' + (@($lines) -join ' | ')) }
  return ([bool](($bad.Count -eq 0) -and $fresh))
}

$ok = [bool](Compile 'BeyondSight.Core' @(Get-ChildItem -LiteralPath (Join-Path $game 'Runtime\Core\Rules') -Filter '*.cs' | ForEach-Object { $_.FullName }) @())
$coreDll = Join-Path $out 'BeyondSight.Core.dll'
$ok = ([bool](Compile 'BeyondSight.Runtime' @(Get-ChildItem -LiteralPath (Join-Path $game 'Runtime') -Filter '*.cs' -Recurse | Where-Object { $_.FullName -notmatch '\\Core\\' } | ForEach-Object { $_.FullName }) (@($coreDll) + $packages))) -and $ok
$rtDll = Join-Path $out 'BeyondSight.Runtime.dll'
$ok = ([bool](Compile 'BeyondSight.Editor' @(Get-ChildItem -LiteralPath (Join-Path $game 'Editor') -Filter '*.cs' | ForEach-Object { $_.FullName }) ($editor + $packages + @($coreDll, $rtDll)))) -and $ok
if ($ok) { 'CSC PRECHECK OK (not a substitute for the Unity compile)' ; exit 0 } else { 'CSC PRECHECK FAILED'; exit 1 }
