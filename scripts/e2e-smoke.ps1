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
    All (default) or Zone. Zone leaves out the live steps of the base project and of the IO systems and runs only the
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

# Runs tiagen.exe once, logs it and returns the parsed JSON result (if any), Completed (exit code 0)
# and Passed. Check gets the result and returns the problems that an exit code does not show.
function Invoke-TiaGen {
    param([string]$Name, [string[]]$Arguments, [scriptblock]$Check)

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
    $problems = @()
    if ($Arguments -contains '--json') {
        try { $json = $text | ConvertFrom-Json } catch { $json = $null }
        if (-not $json) { $problems += 'The output is not valid JSON.' }
    }
    $completed = $exitCode -eq 0
    if ($completed -and $json) {
        if ($Arguments[0] -eq 'export' -and @($json.diagnostics | Where-Object { $_.code -eq 'EXPORT_ITEMS_SKIPPED' }).Count -gt 0) {
            $problems += 'The export is incomplete.'
        }
        if ($Check) { $problems += @(& $Check $json) }
    }
    if ($problems.Count -gt 0) {
        $note = @('', '', '--- problems found by the smoke test ---') + $problems
        [System.IO.File]::AppendAllText((Join-Path $logDir $logName), ($note -join [Environment]::NewLine), $utf8)
    }

    $passed = $completed -and $problems.Count -eq 0
    $status = if ($passed) { 'PASS' } else { 'FAIL' }
    Add-StepResult -Name $Name -Status $status -ExitCode $exitCode -Seconds $watch.Elapsed.TotalSeconds -Log $logName
    $problems | Select-Object -First 20 | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
    if (-not $passed -and $json) {
        @($json.diagnostics) | Where-Object { $_ } | Select-Object -First 5 |
            ForEach-Object {
                Write-Host "    $($_.code): $($_.message)" -ForegroundColor Red
                # The message often names only the failed call; the reason is in the details.
                @($_.details) | Where-Object { $_ } | Select-Object -First 3 |
                    ForEach-Object { Write-Host "        $_" -ForegroundColor Red }
            }
        if ($json.compiler) {
            @($json.compiler.messages) | Where-Object { $_ -and $_.state -eq 'Error' -and $_.description } | Select-Object -First 5 |
                ForEach-Object { Write-Host "    $($_.path): $($_.description)" -ForegroundColor Red }
        }
    }
    elseif ($json) {
        @($json.diagnostics) | Where-Object { $_ -and $_.severity -eq 'Warning' } | Select-Object -First 5 |
            ForEach-Object { Write-Host "    $($_.code): $($_.message)" -ForegroundColor Yellow }
    }
    $null = Wait-SiemensExit -Name 'Siemens.Automation.Portal' -KnownIds $knownIds
    if (-not $passed -and $Arguments[0] -eq 'build') {
        Add-CrashContext -LogPath (Join-Path $logDir $logName) -Since $started -KnownIds $knownIds
    }
    [pscustomobject]@{ Completed = $completed; Passed = $passed; Json = $json }
}

# A fatal error closes TIA Portal, so only a new process can tell a one-off crash from a repeatable one.
# A rejected import is not a crash: the same XML fails again.
function Invoke-Build {
    param([string]$Name, [string]$Manifest)
    $arguments = @('build', $Manifest, '--tia', "$TiaVersion", '--json')
    $result = Invoke-TiaGen $Name $arguments
    $crashes = @()
    if ($result.Json) {
        $crashes = @($result.Json.diagnostics | Where-Object {
            $_ -and 'TIA_FATAL_001', 'TIA_OBJ_DISPOSED' -contains $_.code -and $_.message -notmatch "method 'Import'"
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
    if ($Result.Json -and $Result.Json.data -and $Result.Json.data.projectPath -and
        (Test-Path -LiteralPath $Result.Json.data.projectPath)) {
        return $Result.Json.data.projectPath
    }
    $null
}

# The first channel of the exported device that has a Boolean attribute switched on, e.g. a diagnostic flag.
function Get-SwitchedOnChannel {
    param([object[]]$Items)
    foreach ($item in $Items) {
        foreach ($channel in @($item.channels | Where-Object { $_ -and $_.attributes })) {
            $flag = $channel.attributes.PSObject.Properties | Where-Object { $_.Value -is [bool] -and $_.Value } | Select-Object -First 1
            if ($flag) { return [pscustomobject]@{ Item = $item.path; Channel = $channel; Attribute = $flag.Name; Expected = $false } }
        }
    }
}

# Reads a Boolean attribute of an exported device item; $null when the export does not contain it.
function Get-ItemFlag {
    param([object[]]$Items, [string]$Path, [string]$Attribute)
    $found = @($Items | Where-Object { $_.path -eq $Path -and $_.attributes })
    if ($found.Count -eq 1 -and $found[0].attributes.$Attribute -is [bool]) { $found[0].attributes.$Attribute }
}

# A manifest that builds the exported project again from its own export. One flag is reversed in the
# settings file and one in the manifest, because an unchanged value would not be written at all.
function New-RebuildManifest {
    param([string]$SourceManifest, [string]$ExportPath, [string]$ZoneDirectory)
    $device = 'PLC_Zone'
    $plcExport = Join-Path $ExportPath "plc\$device"
    $hardware = Read-Json (Join-Path $ExportPath 'hardware.json')
    $items = @(($hardware.devices | Where-Object { $_.name -eq $device }).items)

    $interface = 'CPU_Zone/PROFINET interface_1'
    $changes = @()
    $notes = @()
    foreach ($entry in @(@($interface, 'DeviceReplacementWithoutExchangeableMedium'), @("$interface/Port_1", 'EndOfTopologyDiscovery'))) {
        $current = Get-ItemFlag -Items $items -Path $entry[0] -Attribute $entry[1]
        $expected = if ($null -ne $current) { -not $current }
        $changes += [pscustomobject]@{ Item = $entry[0]; Channel = $null; Attribute = $entry[1]; Expected = $expected }
    }
    if ($null -ne $changes[0].Expected) {
        ($items | Where-Object { $_.path -eq $changes[0].Item }).attributes.($changes[0].Attribute) = $changes[0].Expected
    }

    # Not every CPU offers channel attributes through Openness, so a missing channel is noted, not failed.
    $channel = Get-SwitchedOnChannel $items
    if ($channel) {
        $channel.Channel.attributes.($channel.Attribute) = $channel.Expected
        $changes += $channel
    }
    else {
        $count = @($items | ForEach-Object { $_.channels } | Where-Object { $_ }).Count
        $notes += "Channel settings were not checked: the export lists $count channel(s), none with a Boolean attribute switched on."
    }

    $manifest = Read-Json $SourceManifest
    $spec = $manifest.hardware.devices | Where-Object { $_.name -eq $device }
    $settingsFile = Join-Path $ZoneDirectory 'rebuild-hardware.json'
    [System.IO.File]::WriteAllText($settingsFile, ($hardware | ConvertTo-Json -Depth 32), $utf8)
    $spec | Add-Member -NotePropertyName itemSettingsFile -NotePropertyValue $settingsFile
    if ($null -ne $changes[1].Expected) {
        $spec | Add-Member -NotePropertyName itemSettings -NotePropertyValue @(
            [pscustomobject]@{ item = $changes[1].Item; attributes = @{ $changes[1].Attribute = $changes[1].Expected } })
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
        Notes   = $notes
    }
}

# The rebuilt project must contain everything the source project has. Only the tag table changes its group,
# and OB82 is new.
function Get-RebuildDiffProblem {
    param($Json)
    $diff = $Json.data.diff
    if (-not $diff) { return 'The result contains no comparison.' }
    @($diff.problems) | Where-Object { $_ } | ForEach-Object { "Not compared: $_" }

    $files = @($diff.fileChanges | Where-Object { $_ })
    $isMovedTable = { $_.category -eq 'PlcTagTables' -and $_.item -eq 'Zone_IO' }
    $added = @($files | Where-Object { $_.kind -eq 'Added' })
    $tableAdded = @($added | Where-Object $isMovedTable).Count -gt 0
    $files | Where-Object { $_.kind -eq 'Removed' } | Where-Object { -not ($tableAdded -and (& $isMovedTable)) } |
        ForEach-Object { "Missing in the rebuilt project: $($_.relativePath)" }
    if (@($added | Where-Object { $_.item -like '*Diagnostic_Error' }).Count -eq 0) { 'OB82 Diagnostic_Error was not added.' }

    foreach ($file in @($files | Where-Object { $_.kind -eq 'Modified' })) {
        Write-Host "    To review, modified: $($file.relativePath) (+$($file.linesAdded) -$($file.linesRemoved))" -ForegroundColor Yellow
    }
}

# Passes when every flag reversed by New-RebuildManifest has the new value in the rebuilt project.
function Test-RebuildSettings {
    param([object[]]$Changes, [string[]]$Notes, [string]$ExportPath)
    $lines = @()
    $passed = $true
    $hardware = Read-Json (Join-Path $ExportPath 'hardware.json')
    $items = @(($hardware.devices | Where-Object { $_.name -eq 'PLC_Zone' }).items)
    foreach ($change in $Changes) {
        $name = $change.Item
        if ($null -eq $change.Expected) {
            $lines += "${name}, $($change.Attribute): missing in the source export"
            $passed = $false
            continue
        }
        if ($change.Channel) {
            $name += ", channel $($change.Channel.number)"
            $found = @(($items | Where-Object { $_.path -eq $change.Item }).channels | Where-Object {
                $_ -and $_.number -eq $change.Channel.number -and $_.type -eq $change.Channel.type -and $_.ioType -eq $change.Channel.ioType })
            $value = if ($found.Count -eq 1 -and $found[0].attributes) { $found[0].attributes.($change.Attribute) }
        }
        else { $value = Get-ItemFlag -Items $items -Path $change.Item -Attribute $change.Attribute }
        $read = if ($null -eq $value) { 'nothing' } else { "$value" }
        $lines += "${name}, $($change.Attribute): expected $($change.Expected), read $read"
        if ($value -isnot [bool] -or $value -ne $change.Expected) { $passed = $false }
    }
    $log = '{0:00}-check-rebuild-settings.log' -f ($steps.Count + 1)
    [System.IO.File]::WriteAllText((Join-Path $logDir $log), (($lines + $Notes) -join [Environment]::NewLine), $utf8)
    $status = if ($passed) { 'PASS' } else { 'FAIL' }
    Add-StepResult -Name 'Check rebuild settings' -Status $status -ExitCode $null -Seconds 0 -Log $log
    if (-not $passed) { $lines | ForEach-Object { Write-Host "    $_" -ForegroundColor Red } }
    $Notes | Where-Object { $_ } | ForEach-Object { Write-Host "    $_" -ForegroundColor Yellow }
}

# Two manifests for one project. The first connects an IO device to PLC_Line1. The second opens the same project,
# adds PLC_Line2 with an IO system of the same name and moves the IO device there. PLC_Line1 is not in the second
# manifest, because its settings must not be written again.
function New-IoSystemManifest {
    param([string]$ExampleDirectory)
    $source = Join-Path $ExampleDirectory 'profinet-iosystem-manifest.json'
    $first = Read-Json $source
    $second = Read-Json $source

    $controller = $second.hardware.devices | Where-Object { $_.name -eq 'PLC_Line1' }
    $controller.name = 'PLC_Line2'
    $controller.itemName = 'PLC_1511_2'
    $controller.ip.address = '192.168.10.11'
    $second.hardware.ioSystems[0].controllerDevice = 'PLC_Line2'
    $second.project.mode = 'OpenExisting'

    [pscustomobject]@{
        First  = Save-Manifest -Manifest $first -Path (Join-Path $ExampleDirectory 'smoke-io-first.json') -ProjectName 'SmokeIoSystem'
        Second = Save-Manifest -Manifest $second -Path (Join-Path $ExampleDirectory 'smoke-io-second.json') -ProjectName 'SmokeIoSystem'
    }
}

# Both IO systems must be listed with their own controller, and the moved device only at the new one.
function Get-IoSystemProblem {
    param($Json)
    $topology = $Json.data.topology
    $systems = @($topology.ioSystems | Where-Object { $_ })
    if ($systems.Count -ne 2) { "Expected 2 IO systems, read $($systems.Count)." }

    foreach ($expected in @(@('PLC_Line1', ''), @('PLC_Line2', 'ET200SP_RIO1'))) {
        $system = @($systems | Where-Object { $_.controllerDevice -eq $expected[0] })
        if ($system.Count -ne 1) { "Expected 1 IO system of $($expected[0]), read $($system.Count)."; continue }
        $devices = @($system[0].ioDevices | Where-Object { $_ }) -join ', '
        if ($devices -ne $expected[1]) { "IO devices of $($expected[0]): expected '$($expected[1])', read '$devices'." }
    }

    $moved = @($topology.devices | Where-Object { $_.name -eq 'ET200SP_RIO1' })
    if ($moved.Count -ne 1 -or $moved[0].ioController -ne 'PLC_Line2') {
        "Controller of ET200SP_RIO1: expected 'PLC_Line2', read '$(@($moved | ForEach-Object { $_.ioController }) -join ', ')'."
    }
    if (@($systems | ForEach-Object { $_.name } | Sort-Object -Unique).Count -gt 1) {
        Write-Host "    TIA Portal gave the IO systems different names, so equal names were not tested." -ForegroundColor Yellow
    }
}

# The translations are embedded in tiagen.exe, so CI cannot check them. Each language must return its own
# text, both from the option and from the environment, and an unsupported code must be refused.
function Test-Language {
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $lines = @()
    $passed = $true
    $texts = @{}
    foreach ($code in 'en', 'de', 'pl') {
        $texts[$code] = (& $ExePath --lang $code --help) -join "`n"
        $result = ((& $ExePath capabilities --lang $code --json) -join "`n") | ConvertFrom-Json
        $lines += "--lang ${code}: exit $LASTEXITCODE, language '$($result.language)', help $($texts[$code].Length) characters"
        if ($LASTEXITCODE -ne 0 -or $result.language -ne $code -or -not $texts[$code]) { $passed = $false }
    }
    if (@($texts.Values | Sort-Object -Unique).Count -ne 3) {
        $lines += 'The help text is the same in two languages.'
        $passed = $false
    }

    $env:TIAGEN_LANG = 'de'
    $fromEnvironment = (& $ExePath --help) -join "`n"
    $env:TIAGEN_LANG = 'en'
    $lines += "TIAGEN_LANG=de gives the German help: $($fromEnvironment -eq $texts['de'])"
    if ($fromEnvironment -ne $texts['de']) { $passed = $false }

    $refused = ((& $ExePath capabilities --lang xx --json) -join "`n") | ConvertFrom-Json
    $refusedExit = $LASTEXITCODE
    $refusedCode = @($refused.diagnostics)[0].code
    $lines += "--lang xx: exit $refusedExit, $refusedCode"
    if ($refusedExit -ne 1 -or $refusedCode -ne 'CLI_USAGE') { $passed = $false }

    $log = '{0:00}-languages.log' -f ($steps.Count + 1)
    [System.IO.File]::WriteAllText((Join-Path $logDir $log), ($lines -join [Environment]::NewLine), $utf8)
    $status = if ($passed) { 'PASS' } else { 'FAIL' }
    Add-StepResult -Name 'Languages' -Status $status -ExitCode $null -Seconds $watch.Elapsed.TotalSeconds -Log $log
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
$previousLanguage = $env:TIAGEN_LANG
try {
    [Console]::OutputEncoding = $utf8
    # English logs from every station; Invoke-Build also reads an English message.
    $env:TIAGEN_LANG = 'en'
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
            # An incomplete export is still compared: the comparison names what is missing.
            $rebuildExported = (Invoke-TiaGen 'Export rebuild' @('export', $zone, '-o', $rebuildExport,
                '--all', '--format', 'both', '--json')).Completed
        }
        else { Skip-Step 'Export rebuild' }

        if ($rebuildExported) {
            $null = Invoke-TiaGen 'Diff rebuild' @('diff', $rebuildSource, $rebuildExport, '-o', (Join-Path $exportDir 'rebuild-diff.md'), '--json') `
                -Check { param($json) Get-RebuildDiffProblem $json }
            Test-RebuildSettings -Changes $rebuild.Changes -Notes $rebuild.Notes -ExportPath $rebuildExport
        }
        else {
            Skip-Step 'Diff rebuild'
            Skip-Step 'Check rebuild settings'
        }

        if ($Only -eq 'All') {
            $ioProject = $null
            $moved = $false
            if ($live) {
                $io = New-IoSystemManifest -ExampleDirectory $examples
                $ioProject = Get-ProjectPath (Invoke-Build 'Build IO system' $io.First)
            }
            else { Skip-Step 'Build IO system' }

            if ($ioProject) { $moved = (Invoke-Build 'Move IO device' $io.Second).Completed }
            else { Skip-Step 'Move IO device' }

            if ($moved) {
                $null = Invoke-TiaGen 'Topology IO systems' @('topology', $ioProject, '--depth', 'summary', '--json') `
                    -Check { param($json) Get-IoSystemProblem $json }
            }
            else { Skip-Step 'Topology IO systems' }
        }
    }

    # Offline, but last, so the numbers of the steps above stay as they are in older results.
    Test-Language
}
finally {
    [Console]::OutputEncoding = $previousEncoding
    $env:TIAGEN_LANG = $previousLanguage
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
