#Requires -Version 5.1

<#
.SYNOPSIS
    End-to-end smoke test against a live TIA Portal installation (V17-V20).

.DESCRIPTION
    Every step is recorded separately and the script goes on after a failure, so one run
    returns the complete picture. Everything is written to a new folder below .tiagen\smoke:
      logs\        one log per tiagen.exe call
      summary.json step, status, exit code and duration
      export\      what TIA Portal actually imported
      projects\    generated TIA projects (stay on this machine)
    The final ZIP holds logs, summary and exports only. The user name, the computer name and
    the local paths are masked in it.

    Exit code: 0 = every step passed, 1 = at least one step failed or was skipped.

.PARAMETER TiaVersion
    TIA Portal major version, 17-20.

.PARAMETER ExePath
    tiagen.exe to test. Default: Release build output of this repository.

.PARAMETER WorkRoot
    Parent of the run folder. Use a short path if TIA Portal reports a path length error.

.PARAMETER OfflineOnly
    Run only the steps that do not start TIA Portal.

.PARAMETER IgnoreDoctor
    Run the live steps even if 'tiagen doctor' reports a problem.

.PARAMETER Only
    All (default) or Zone. Zone leaves out the live steps of the base project and runs only the
    demo-heating-zone variants and the rebuild from an export. Use it to repeat a run after a fix; run All before a release.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\scripts\e2e-smoke.ps1 -TiaVersion 17
#>
[CmdletBinding()]
param(
    [ValidateRange(17, 20)]
    [int]$TiaVersion = 17,
    [string]$ExePath,
    [string]$WorkRoot,
    [switch]$OfflineOnly,
    [switch]$IgnoreDoctor,
    [ValidateSet('All', 'Zone')]
    [string]$Only = 'All'
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $ExePath) { $ExePath = Join-Path $repoRoot 'src\TiaGen.Cli\bin\Release\net48\tiagen.exe' }
if (-not $WorkRoot) { $WorkRoot = Join-Path $repoRoot '.tiagen\smoke' }
if (-not (Test-Path -LiteralPath $ExePath)) {
    throw "tiagen.exe not found at '$ExePath'. Run 'dotnet build TiaGen.sln -c Release' first."
}
$ExePath = (Resolve-Path -LiteralPath $ExePath).ProviderPath

# An outdated binary would silently test the previous release.
[xml]$props = Get-Content -LiteralPath (Join-Path $repoRoot 'Directory.Build.props') -Raw -Encoding UTF8
$expectedVersion = $props.SelectSingleNode('//Version').InnerText.Trim()
$actualVersion = ((& $ExePath --version) -join ' ').Trim()
if ($actualVersion -notmatch ('(^|\s|v)' + [regex]::Escape($expectedVersion) + '(\s|$)')) {
    throw "'$ExePath' reports '$actualVersion', but the sources are $expectedVersion. Rebuild before testing."
}

$runDir = Join-Path $WorkRoot (Get-Date -Format 'yyyyMMdd-HHmmss')
$logDir = Join-Path $runDir 'logs'
$exportDir = Join-Path $runDir 'export'
$projectsDir = Join-Path $runDir 'projects'
$logDir, $exportDir, $projectsDir | ForEach-Object { $null = New-Item -ItemType Directory -Path $_ -Force }
$runDir = (Resolve-Path -LiteralPath $runDir).ProviderPath
$logDir = Join-Path $runDir 'logs'
$exportDir = Join-Path $runDir 'export'
$projectsDir = Join-Path $runDir 'projects'

$utf8 = New-Object System.Text.UTF8Encoding($false)
$steps = New-Object System.Collections.Generic.List[object]

function Add-StepResult {
    param([string]$Name, [string]$Status, $ExitCode, [double]$Seconds, [string]$Log)
    $number = $steps.Count + 1
    $steps.Add([pscustomobject]@{
        Step = $number; Name = $Name; Status = $Status; ExitCode = $ExitCode
        Seconds = [math]::Round($Seconds, 1); Log = $Log
    })
    $color = switch ($Status) { 'PASS' { 'Green' } 'FAIL' { 'Red' } default { 'Yellow' } }
    Write-Host ("[{0}] {1:00} {2} (exit {3}, {4:N1} s)" -f $Status, $number, $Name, $ExitCode, $Seconds) -ForegroundColor $color
}

function Skip-Step {
    param([string]$Name)
    Add-StepResult -Name $Name -Status 'SKIP' -ExitCode $null -Seconds 0 -Log $null
}

function Get-SiemensProcess {
    param([string]$Name)
    @(Get-Process -Name $Name -ErrorAction SilentlyContinue)
}

# TIA Portal can outlive tiagen.exe. Waits only for processes started by the step, never stops one
# and returns those that are still running.
function Wait-SiemensExit {
    param([string]$Name, [int[]]$KnownIds, [int]$TimeoutSeconds = 60)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ($true) {
        $running = @(Get-SiemensProcess $Name | Where-Object { $KnownIds -notcontains $_.Id })
        if ($running.Count -eq 0) { return }
        if ((Get-Date) -ge $deadline) {
            Write-Host "    Still running after $TimeoutSeconds s: $(@($running | ForEach-Object { $_.ProcessName } | Sort-Object -Unique) -join ', ')" -ForegroundColor Yellow
            return $running
        }
        Start-Sleep -Seconds 1
    }
}

# After a failed import the next build has crashed while creating its project. The cause is unknown,
# so the log records what the failed step left behind and what Windows reported.
function Add-CrashContext {
    param([string]$LogPath, [datetime]$Since, [int[]]$KnownIds)
    $lines = @('', '--- Siemens processes started by this step and still running ---')
    $lines += @(Get-SiemensProcess 'Siemens.Automation*' | Where-Object { $KnownIds -notcontains $_.Id } |
        ForEach-Object { "$($_.ProcessName) ($($_.Id))" })

    $left = @(Wait-SiemensExit -Name 'Siemens.Automation*' -KnownIds $KnownIds)
    $lines += @('', '--- the same after waiting ---')
    $lines += @($left | ForEach-Object { "$($_.ProcessName) ($($_.Id))" })

    $lines += @('', '--- Windows application errors ---')
    try {
        $lines += @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 1, 2; StartTime = $Since } -MaxEvents 50 -ErrorAction Stop |
            Where-Object { "$($_.ProviderName) $($_.Message)" -match 'Siemens|tiagen' } | Select-Object -First 10 |
            ForEach-Object { "[$($_.TimeCreated.ToString('HH:mm:ss'))] $($_.ProviderName) $($_.Id): $($_.Message)" })
    }
    catch { $lines += "$($_.Exception.Message)" }
    [System.IO.File]::AppendAllText($LogPath, [Environment]::NewLine + ($lines -join [Environment]::NewLine), $utf8)
}

# Runs tiagen.exe once, logs it and returns Passed plus the parsed JSON result (if any).
function Invoke-TiaGen {
    param([string]$Name, [string[]]$Arguments)

    Write-Host "... $Name" -ForegroundColor Cyan
    $logName = '{0:00}-{1}.log' -f ($steps.Count + 1), ($Name -replace '[^A-Za-z0-9]+', '-').Trim('-').ToLowerInvariant()
    $stdout = New-Object System.Collections.Generic.List[string]
    $stderr = New-Object System.Collections.Generic.List[string]
    $knownIds = @(Get-SiemensProcess 'Siemens.Automation*' | ForEach-Object { $_.Id })
    $started = Get-Date
    $watch = [System.Diagnostics.Stopwatch]::StartNew()

    # Windows PowerShell turns redirected native stderr into a terminating error under 'Stop'.
    $ErrorActionPreference = 'Continue'
    & $ExePath @Arguments 2>&1 | ForEach-Object {
        if ($_ -is [System.Management.Automation.ErrorRecord]) { $stderr.Add("$_") } else { $stdout.Add("$_") }
    }
    $exitCode = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    $watch.Stop()

    $text = $stdout -join [Environment]::NewLine
    $log = @("> tiagen $($Arguments -join ' ')", "exit code: $exitCode", '', $text)
    if ($stderr.Count -gt 0) { $log += @('', '--- stderr ---') + $stderr.ToArray() }
    [System.IO.File]::WriteAllText((Join-Path $logDir $logName), ($log -join [Environment]::NewLine), $utf8)

    $json = $null
    if ($Arguments -contains '--json') {
        try { $json = $text | ConvertFrom-Json } catch { Write-Host "    Output is not valid JSON: $logName" -ForegroundColor Yellow }
    }

    $passed = $exitCode -eq 0
    $status = if ($passed) { 'PASS' } else { 'FAIL' }
    Add-StepResult -Name $Name -Status $status -ExitCode $exitCode -Seconds $watch.Elapsed.TotalSeconds -Log $logName
    if (-not $passed -and $json) {
        @($json.Diagnostics) | Where-Object { $_ } | Select-Object -First 5 |
            ForEach-Object {
                Write-Host "    $($_.Code): $($_.Message)" -ForegroundColor Red
                # The message often names only the failed call; the reason is in the details.
                @($_.Details) | Where-Object { $_ } | Select-Object -First 3 |
                    ForEach-Object { Write-Host "        $_" -ForegroundColor Red }
            }
        if ($json.Compiler) {
            @($json.Compiler.Messages) | Where-Object { $_ -and $_.State -eq 'Error' -and $_.Description } | Select-Object -First 5 |
                ForEach-Object { Write-Host "    $($_.Path): $($_.Description)" -ForegroundColor Red }
        }
    }
    elseif ($json) {
        @($json.Diagnostics) | Where-Object { $_ -and $_.Severity -eq 'Warning' } | Select-Object -First 5 |
            ForEach-Object { Write-Host "    $($_.Code): $($_.Message)" -ForegroundColor Yellow }
    }
    $null = Wait-SiemensExit -Name 'Siemens.Automation.Portal' -KnownIds $knownIds
    if (-not $passed -and $Arguments[0] -eq 'build') {
        Add-CrashContext -LogPath (Join-Path $logDir $logName) -Since $started -KnownIds $knownIds
    }
    [pscustomobject]@{ Passed = $passed; Json = $json }
}

# A fatal error closes TIA Portal, so only a new process can tell a one-off crash from a repeatable one.
# A rejected import is not a crash: the same XML fails again.
function Invoke-Build {
    param([string]$Name, [string]$Manifest)
    $arguments = @('build', $Manifest, '--tia', "$TiaVersion", '--json')
    $result = Invoke-TiaGen $Name $arguments
    $crashes = @()
    if ($result.Json) {
        $crashes = @($result.Json.Diagnostics | Where-Object {
            $_ -and 'TIA_FATAL_001', 'TIA_OBJ_DISPOSED' -contains $_.Code -and $_.Message -notmatch "method 'Import'"
        })
    }
    if ($crashes.Count -gt 0) {
        $result = Invoke-TiaGen "$Name retry" $arguments
    }
    $result
}

function Read-Json {
    param([string]$Path)
    Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
}

# Saves a manifest variant next to the original, so relative source paths stay valid.
function Save-Manifest {
    param($Manifest, [string]$Path, [string]$ProjectName)
    $Manifest.tia.majorVersion = $TiaVersion
    $Manifest.project.name = $ProjectName
    $Manifest.project.targetDirectory = $projectsDir
    [System.IO.File]::WriteAllText($Path, ($Manifest | ConvertTo-Json -Depth 32), $utf8)
    $Path
}

# A build that ends with TIA compiler errors (exit code 2) still saves the project.
function Get-ProjectPath {
    param($Result)
    if ($Result.Json -and $Result.Json.Data -and $Result.Json.Data.projectPath -and
        (Test-Path -LiteralPath $Result.Json.Data.projectPath)) {
        return $Result.Json.Data.projectPath
    }
    $null
}

# Channels of the exported device that have a Boolean attribute switched on, e.g. a diagnostic flag.
function Get-SwitchedOnChannel {
    param($Hardware, [string]$Device)
    foreach ($item in @(($Hardware.devices | Where-Object { $_.name -eq $Device }).items)) {
        foreach ($channel in @($item.channels | Where-Object { $_ })) {
            $flag = $channel.attributes.PSObject.Properties | Where-Object { $_.Value -is [bool] -and $_.Value } | Select-Object -First 1
            if ($flag) { [pscustomobject]@{ Item = $item.path; Channel = $channel; Attribute = $flag.Name } }
        }
    }
}

# A manifest that builds the exported project again from its own export. One channel flag is switched off
# in the settings file and one in the manifest, because an unchanged value would not be written at all.
function New-RebuildManifest {
    param([string]$SourceManifest, [string]$ExportPath, [string]$ZoneDirectory)
    $device = 'PLC_Zone'
    $plcExport = Join-Path $ExportPath "plc\$device"
    $hardware = Read-Json (Join-Path $ExportPath 'hardware.json')
    $changes = @(Get-SwitchedOnChannel $hardware $device | Select-Object -First 2)

    $manifest = Read-Json $SourceManifest
    $spec = $manifest.hardware.devices | Where-Object { $_.name -eq $device }
    if ($changes.Count -gt 0) { $changes[0].Channel.attributes.($changes[0].Attribute) = $false }
    $settingsFile = Join-Path $ZoneDirectory 'rebuild-hardware.json'
    [System.IO.File]::WriteAllText($settingsFile, ($hardware | ConvertTo-Json -Depth 32), $utf8)
    $spec | Add-Member -NotePropertyName itemSettingsFile -NotePropertyValue $settingsFile
    if ($changes.Count -gt 1) {
        $inline = [pscustomobject]@{
            number = $changes[1].Channel.number; type = $changes[1].Channel.type; ioType = $changes[1].Channel.ioType
            attributes = @{ $changes[1].Attribute = $false }
        }
        $spec | Add-Member -NotePropertyName itemSettings -NotePropertyValue @([pscustomobject]@{ item = $changes[1].Item; channels = @($inline) })
    }

    # An OB type with a fixed number, which TIA Portal V17 rejected before 1.1.0.
    $ob = Read-Json (Join-Path $ZoneDirectory 'src\OB100_Startup.lad.json')
    $ob.name = 'Diagnostic_Error'
    $ob.secondaryType = 'DiagnosticErrorInterrupt'
    $ob.number = 82
    [System.IO.File]::WriteAllText((Join-Path $ZoneDirectory 'src\OB82_Diagnostic.lad.json'), ($ob | ConvertTo-Json -Depth 32), $utf8)

    $plc = $manifest.plcs[0]
    $plc.tagTables = @()
    $plc | Add-Member -NotePropertyName tagTableImports -NotePropertyValue @(
        [pscustomobject]@{ file = (Join-Path $plcExport 'tag-tables\Zone_IO.xml'); targetGroup = '01_IO' })
    $plc.instanceDbs = @()
    $plc.sources = @($plc.sources | Where-Object { $_.kind -ne 'Db' }) + @(
        [pscustomobject]@{ kind = 'XmlDb'; file = (Join-Path $plcExport 'blocks\01_Data\DB_Plant.xml'); targetGroup = '01_Data' }
        [pscustomobject]@{ kind = 'XmlDb'; file = (Join-Path $plcExport 'blocks\02_Control\DB_ZoneControl.xml'); targetGroup = '02_Control'; afterTechnologyObjects = $true }
        [pscustomobject]@{ kind = 'LadOb'; file = 'src/OB82_Diagnostic.lad.json' })
    [pscustomobject]@{
        Path    = Save-Manifest -Manifest $manifest -Path (Join-Path $ZoneDirectory 'smoke-rebuild.json') -ProjectName 'SmokeZone_rebuild'
        Changes = $changes
    }
}

# Passes when both channel flags switched off by New-RebuildManifest are off in the rebuilt project.
function Test-RebuildSettings {
    param([object[]]$Changes, [string]$ExportPath)
    $lines = @()
    $hardware = Read-Json (Join-Path $ExportPath 'hardware.json')
    $items = @(($hardware.devices | Where-Object { $_.name -eq 'PLC_Zone' }).items)
    $passed = $Changes.Count -eq 2
    if (-not $passed) { $lines += "Expected 2 channels with a Boolean attribute switched on, found $($Changes.Count)." }
    foreach ($change in $Changes) {
        $found = @(($items | Where-Object { $_.path -eq $change.Item }).channels | Where-Object {
            $_ -and $_.number -eq $change.Channel.number -and $_.type -eq $change.Channel.type -and $_.ioType -eq $change.Channel.ioType })
        $value = if ($found.Count -eq 1) { $found[0].attributes.($change.Attribute) } else { "channel found $($found.Count) times" }
        $lines += "$($change.Item), channel $($change.Channel.number), $($change.Attribute): expected False, read $value"
        if ($value -isnot [bool] -or $value) { $passed = $false }
    }
    $log = '{0:00}-check-rebuild-settings.log' -f ($steps.Count + 1)
    [System.IO.File]::WriteAllText((Join-Path $logDir $log), ($lines -join [Environment]::NewLine), $utf8)
    $status = if ($passed) { 'PASS' } else { 'FAIL' }
    Add-StepResult -Name 'Check rebuild settings' -Status $status -ExitCode $null -Seconds 0 -Log $log
    if (-not $passed) { $lines | ForEach-Object { Write-Host "    $_" -ForegroundColor Red } }
}

function Write-MaskedPackage {
    $maskedDir = Join-Path $runDir 'package'
    $pairs = @()
    foreach ($entry in @(@($runDir, '<run>'), @($repoRoot, '<repo>'), @($env:USERPROFILE, '<profile>'))) {
        if ($entry[0]) {
            $pairs += , @([regex]::Escape($entry[0]), $entry[1])
            $pairs += , @([regex]::Escape($entry[0].Replace('\', '\\')), $entry[1])
        }
    }
    foreach ($entry in @(@($env:COMPUTERNAME, '<computer>'), @($env:USERDOMAIN, '<domain>'), @($env:USERNAME, '<user>'))) {
        if ($entry[0]) { $pairs += , @(('(?<![A-Za-z0-9_])' + [regex]::Escape($entry[0]) + '(?![A-Za-z0-9_])'), $entry[1]) }
    }

    $textFiles = Get-ChildItem -LiteralPath $logDir, $exportDir -Recurse -File |
        Where-Object { '.log', '.json', '.xml', '.md', '.txt', '.scl', '.udt', '.db' -contains $_.Extension }
    foreach ($file in @($textFiles) + (Get-Item -LiteralPath (Join-Path $runDir 'summary.json'))) {
        $content = [System.IO.File]::ReadAllText($file.FullName)
        foreach ($pair in $pairs) {
            $content = [regex]::Replace($content, $pair[0], $pair[1], [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        }
        $target = Join-Path $maskedDir $file.FullName.Substring($runDir.Length + 1)
        $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
        [System.IO.File]::WriteAllText($target, $content, $utf8)
    }
    $zip = Join-Path $runDir "tiagen-$expectedVersion-smoke-v$TiaVersion.zip"
    Compress-Archive -Path (Join-Path $maskedDir '*') -DestinationPath $zip -Force
    $zip
}

$previousEncoding = [Console]::OutputEncoding
try {
    [Console]::OutputEncoding = $utf8
    Write-Host "TiaGen $expectedVersion, TIA Portal V$TiaVersion, results: $runDir"

    # The examples are copied because the variants below change the manifests.
    $examples = Join-Path $runDir 'examples'
    Copy-Item -LiteralPath (Join-Path $repoRoot 'examples') -Destination $examples -Recurse
    $tia = "$TiaVersion"

    # --- Offline steps ---------------------------------------------------------------------
    $null = Invoke-TiaGen 'Schemas' @('schema', '--kind', 'all', '-o', (Join-Path $exportDir 'schemas'))
    $null = Invoke-TiaGen 'Compile extended LAD' @('compile-lad', (Join-Path $examples 'lad-v07-extended.lad.json'),
        '-o', (Join-Path $exportDir 'lad\FB_ExtendedLadDemo.xml'), '--tia', $tia, '--json')

    $baseManifest = Save-Manifest -Manifest (Read-Json (Join-Path $examples 'multi-plc-hmi-manifest.json')) `
        -Path (Join-Path $examples 'smoke-base.json') -ProjectName 'SmokeBase'
    $null = Invoke-TiaGen 'Plan base' @('plan', $baseManifest, '-o', (Join-Path $exportDir 'plan-base'), '--json')

    # Three variants of one example: each adds one group of features. The build is a single
    # transaction, so a failing group would otherwise hide the result of the others.
    $zoneDir = Join-Path $examples 'demo-heating-zone'
    $variants = @()
    foreach ($variant in 'plc', 'pid', 'full') {
        $manifest = Read-Json (Join-Path $zoneDir 'manifest.json')
        if ($variant -ne 'full') {
            $manifest.hardware.devices = @($manifest.hardware.devices | Where-Object { $_.name -eq 'PLC_Zone' })
            $manifest.hmis = @()
        }
        if ($variant -eq 'plc') {
            $manifest.plcs[0].technologyObjects = @()
            $manifest.plcs[0].sources = @($manifest.plcs[0].sources | Where-Object { $_.file -notlike '*OB30_*' })
        }
        $path = Save-Manifest -Manifest $manifest -Path (Join-Path $zoneDir "smoke-$variant.json") -ProjectName "SmokeZone_$variant"
        $variants += [pscustomobject]@{ Name = $variant; Path = $path }
        $null = Invoke-TiaGen "Plan zone $variant" @('plan', $path, '-o', (Join-Path $exportDir "plan-zone-$variant"), '--json')
    }

    # --- Live steps ------------------------------------------------------------------------
    if (-not $OfflineOnly) {
        $doctor = Invoke-TiaGen 'Doctor' @('doctor', '--tia', $tia, '--json')
        $live = $doctor.Passed -or $IgnoreDoctor

        if ($Only -eq 'All') {
            $project = $null
            if ($live) { $project = Get-ProjectPath (Invoke-Build 'Build base' $baseManifest) }
            else { Skip-Step 'Build base' }

            $before = Join-Path $exportDir 'base-before'
            $after = Join-Path $exportDir 'base-after'
            $patch = Join-Path $examples 'apply-patch-example.json'
            $scope = @('--device', 'PLC_Master', '--plc-tags', '--program-blocks', '--format', 'ai', '--json')
            $baseSteps = @(
                @('Topology', @('topology', $project, '--depth', 'tree', '--json')),
                @('Export before patch', (@('export', $project, '-o', $before) + $scope)),
                @('Apply dry run', @('apply', $project, '--patch', $patch, '--dry-run', '--json')),
                @('Apply patch', @('apply', $project, '--patch', $patch, '--timeout', '600', '--json')),
                @('Export after patch', (@('export', $project, '-o', $after) + $scope)),
                @('Diff', @('diff', $before, $after, '-o', (Join-Path $exportDir 'base-diff.md'), '--json'))
            )
            foreach ($step in $baseSteps) {
                if ($project) { $null = Invoke-TiaGen $step[0] $step[1] } else { Skip-Step $step[0] }
            }
        }

        $exported = @{}
        foreach ($variant in $variants) {
            $zone = $null
            if ($live) { $zone = Get-ProjectPath (Invoke-Build "Build zone $($variant.Name)" $variant.Path) }
            else { Skip-Step "Build zone $($variant.Name)" }

            if ($zone) {
                $target = Join-Path $exportDir "zone-$($variant.Name)"
                $exported[$variant.Name] = (Invoke-TiaGen "Export zone $($variant.Name)" @('export', $zone, '-o', $target,
                    '--all', '--hmi-all', '--format', 'both', '--json')).Passed
            }
            else { Skip-Step "Export zone $($variant.Name)" }
        }

        # The pid variant again, this time from its own export instead of the example sources.
        $rebuildSource = Join-Path $exportDir 'zone-pid'
        $rebuildExport = Join-Path $exportDir 'zone-rebuild'
        $rebuild = $null
        $zone = $null
        if ($exported['pid']) {
            $pidManifest = ($variants | Where-Object { $_.Name -eq 'pid' }).Path
            $rebuild = New-RebuildManifest -SourceManifest $pidManifest -ExportPath $rebuildSource -ZoneDirectory $zoneDir
            $zone = Get-ProjectPath (Invoke-Build 'Build rebuild' $rebuild.Path)
        }
        else { Skip-Step 'Build rebuild' }

        $rebuildExported = $false
        if ($zone) {
            $rebuildExported = (Invoke-TiaGen 'Export rebuild' @('export', $zone, '-o', $rebuildExport,
                '--all', '--format', 'both', '--json')).Passed
        }
        else { Skip-Step 'Export rebuild' }

        if ($rebuildExported) {
            $null = Invoke-TiaGen 'Diff rebuild' @('diff', $rebuildSource, $rebuildExport, '-o', (Join-Path $exportDir 'rebuild-diff.md'), '--json')
            Test-RebuildSettings -Changes $rebuild.Changes -ExportPath $rebuildExport
        }
        else {
            Skip-Step 'Diff rebuild'
            Skip-Step 'Check rebuild settings'
        }
    }
}
finally {
    [Console]::OutputEncoding = $previousEncoding
}

$failed = @($steps | Where-Object { $_.Status -ne 'PASS' })
$summary = [pscustomobject]@{
    ToolVersion = $expectedVersion
    TiaVersion  = $TiaVersion
    OfflineOnly = [bool]$OfflineOnly
    Only        = $Only
    ExeSha256   = (Get-FileHash -LiteralPath $ExePath -Algorithm SHA256).Hash
    PowerShell  = "$($PSVersionTable.PSVersion)"
    Windows     = "$([Environment]::OSVersion.Version)"
    Passed      = $steps.Count - $failed.Count
    Total       = $steps.Count
    Steps       = $steps.ToArray()
}
[System.IO.File]::WriteAllText((Join-Path $runDir 'summary.json'), ($summary | ConvertTo-Json -Depth 5), $utf8)
$package = Write-MaskedPackage

$steps | Format-Table Step, Status, ExitCode, Seconds, Name, Log -AutoSize | Out-String -Width 160 | Write-Host
Write-Host "Projects: $projectsDir"
Write-Host "Package:  $package"
if ($failed.Count -gt 0) {
    Write-Host "RESULT: $($failed.Count) of $($steps.Count) steps did not pass." -ForegroundColor Red
    exit 1
}
Write-Host "RESULT: all $($steps.Count) steps passed." -ForegroundColor Green
exit 0
