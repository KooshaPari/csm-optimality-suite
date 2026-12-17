<#
.SYNOPSIS
    Transactionally deploys all 11 active owned CSM Optimality Suite mods (3 code mods + 8 clean-room asset/style packs)
    into Citystate Metropolis\Mods with pre-swap backup, forbidden-DLL hygiene enforcement, SHA-256 manifest
    (.deploy-manifest.json), and -Rollback support. Retires the 5 superseded floating-panel code mods plus
    csm.civismetropolis if present. Never modifies Mods\disabled.txt, Mods\civis.metropolis, or any Workshop / third-party mods.
#>
[CmdletBinding()]
param(
    [string]$ModsRoot = (Join-Path $env:USERPROFILE "AppData\LocalLow\Andy Sztark\Citystate Metropolis\Mods"),
    [string]$BackupRoot = (Join-Path $env:USERPROFILE "AppData\LocalLow\Andy Sztark\Citystate Metropolis\.csm-optimality-backups"),
    [switch]$SkipBuild,
    [switch]$Rollback
)
$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$manifestPath = Join-Path $ModsRoot ".deploy-manifest.json"
$disabledPath = Join-Path $ModsRoot "disabled.txt"
function Get-OptionalFileSha256([string]$Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    }
    return $null
}
$disabledBefore = Get-OptionalFileSha256 $disabledPath
if ($Rollback) {
    if (!(Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
        throw "No deploy manifest found at $manifestPath ΓÇö nothing to roll back."
    }
    $manifest = Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json
    Write-Host "=== ROLLING BACK CSM OPTIMALITY SUITE DEPLOYMENT ($($manifest.deployedAtUtc)) ==="
    foreach ($m in $manifest.mods) {
        $targetDir = Join-Path $ModsRoot $m.folder
        if (Test-Path -LiteralPath $targetDir) {
            Remove-Item -LiteralPath $targetDir -Recurse -Force
        }
        if ($m.existedBefore) {
            $backupModDir = Join-Path $manifest.backupDir $m.folder
            if (!(Test-Path -LiteralPath $backupModDir -PathType Container)) {
                throw "Expected backup folder missing during rollback: $backupModDir"
            }
            Copy-Item -LiteralPath $backupModDir -Destination $targetDir -Recurse -Force
            Write-Host "  RESTORED: $($m.folder) (from $($manifest.backupDir))"
        } else {
            Write-Host "  REMOVED:  $($m.folder) (did not exist prior to deploy)"
        }
    }
    Remove-Item -LiteralPath $manifestPath -Force
    $disabledAfter = Get-OptionalFileSha256 $disabledPath
    if ($disabledBefore -ne $disabledAfter) {
        throw "SAFETY VIOLATION: disabled.txt SHA-256 changed during rollback!"
    }
    Write-Host "ROLLBACK COMPLETE. disabled.txt untouched ($disabledAfter)."
    exit 0
}
if (-not $SkipBuild) {
    Write-Host "=== BUILDING CsmOptimalitySuite.sln (Release) ==="
    dotnet build (Join-Path $repoRoot "CsmOptimalitySuite.sln") -c Release -nr:false | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Solution build failed with exit code $LASTEXITCODE"
    }
}
if (!(Test-Path -LiteralPath $ModsRoot -PathType Container)) {
    New-Item -ItemType Directory -Force -Path $ModsRoot | Out-Null
}
New-Item -ItemType Directory -Force -Path $BackupRoot | Out-Null
$stamp = (Get-Date).ToUniversalTime().ToString("yyyyMMdd-HHmmss") + "-" + [Guid]::NewGuid().ToString("N").Substring(0, 6)
$stagingRoot = Join-Path $BackupRoot ("staging-" + $stamp)
$backupDir = Join-Path $BackupRoot ("backup-" + $stamp)
New-Item -ItemType Directory -Force -Path $stagingRoot | Out-Null
New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
$codeMods = @(
    @{ Folder = "csm.logisticsmobility"; Project = "Csm.LogisticsMobility.Mod"; EntryDll = "CsmLogisticsMobilityMod.dll"; ExtraLibs = @(); ExtraData = @() },
    @{ Folder = "csm.statecraftpulse";   Project = "Csm.StatecraftPulse.Mod";   EntryDll = "CsmStatecraftPulseMod.dll";   ExtraLibs = @(); ExtraData = @() },
    @{ Folder = "csm.livingblocks";      Project = "Csm.LivingBlocks.Mod";      EntryDll = "CsmLivingBlocksMod.dll";      ExtraLibs = @(); ExtraData = @() }
    # NOTE: csm.civismetropolis is intentionally excluded; Mods\civis.metropolis is owned by its dedicated agent.
    # Superseded floating-panel code mods (csm.statecraft, csm.civicpulse, csm.realeconomy,
    # csm.signalcontrol, csm.dynamicworld) are fused into csm.statecraftpulse / csm.logisticsmobility
    # and are explicitly retired below.
)
$assetPacks = @(
    "csm.civic.landmarks",
    "csm.pack.northamerica",
    "csm.pack.europe",
    "csm.pack.eastasia",
    "csm.pack.defense"
)
$buildingStyles = @(
    "csm.style.american",
    "csm.style.european",
    "csm.style.eastasian"
)
$forbiddenDllPatterns = @("0Harmony.dll", "Newtonsoft.Json.dll", "Assembly-CSharp*.dll", "UnityEngine*.dll", "Unity.*.dll", "MemoryPack.dll")
$allModFolders = @(
    "csm.logisticsmobility",
    "csm.statecraftpulse",
    "csm.livingblocks",
    "csm.civic.landmarks",
    "csm.pack.northamerica",
    "csm.pack.europe",
    "csm.pack.eastasia",
    "csm.pack.defense",
    "csm.style.american",
    "csm.style.european",
    "csm.style.eastasian"
)
# Superseded floating-panel mods. csm.civismetropolis is retired only if a stray folder exists;
# the protected Mods\civis.metropolis folder is NEVER touched by this script.
$retiredFolders = @(
    "csm.realeconomy",
    "csm.signalcontrol",
    "csm.statecraft",
    "csm.civicpulse",
    "csm.dynamicworld",
    "csm.civismetropolis"
)
Write-Host "=== STAGING ALL $($allModFolders.Count) ACTIVE OWNED MODS (3 CODE + 8 ASSET/STYLE PACKS) ==="
try {
    foreach ($spec in $codeMods) {
        $binDir = Join-Path $repoRoot ("src\" + $spec.Project + "\bin\Release\netstandard2.1")
        $stageDir = Join-Path $stagingRoot $spec.Folder
        $stageLibDir = Join-Path $stageDir "lib"
        New-Item -ItemType Directory -Force -Path $stageLibDir | Out-Null
        $entrySrc = Join-Path $binDir $spec.EntryDll
        $modJsonSrc = Join-Path $binDir "mod.json"
        if (!(Test-Path -LiteralPath $entrySrc -PathType Leaf)) { throw "Missing built DLL: $entrySrc" }
        if (!(Test-Path -LiteralPath $modJsonSrc -PathType Leaf)) { throw "Missing mod.json: $modJsonSrc" }
        Copy-Item -LiteralPath $entrySrc -Destination (Join-Path $stageDir $spec.EntryDll) -Force
        Copy-Item -LiteralPath $modJsonSrc -Destination (Join-Path $stageDir "mod.json") -Force
        $previewSrc = Join-Path $repoRoot (Join-Path "src" (Join-Path $spec.Project "preview.png"))
        if (!(Test-Path -LiteralPath $previewSrc -PathType Leaf)) { throw "Missing preview.png: $previewSrc" }
        Copy-Item -LiteralPath $previewSrc -Destination (Join-Path $stageDir "preview.png") -Force
        $libs = @("Csm.Optimality.Core.dll", "Csm.Optimality.Shared.dll") + $spec.ExtraLibs
        foreach ($lib in $libs) {
            $libSrc = Join-Path $binDir $lib
            if (!(Test-Path -LiteralPath $libSrc -PathType Leaf)) { throw "Missing helper DLL: $libSrc" }
            Copy-Item -LiteralPath $libSrc -Destination (Join-Path $stageLibDir $lib) -Force
        }
        foreach ($relData in $spec.ExtraData) {
            $dataSrc = Join-Path $binDir $relData
            if (!(Test-Path -LiteralPath $dataSrc -PathType Leaf)) { throw "Missing data asset: $dataSrc" }
            $dataDst = Join-Path $stageDir $relData
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dataDst) | Out-Null
            Copy-Item -LiteralPath $dataSrc -Destination $dataDst -Force
        }
    }
    # Stage 5 Asset Packs (34 clean-room props) + 3 Procedural Building Styles
    foreach ($packFolder in ($assetPacks + $buildingStyles)) {
        $packSrc = Join-Path $repoRoot ("assets\" + $packFolder)
        $packStage = Join-Path $stagingRoot $packFolder
        if (!(Test-Path -LiteralPath $packSrc -PathType Container)) { throw "Missing Mod 7 assets folder: $packSrc" }
        New-Item -ItemType Directory -Force -Path $packStage | Out-Null
        Get-ChildItem -LiteralPath $packSrc -Recurse -File | ForEach-Object {
            $rel = $_.FullName.Substring($packSrc.Length).TrimStart('\')
            if ($rel -like "Source\Scripts\*" -or $rel -like "scripts\*" -or $_.Extension -eq ".py" -or $_.Name -eq "build-report.json" -or $rel -like "*__pycache__*") { return }
            $dst = Join-Path $packStage $rel
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dst) | Out-Null
            Copy-Item -LiteralPath $_.FullName -Destination $dst -Force
        }
    }
    # Hygiene check across entire staging tree
    $stagedFiles = Get-ChildItem -LiteralPath $stagingRoot -Recurse -File
    foreach ($f in $stagedFiles) {
        foreach ($pat in $forbiddenDllPatterns) {
            if ($f.Name -like $pat) {
                throw "HYGIENE FAILURE: Forbidden DLL staged at $($f.FullName)"
            }
        }
    }
    Write-Host "=== BACKING UP PRE-EXISTING MANAGED MOD FOLDERS ==="
    $existedMap = @{}
    foreach ($folder in $allModFolders) {
        $liveDir = Join-Path $ModsRoot $folder
        if (Test-Path -LiteralPath $liveDir -PathType Container) {
            $existedMap[$folder] = $true
            Copy-Item -LiteralPath $liveDir -Destination (Join-Path $backupDir $folder) -Recurse -Force
            Write-Host "  BACKED UP: $folder"
        } else {
            $existedMap[$folder] = $false
        }
    }
    # Retire superseded floating-panel mods; back them up before removal.
    # Mods\civis.metropolis is deliberately excluded from retirement (dedicated agent owns it).
    foreach ($retired in $retiredFolders) {
        $retiredDir = Join-Path $ModsRoot $retired
        if (Test-Path -LiteralPath $retiredDir -PathType Container) {
            Copy-Item -LiteralPath $retiredDir -Destination (Join-Path $backupDir $retired) -Recurse -Force
            Remove-Item -LiteralPath $retiredDir -Recurse -Force
            Write-Host "  RETIRED:  $retired (backed up & removed)"
        }
    }
    Write-Host "=== TRANSACTIONAL SWAP INTO $ModsRoot ==="
    $swapped = New-Object System.Collections.Generic.List[string]
    try {
        foreach ($folder in $allModFolders) {
            $liveDir = Join-Path $ModsRoot $folder
            $stagedDir = Join-Path $stagingRoot $folder
            if (Test-Path -LiteralPath $liveDir) {
                Remove-Item -LiteralPath $liveDir -Recurse -Force
            }
            Move-Item -LiteralPath $stagedDir -Destination $liveDir
            $swapped.Add($folder) | Out-Null
            Write-Host "  DEPLOYED: $folder"
        }
    } catch {
        Write-Warning "Swap failed ($($_.Exception.Message)); rolling back swapped folders..."
        foreach ($folder in $swapped) {
            $liveDir = Join-Path $ModsRoot $folder
            if (Test-Path -LiteralPath $liveDir) {
                Remove-Item -LiteralPath $liveDir -Recurse -Force -ErrorAction SilentlyContinue
            }
            if ($existedMap[$folder]) {
                Copy-Item -LiteralPath (Join-Path $backupDir $folder) -Destination $liveDir -Recurse -Force
            }
        }
        throw
    }
    $disabledAfter = Get-OptionalFileSha256 $disabledPath
    if ($disabledBefore -ne $disabledAfter) {
        throw "SAFETY VIOLATION: disabled.txt SHA-256 changed during deploy!"
    }
    Write-Host "=== WRITING SHA-256 DEPLOY MANIFEST ==="
    $repoCommit = ""
    try {
        $repoCommit = (git -C $repoRoot rev-parse HEAD 2>$null).Trim()
    } catch { }
    $manifestMods = @()
    $totalFiles = 0
    foreach ($folder in $allModFolders) {
        $liveDir = Join-Path $ModsRoot $folder
        $modJson = Get-Content -Raw -LiteralPath (Join-Path $liveDir "mod.json") | ConvertFrom-Json
        $files = @()
        Get-ChildItem -LiteralPath $liveDir -Recurse -File | Sort-Object FullName | ForEach-Object {
            $rel = $_.FullName.Substring($liveDir.Length).TrimStart('\')
            $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
            $files += [ordered]@{
                relativePath = $rel
                bytes        = $_.Length
                sha256       = $hash
            }
            $totalFiles++
        }
        $manifestMods += [ordered]@{
            folder        = $folder
            id            = $modJson.id
            title         = $modJson.title
            version       = $modJson.version
            existedBefore = [bool]$existedMap[$folder]
            fileCount     = $files.Count
            files         = $files
        }
    }
    $manifestObj = [ordered]@{
        schemaVersion           = 1
        deployedAtUtc           = (Get-Date).ToUniversalTime().ToString("o")
        repoCommit              = $repoCommit
        modsRoot                = $ModsRoot
        backupDir               = $backupDir
        disabledTxtSha256Before = $disabledBefore
        disabledTxtSha256After  = $disabledAfter
        modCount                = $manifestMods.Count
        totalFileCount          = $totalFiles
        mods                    = $manifestMods
    }
    $manifestObj | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    Write-Host ""
    Write-Host "SUCCESS: Deployed $($manifestMods.Count) mods ($totalFiles files) to $ModsRoot"
    Write-Host "Manifest: $manifestPath"
    Write-Host "Backup:   $backupDir"
    Write-Host "disabled.txt SHA-256 unchanged: $disabledAfter"
} finally {
    if (Test-Path -LiteralPath $stagingRoot) {
        Remove-Item -LiteralPath $stagingRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
