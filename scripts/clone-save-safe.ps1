<#
.SYNOPSIS
    Safely clones a Citystate Metropolis city save folder (default: Praxis -> Praxis_OptimalityTest)
    and rewrites every slot's MemoryPack SaveInfo.cityName so the cloned city never collides with
    or overwrites the live source city when loaded in-game.
#>
[CmdletBinding()]
param(
    [string]$SourceCity = "Praxis",
    [string]$TargetCity = "Praxis_OptimalityTest",
    [string]$SavesRoot = (Join-Path $env:USERPROFILE "AppData\LocalLow\Andy Sztark\Citystate Metropolis\Saves"),
    [switch]$Force
)
$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$renamerProj = Join-Path $repoRoot "tools\CsmSaveRenamer\CsmSaveRenamer.csproj"
$renamerExe = Join-Path $repoRoot "tools\CsmSaveRenamer\bin\Release\net8.0\CsmSaveRenamer.exe"
$sourceDir = Join-Path $SavesRoot $SourceCity
$targetDir = Join-Path $SavesRoot $TargetCity
if ([string]::IsNullOrWhiteSpace($SourceCity) -or [string]::IsNullOrWhiteSpace($TargetCity)) {
    throw "SourceCity and TargetCity must be non-empty."
}
$resolvedSource = [System.IO.Path]::GetFullPath($sourceDir)
$resolvedTarget = [System.IO.Path]::GetFullPath($targetDir)
if ($resolvedSource.TrimEnd('\') -ieq $resolvedTarget.TrimEnd('\')) {
    throw "Refusing to clone: source and target resolve to the exact same path ($resolvedSource)."
}
if (!(Test-Path -LiteralPath $sourceDir -PathType Container)) {
    throw "Source city directory not found: $sourceDir"
}
if (!(Test-Path -LiteralPath $renamerExe -PathType Leaf)) {
    Write-Host "[clone-save-safe] Building CsmSaveRenamer..."
    dotnet build $renamerProj -c Release -nr:false | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Failed to build CsmSaveRenamer." }
}
Write-Host "=== 1. BEFORE SHA-256 OF SOURCE SAVEINFO FILES ($SourceCity) ==="
$sourceSaveInfos = Get-ChildItem -LiteralPath $sourceDir -Filter "saveInfo.csm" -Recurse | Sort-Object FullName
if ($sourceSaveInfos.Count -eq 0) {
    throw "No saveInfo.csm files found under $sourceDir"
}
$beforeHashes = [ordered]@{}
foreach ($f in $sourceSaveInfos) {
    $rel = $f.FullName.Substring($sourceDir.Length).TrimStart('\')
    $h = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
    $beforeHashes[$rel] = $h
    Write-Host ("  BEFORE  {0,-45} {1}" -f $rel, $h)
}
Write-Host "=== 2. CLONING $SourceCity -> $TargetCity ==="
if (Test-Path -LiteralPath $targetDir) {
    if (-not $Force) {
        throw "Target city directory already exists: $targetDir (re-run with -Force to replace the clone)."
    }
    Write-Host "  Removing existing target clone directory: $targetDir"
    Remove-Item -LiteralPath $targetDir -Recurse -Force
}
$stagingDir = Join-Path $SavesRoot (".staging_" + $TargetCity + "_" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
try {
    New-Item -ItemType Directory -Force -Path $stagingDir | Out-Null
    $rc = Start-Process -FilePath "robocopy.exe" -ArgumentList @("`"$sourceDir`"", "`"$stagingDir`"", "/E", "/R:2", "/W:1", "/NFL", "/NDL", "/NP", "/NJH", "/NJS") -Wait -PassThru -NoNewWindow
    if ($rc.ExitCode -ge 8) {
        throw "robocopy failed with exit code $($rc.ExitCode)"
    }
    Write-Host "=== 3. REWRITING SaveInfo.cityName -> '$TargetCity' IN STAGED CLONE ==="
    $stagedSaveInfos = Get-ChildItem -LiteralPath $stagingDir -Filter "saveInfo.csm" -Recurse | Sort-Object FullName
    if ($stagedSaveInfos.Count -ne $sourceSaveInfos.Count) {
        throw "Slot count mismatch: source=$($sourceSaveInfos.Count), staged=$($stagedSaveInfos.Count)"
    }
    foreach ($f in $stagedSaveInfos) {
        & $renamerExe --rename $f.FullName $TargetCity
        if ($LASTEXITCODE -ne 0) {
            throw "CsmSaveRenamer --rename failed on $($f.FullName) with exit code $LASTEXITCODE"
        }
    }
    Move-Item -LiteralPath $stagingDir -Destination $targetDir
} catch {
    if (Test-Path -LiteralPath $stagingDir) {
        Remove-Item -LiteralPath $stagingDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    throw
}
Write-Host "=== 4. VERIFYING CLONED SAVEINFO READBACK ($TargetCity) ==="
$targetSaveInfos = Get-ChildItem -LiteralPath $targetDir -Filter "saveInfo.csm" -Recurse | Sort-Object FullName
foreach ($f in $targetSaveInfos) {
    $out = & $renamerExe --verify-roundtrip $f.FullName
    if ($LASTEXITCODE -ne 0) {
        throw "Readback verify failed on $($f.FullName)"
    }
    Write-Host "  $out"
    if ($out -notmatch ("cityName='" + [regex]::Escape($TargetCity) + "'")) {
        throw "Readback cityName mismatch on $($f.FullName): $out"
    }
}
Write-Host "=== 5. AFTER SHA-256 OF LIVE SOURCE SAVEINFO FILES ($SourceCity) ==="
$afterSaveInfos = Get-ChildItem -LiteralPath $sourceDir -Filter "saveInfo.csm" -Recurse | Sort-Object FullName
$allMatched = $true
foreach ($f in $afterSaveInfos) {
    $rel = $f.FullName.Substring($sourceDir.Length).TrimStart('\')
    $h = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
    $matched = ($beforeHashes.Contains($rel) -and $beforeHashes[$rel] -eq $h)
    $status = if ($matched) { "UNCHANGED" } else { "CHANGED" }
    if (-not $matched) { $allMatched = $false }
    Write-Host ("  AFTER   {0,-45} {1} [{2}]" -f $rel, $h, $status)
}
if (-not $allMatched -or ($afterSaveInfos.Count -ne $beforeHashes.Count)) {
    throw "Source '$SourceCity' SHA-256 verification detected a difference (e.g. live game autosave occurred during clone). Verify source integrity!"
}
Write-Host ""
Write-Host "SUCCESS: Cloned '$SourceCity' -> '$TargetCity' ($($targetSaveInfos.Count) slots renamed & verified; live '$SourceCity' 100% UNTOUCHED)."
