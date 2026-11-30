# Shared Unity lock. Only ONE Unity process may run at a time (project rule), and several agents work in this repo.
# Dot-source this file, then:
#     Enter-UnityLock           # blocks until the lock is free (max 30 min), then also checks no stray Unity.exe
#     try { ... run Unity ... } finally { Exit-UnityLock }
$script:BsLock = $null

function Enter-UnityLock {
    param([int]$TimeoutMinutes = 30)
    $script:BsLock = New-Object System.Threading.Mutex($false, 'Global\BeyondSight_Unity_Lock')
    $ok = $false
    try { $ok = $script:BsLock.WaitOne([TimeSpan]::FromMinutes($TimeoutMinutes)) }
    catch [System.Threading.AbandonedMutexException] { $ok = $true }   # previous owner died; we now own it
    if (-not $ok) { throw "Could not get the Unity lock within $TimeoutMinutes min." }
    $stray = Get-Process -Name Unity -ErrorAction SilentlyContinue
    if ($stray) { Exit-UnityLock; throw "Unity.exe is already running (pid $($stray.Id -join ',')) but the lock was free: someone started Unity outside the lock." }
    Write-Host "[unity-lock] acquired"
}

function Exit-UnityLock {
    if ($script:BsLock) { try { $script:BsLock.ReleaseMutex() } catch {} ; $script:BsLock.Dispose(); $script:BsLock = $null; Write-Host "[unity-lock] released" }
}
