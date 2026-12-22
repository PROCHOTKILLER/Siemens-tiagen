<#
.SYNOPSIS
    End-to-end smoke test suite against a live TIA Portal installation (V17-V20).
    Runs: doctor -> schema -> plan -> compile-lad -> build -> topology -> export -> apply (--dry-run + live) -> export -> diff.
#>
param(
    [int]$TiaVersion = 17,
    [string]$ExePath = ".\src\TiaGen.Cli\bin\Release\net48\tiagen.exe"
)

$ErrorActionPreference = "Stop"

function Invoke-Step {
    param([string]$Title, [scriptblock]$Action)
    Write-Host "`n=== $Title ===" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "Step '$Title' failed with exit code $LASTEXITCODE."
    }
}

if (-not (Test-Path $ExePath)) {
    throw "tiagen.exe not found at '$ExePath'. Run 'dotnet build TiaGen.sln -c Release' first."
}

$work = Join-Path $PWD ".tiagen\e2e-smoke"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Path $work | Out-Null

Invoke-Step "1/9 Version & Doctor (V$TiaVersion)" {
    & $ExePath --version
    & $ExePath doctor --tia $TiaVersion
}

Invoke-Step "2/9 Export JSON Schemas" {
    & $ExePath schema --kind all -o (Join-Path $work "schemas")
}

# Prepare version-matched manifest copy (supports V17, V18, V19, V20)
$manifestPath = ".\examples\multi-plc-hmi-manifest.json"
if ($TiaVersion -ne 17) {
    $manifestCopy = Join-Path $work "multi-plc-hmi-v$TiaVersion.json"
    $mObj = Get-Content $manifestPath -Raw | ConvertFrom-Json
    $mObj.tia.majorVersion = $TiaVersion
    $mObj.plcs[0].sources[0].file = (Resolve-Path ".\examples\lad-v07-extended.lad.json").Path
    $mObj | ConvertTo-Json -Depth 16 | Set-Content -Path $manifestCopy -Encoding UTF8
    $manifestPath = $manifestCopy
}

Invoke-Step "3/9 Offline Plan & LAD Compile" {
    & $ExePath plan $manifestPath
    & $ExePath compile-lad ".\examples\lad-v07-extended.lad.json" -o (Join-Path $work "FB_ExtendedLadDemo.xml") --tia $TiaVersion
}

Invoke-Step "4/9 Build Multi-PLC + HMI Demo" {
    & $ExePath build $manifestPath --tia $TiaVersion
}

$proj = "D:\TiaBuilds\MultiPlcHmiDemo\MultiPlcHmiDemo\MultiPlcHmiDemo.ap$TiaVersion"

Invoke-Step "5/9 Topology Tree" {
    & $ExePath topology $proj --depth tree
}

$beforeDir = Join-Path $work "before"
$afterDir  = Join-Path $work "after"

Invoke-Step "6/9 Export BEFORE Patch" {
    & $ExePath export $proj -o $beforeDir --device PLC_Master --plc-tags --program-blocks --format ai
}

Invoke-Step "7/9 Apply Dry-Run + Live Patch (with .zap backup)" {
    & $ExePath apply $proj --patch ".\examples\apply-patch-example.json" --dry-run
    & $ExePath apply $proj --patch ".\examples\apply-patch-example.json" --timeout 300
}

Invoke-Step "8/9 Export AFTER Patch" {
    & $ExePath export $proj -o $afterDir --device PLC_Master --plc-tags --program-blocks --format ai
}

Invoke-Step "9/9 Offline Semantic Diff" {
    $md = Join-Path $work "diff-report.md"
    & $ExePath diff $beforeDir $afterDir -o $md
    Get-Content $md
}

Write-Host "`n[E2E SMOKE PASSED] All 9 stages succeeded on TIA Portal V$TiaVersion." -ForegroundColor Green
