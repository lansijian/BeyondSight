# Holds the shared Unity lock while ONE Unity Editor runs for MCP operations, and releases it when that editor exits.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\unity_mcp_editor.ps1 -ProjectPath <dir> -Log <file> [-Batch] [-TimeoutMinutes 20]
#
# The same mutex as unity_tests.ps1 / unity_build.ps1: while this session lives, those scripts refuse to start
# (they would find a Unity.exe and stop at Enter-UnityLock). End the session through the editor itself, for example
# MCP execute_code: UnityEditor.EditorApplication.Exit(0). On a timeout the process is left running and reported;
# this script never kills an editor and never deletes a lock file.
param(
    [Parameter(Mandatory = $true)][string]$ProjectPath,
    [Parameter(Mandatory = $true)][string]$Log,
    [switch]$Batch,
    [int]$TimeoutMinutes = 20
)
$ErrorActionPreference = 'Continue'
. (Join-Path $PSScriptRoot 'unity_lock.ps1')
$list = @('-projectPath', $ProjectPath, '-logFile', $Log)
if ($Batch) { $list = @('-batchmode') + $list }
Enter-UnityLock
try {
    $p = Start-Process -FilePath 'D:\Unity\Editor\Unity.exe' -PassThru -ArgumentList $list
    Write-Output ("[mcp-editor] started pid=" + $p.Id + " project=" + $ProjectPath + " batch=" + $Batch.IsPresent)
    if (-not $p.WaitForExit($TimeoutMinutes * 60 * 1000)) {
        Write-Output ("[mcp-editor] TIMED OUT after " + $TimeoutMinutes + " min; pid " + $p.Id + " is still running and must be closed through the editor")
    } else {
        Write-Output ("[mcp-editor] editor exit=" + $p.ExitCode)
    }
} finally {
    Exit-UnityLock
}
