<#
.SYNOPSIS
    Runs official "Citystate Metropolis.exe" -modcheck interactively (no -batchmode) via a
    one-shot Interactive Windows Scheduled Task so Unity initializes DX11/RTX cleanly even from SSH.
    Deletes prior reports/logs before each run and reports exact exit codes and build-report.json verdicts.
    Default/known list is the 17 active owned mods; pass -Mods to run one at a time (serialized).
#>
[CmdletBinding()]
param(
    [string[]]$Mods = @(
        "csm.logisticsmobility",
        "csm.statecraftpulse",
        "csm.livingblocks",
        "csm.civic.landmarks",
        "csm.pack.northamerica",
        "csm.pack.europe",
        "csm.pack.eastasia",
        "csm.pack.defense",
        "csm.pack.industry",
        "csm.pack.era_ancient",
        "csm.pack.era_industrial",
        "csm.style.american",
        "csm.style.european",
        "csm.style.eastasian",
        "csm.style.era_medieval",
        "csm.style.era_industrial",
        "csm.style.era_midcentury"
    ),
    [string]$ModsRoot = (Join-Path $env:USERPROFILE "AppData\LocalLow\Andy Sztark\Citystate Metropolis\Mods"),
    [string]$OutDir = "C:\Users\koosh\CodeProjects\temp\csm-modcheck-verify",
    [string]$CsmExe = "C:\Program Files (x86)\Steam\steamapps\common\Citystate Metropolis\Citystate Metropolis.exe",
    [int]$TimeoutSeconds = 150
)
$ErrorActionPreference = "Stop"
if (!(Test-Path -LiteralPath $CsmExe -PathType Leaf)) {
    throw "Citystate Metropolis.exe not found at $CsmExe"
}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$summary = @()
$anyFailed = $false
foreach ($mod in $Mods) {
    $modFolder = Join-Path $ModsRoot $mod
    if (!(Test-Path -LiteralPath $modFolder -PathType Container)) {
        throw "Deployed mod folder not found: $modFolder"
    }
    $reportPath = Join-Path $OutDir ("report-" + $mod + ".json")
    $logPath = Join-Path $OutDir ("player-" + $mod + ".log")
    $exitFile = Join-Path $OutDir ("exit-" + $mod + ".txt")
    $errFile = Join-Path $OutDir ("err-" + $mod + ".txt")
    $innerScript = Join-Path $OutDir ("exec-" + $mod + ".ps1")
    Remove-Item -ErrorAction SilentlyContinue $reportPath, $logPath, $exitFile, $errFile, $innerScript
    $argLine = "-screen-fullscreen 0 -screen-width 800 -screen-height 600 -logFile `"$logPath`" -modcheck `"$modFolder`" -modreport `"$reportPath`""
    $lines = @(
        "try {",
        "    `$p = Start-Process -FilePath '$CsmExe' -ArgumentList '$argLine' -Wait -PassThru",
        "    Set-Content -Path '$exitFile' -Value `$p.ExitCode",
        "} catch {",
        "    Set-Content -Path '$errFile' -Value (`$_ | Out-String)",
        "    Set-Content -Path '$exitFile' -Value 99",
        "}"
    )
    Set-Content -Path $innerScript -Value ($lines -join "`r`n") -Encoding UTF8
    $taskName = "CSM_Optimality_ModCheck_Once"
    $action = New-ScheduledTaskAction -Execute "powershell.exe" -Argument "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$innerScript`""
    $principal = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Limited
    Register-ScheduledTask -TaskName $taskName -Action $action -Principal $principal -Force | Out-Null
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    Start-ScheduledTask -TaskName $taskName
    $elapsed = 0
    while ($elapsed -lt $TimeoutSeconds) {
        if (Test-Path -LiteralPath $exitFile) { break }
        Start-Sleep -Seconds 1
        $elapsed++
    }
    $sw.Stop()
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
    $exitCode = 124
    if (Test-Path -LiteralPath $exitFile) {
        $exitCode = [int](Get-Content -Raw -LiteralPath $exitFile).Trim()
    }
    $ok = $false
    $mode = ""
    $gameVersion = ""
    $errMsg = ""
    $warnCount = 0
    $itemCount = 0
    $rawReport = ""
    if (Test-Path -LiteralPath $reportPath) {
        $rawReport = Get-Content -Raw -LiteralPath $reportPath
        try {
            $rep = $rawReport | ConvertFrom-Json
            $ok = [bool]$rep.ok
            $mode = [string]$rep.mode
            $gameVersion = [string]$rep.gameVersion
            $errMsg = [string]$rep.error
            if ($rep.warnings) { $warnCount = $rep.warnings.Count }
            if ($rep.items) { $itemCount = $rep.items.Count }
        } catch {
            $errMsg = "Invalid JSON report: $($_.Exception.Message)"
        }
    } else {
        $errMsg = "build-report.json missing"
    }
    $passed = ($exitCode -eq 0 -and $ok)
    if (-not $passed) { $anyFailed = $true }
    $row = [ordered]@{
        mod         = $mod
        exitCode    = $exitCode
        ok          = $ok
        mode        = $mode
        gameVersion = $gameVersion
        items       = $itemCount
        warnings    = $warnCount
        error       = $errMsg
        durationSec = [math]::Round($sw.Elapsed.TotalSeconds, 1)
        reportPath  = $reportPath
        logPath     = $logPath
    }
    $summary += $row
    $tag = if ($passed) { "PASS" } else { "FAIL" }; Write-Host ("[{0}] {1,-22} exit={2} ok={3} items={4} warns={5} time={6}s err='{7}'" -f $tag, $mod, $exitCode, $ok, $itemCount, $warnCount, $row.durationSec, $errMsg)
    if (-not $passed) {
        if ($rawReport) { Write-Host "  REPORT: $rawReport" }
        if (Test-Path -LiteralPath $errFile) { Write-Host ("  INNER_ERR: " + (Get-Content -Raw -LiteralPath $errFile)) }
    }
}
$summaryPath = Join-Path $OutDir "modcheck-summary.json"
$summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $summaryPath -Encoding UTF8
Write-Host ""
Write-Host "Summary written to: $summaryPath"
if ($anyFailed) { exit 1 } else { exit 0 }
