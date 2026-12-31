[CmdletBinding()]
param(
    [string]$GameExe = 'C:\Program Files (x86)\Steam\steamapps\common\Citystate Metropolis\Citystate Metropolis.exe',
    [int]$Port = 18643,
    [int]$TimeoutSeconds = 360,
    [string]$OutputDirectory = (Join-Path $env:USERPROFILE ('CodeProjects\temp\csm-e2e-' + [Guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($Port -lt 1024 -or $Port -gt 65535 -or $Port -eq 18642) { throw 'Use an isolated non-primary port' }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path $OutputDirectory).Path
$root = Join-Path $env:USERPROFILE 'AppData\LocalLow\Andy Sztark\Citystate Metropolis'
function Get-ProtectedManifest {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $root 'Saves\Praxis') -File -Recurse)
    $files += Get-Item -LiteralPath (Join-Path $root 'Mods\disabled.txt')
    @($files | Sort-Object FullName | ForEach-Object {
        '{0}|{1}' -f $_.FullName, (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    })
}
$before = Get-ProtectedManifest
$before | Set-Content -LiteralPath (Join-Path $OutputDirectory 'protected-before.txt') -Encoding UTF8
$primary = @(Get-CimInstance Win32_Process | Where-Object Name -eq 'Citystate Metropolis.exe')
$running = @(Get-Process -Name 'Citystate Metropolis' -ErrorAction SilentlyContinue)
$identities = @($primary | Select-Object ProcessId,CreationDate,CommandLine)
$report = [ordered]@{ status = 'RUNNING'; port = $Port; primary = $identities; processIds = @($running.Id); checks = @(); output = $OutputDirectory }
$child = $null
$log = Join-Path $OutputDirectory ('unity-e2e-' + [Guid]::NewGuid().ToString('N') + '.log')
$result = Join-Path $OutputDirectory 'e2e-results.json'
if (Test-Path -LiteralPath $result) { throw 'Use a fresh output directory, stale results exist' }
$keys = @('CSM_AUTO_PLAYTEST_SAVE','CSM_AUTO_PLAYTEST_RESULTS','CSM_CIVIC_PULSE_PORT')
$old = @{}
foreach ($key in $keys) { $old[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
try {
    if ($primary.Count -gt 0 -or $running.Count -gt 0) {
        # Fail closed: boot flags cannot certify Steam/shared-state dual-instance safety.
        $report.status = 'PRIMARY_GAME_RUNNING_SKIP'
        $report.reason = 'Dual-instance isolation is not certified. Primary processes untouched.'
        return
    }
    if (!(Test-Path -LiteralPath (Join-Path $root 'Saves\Praxis_CivisTest'))) { throw 'Test clone missing' }
    if (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue) { throw 'Isolated port occupied' }
    $env:CSM_AUTO_PLAYTEST_SAVE = 'Praxis_CivisTest'
    $env:CSM_AUTO_PLAYTEST_RESULTS = $result
    $env:CSM_CIVIC_PULSE_PORT = "$Port"
    $args = '-force-d3d11 -screen-fullscreen 0 -screen-width 800 -screen-height 600 -popupwindow -logFile "' + $log + '"'
    $taskName = 'CsmE2E-' + [Guid]::NewGuid().ToString('N')
    $launchScript = Join-Path $OutputDirectory 'interactive-launch.ps1'
    $escape = { param($s) "'" + $s.Replace("'", "''") + "'" }
    $lines = @(
        ('Start-Transcript -Path ' + (& $escape (Join-Path $OutputDirectory 'interactive-launch.log')))
        '$ErrorActionPreference = ''Stop'''
        '$env:SteamAppId = ''2828020'''
        '$env:CSM_AUTO_PLAYTEST_SAVE = ''Praxis_CivisTest'''
        ('$env:CSM_AUTO_PLAYTEST_RESULTS = ' + (& $escape $result))
        ('$env:CSM_CIVIC_PULSE_PORT = ' + (& $escape "$Port"))
        ('. ' + (& $escape (Join-Path $PSScriptRoot 'e2e-noactivate.ps1')))
        'if ([Diagnostics.Process]::GetCurrentProcess().SessionId -ne 1) { throw ''Interactive Session 1 required'' }'
        'if (Get-Process -Name ''Citystate Metropolis'' -ErrorAction SilentlyContinue) { throw ''Primary appeared before launch'' }'
        ('[CsmNoActivateLauncher]::Launch(' + (& $escape $GameExe) + ', ' + (& $escape $args) + ')')
    )
    [IO.File]::WriteAllLines($launchScript, $lines, (New-Object Text.UTF8Encoding($true)))
    $action = 'powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $launchScript + '"'
    try {
        & schtasks.exe /Create /TN $taskName /TR $action /SC ONCE /ST 23:59 /RU ([Security.Principal.WindowsIdentity]::GetCurrent().Name) /IT /F | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Interactive task creation failed' }
        Set-ScheduledTask -TaskName $taskName -Settings (New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries) | Out-Null
        # Explicit session avoids SSH Session 0. Legacy engine avoids queued USE tasks.
        $scheduler = New-Object -ComObject Schedule.Service
        $scheduler.Connect()
        $folder = $scheduler.GetFolder('\')
        $definition = $folder.GetTask($taskName).Definition
        $definition.Settings.UseUnifiedSchedulingEngine = $false
        $folder.RegisterTaskDefinition($taskName, $definition, 6, $null, $null, 3, $null) | Out-Null
        $folder.GetTask($taskName).RunEx($null, 4, 1, $null) | Out-Null

        $launchDeadline = [DateTime]::UtcNow.AddSeconds(30)
        do {
            $matches = @(Get-CimInstance Win32_Process -Filter "Name='Citystate Metropolis.exe'" | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($log) })
            if ($matches.Count -eq 1) { $child = [int]$matches[0].ProcessId; break }
            Start-Sleep -Milliseconds 200
        } while ([DateTime]::UtcNow -lt $launchDeadline)
        if ($null -eq $child) { throw 'Interactive child not found by unique logFile' }
        $report.childSessionId = $matches[0].SessionId
        if ($matches[0].SessionId -ne 1) { throw 'Child is not in interactive Session 1' }
    } finally {
        Get-ScheduledTaskInfo -TaskName $taskName -ErrorAction SilentlyContinue | Select-Object TaskName,LastRunTime,LastTaskResult | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory 'task-results.json')
        & schtasks.exe /Delete /TN $taskName /F | Out-Null
    }
    $report.childPid = $child
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while (!(Test-Path -LiteralPath $result)) {
        if ([DateTime]::UtcNow -ge $deadline) { throw 'In-process E2E timed out' }
        if (!(Get-Process -Id $child -ErrorAction SilentlyContinue)) { throw 'E2E child exited before results' }
        Start-Sleep -Milliseconds 500
    }
    $inProcess = Get-Content -Raw -LiteralPath $result | ConvertFrom-Json
    $report.inProcess = $inProcess
    if ($inProcess.status -ne 'PASS') { throw 'In-process assertions failed' }
    foreach ($path in @('/health','/api/v1/snapshot','/api/v1/cross-dlc')) {
        $value = Invoke-RestMethod -Uri "http://127.0.0.1:$Port$path" -TimeoutSec 15
        $value | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $OutputDirectory ($path.Replace('/','_') + '.json')) -Encoding UTF8
        if ($path -eq '/api/v1/snapshot') {
            if ($value.population -le 0 -or $null -eq $value.activeEra -or [string]::IsNullOrWhiteSpace($value.eraMode)) {
                throw 'Snapshot must contain positive population, activeEra, and eraMode'
            }
        }
        $report.checks += @{ name = $path; passed = $true }
    }
    $advisor = Get-ChildItem -Path (Split-Path $PSScriptRoot) -Filter civic_advisor.py -Recurse | Select-Object -First 1
    if (!$advisor) { throw 'civic_advisor.py missing' }
    & python $advisor.FullName --once --url "http://127.0.0.1:$Port" *> (Join-Path $OutputDirectory 'advisor.log')
    if ($LASTEXITCODE -ne 0) { throw 'Advisor failed' }
    $text = Get-Content -Raw -LiteralPath $log
    if ($text -match 'NullReferenceException|Service slot None30 is already used') { throw 'Unity log contains prohibited errors' }
    $report.status = 'PASS'
} catch {
    $report.status = 'FAIL'
    $report.error = $_.Exception.Message
    throw
} finally {
    if ($null -ne $child) {
        $owned = Get-CimInstance Win32_Process -Filter "ProcessId=$child"
        if ($owned -and $owned.Name -eq 'Citystate Metropolis.exe' -and $owned.CommandLine.Contains($log) -and $child -ne 3356 -and $child -notin @($primary.ProcessId)) {
            Stop-Process -Id $child
        } elseif ($owned) { $report.status = 'CHILD_OWNERSHIP_NOT_VERIFIED' }
    }
    foreach ($key in $keys) { [Environment]::SetEnvironmentVariable($key, $old[$key], 'Process') }
    $after = Get-ProtectedManifest
    $after | Set-Content -LiteralPath (Join-Path $OutputDirectory 'protected-after.txt') -Encoding UTF8
    $report.protectedUnchanged = !(Compare-Object $before $after)
    $report.praxisFileCount = @($before | Where-Object { $_ -like '*\Saves\Praxis\*' }).Count
    $report.primaryUnchanged = $true
    foreach ($p in $running) {
        $now = Get-Process -Id $p.Id -ErrorAction SilentlyContinue
        if (!$now -or $now.StartTime -ne $p.StartTime) { $report.primaryUnchanged = $false }
    }
    foreach ($p in $identities) {
        $now = Get-CimInstance Win32_Process -Filter "ProcessId=$($p.ProcessId)"
        if (!$now -or $now.CreationDate -ne $p.CreationDate -or $now.CommandLine -ne $p.CommandLine) { $report.primaryUnchanged = $false }
    }
    if (!$report.protectedUnchanged -or !$report.primaryUnchanged) { $report.status = 'SAFETY_VERIFICATION_FAILED' }
    $report | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'runner-results.json') -Encoding UTF8
    $report | ConvertTo-Json -Depth 12 | Write-Output
    if ($report.status -notin @('PASS','PRIMARY_GAME_RUNNING_SKIP')) { throw "E2E outcome: $($report.status)" }
}
