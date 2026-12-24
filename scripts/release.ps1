<#
.SYNOPSIS
    Builds, packages and publishes a TiaGen GitHub Release.

.DESCRIPTION
    The version comes from <Version> in Directory.Build.props. Before anything is tagged the script checks that:
      - the current branch is the release branch and the working tree is clean,
      - HEAD is the commit that GitHub has on that branch (the script never pushes the branch itself),
      - the CI checks of that commit have passed,
      - the package holds no Siemens assembly and tiagen.exe holds no local path.
    It then pushes the tag and publishes the release through the GitHub REST API. The token is read from
    GITHUB_TOKEN or asked for.

.PARAMETER Prerelease
    Publish as a pre-release.

.PARAMETER SkipTests
    Do not repeat the offline tests locally. CI still has to be green.

.PARAMETER DryRun
    Only build and package. No repository check, no tag, no publication.

.EXAMPLE
    .\scripts\release.ps1 -DryRun

.EXAMPLE
    .\scripts\release.ps1 -NotesFile .\.tiagen\notes.md
#>
[CmdletBinding()]
param(
    [switch]$Prerelease,
    [switch]$SkipTests,
    [switch]$DryRun,
    [string]$NotesFile,
    [string]$ReleaseTitle,
    [string]$Remote = 'origin',
    [string]$Branch = 'main'
)

$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).ProviderPath

# Runs git and returns its output; a non-zero exit code is an error.
function Invoke-Git {
    $output = & git @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' ') failed with exit code $LASTEXITCODE." }
    $output
}

function Get-ReleaseVersion {
    [xml]$props = Get-Content -LiteralPath (Join-Path $repoRoot 'Directory.Build.props') -Raw -Encoding UTF8
    $node = $props.SelectSingleNode('//Version')
    if (-not $node -or -not $node.InnerText.Trim()) { throw 'Directory.Build.props has no <Version>.' }
    $node.InnerText.Trim()
}

function Get-GitHubToken {
    if ($env:GITHUB_TOKEN) { return $env:GITHUB_TOKEN }
    $secure = Read-Host 'GitHub token (Contents: write, Checks: read)' -AsSecureString
    $token = (New-Object System.Net.NetworkCredential('', $secure)).Password
    if (-not $token) { throw 'A GitHub token is required.' }
    $token
}

function Assert-Repository {
    param([string]$Tag, [string]$ApiBase, [hashtable]$Headers)

    $current = Invoke-Git rev-parse --abbrev-ref HEAD
    if ($current -ne $Branch) { throw "The current branch is '$current'. A release is made from '$Branch'." }
    if (Invoke-Git status --porcelain) { throw 'The working tree has uncommitted changes.' }

    $head = Invoke-Git rev-parse HEAD
    Invoke-Git fetch --quiet $Remote $Branch
    $published = Invoke-Git rev-parse FETCH_HEAD
    if ($head -ne $published) { throw "HEAD ($head) is not the commit on $Remote/$Branch ($published). Push or pull first." }

    # An annotated tag has its own id; the ^{} line names the commit.
    $remoteTag = @(Invoke-Git ls-remote --tags $Remote "refs/tags/$Tag" "refs/tags/$Tag^{}") | Select-Object -Last 1
    if ($remoteTag -and ($remoteTag -split '\s+')[0] -ne $head) { throw "$Tag already exists on $Remote and points to another commit." }
    if ((Invoke-Git tag -l $Tag) -and (Invoke-Git rev-parse "$Tag^{commit}") -ne $head) { throw "The local tag $Tag points to another commit." }

    $runs = @((Invoke-RestMethod -Uri "$ApiBase/commits/$head/check-runs?per_page=100" -Headers $Headers).check_runs)
    if ($runs.Count -eq 0) { throw "CI has not run for $head." }
    $bad = @($runs | Where-Object { $_.status -ne 'completed' -or 'success', 'neutral', 'skipped' -notcontains $_.conclusion })
    if ($bad.Count -gt 0) {
        throw "CI is not green for ${head}: $(@($bad | ForEach-Object { "$($_.name) ($($_.status) $($_.conclusion))" }) -join ', ')."
    }
}

# The published tiagen.exe must not tell where it was built (see PathMap in Directory.Build.props).
function Assert-NoLocalPath {
    param([string]$Path)
    $bytes = [System.IO.File]::ReadAllBytes($Path)
    foreach ($text in [System.Text.Encoding]::UTF8.GetString($bytes), [System.Text.Encoding]::Unicode.GetString($bytes)) {
        foreach ($local in $repoRoot, $env:USERPROFILE) {
            if ($local -and $text.IndexOf($local, [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw "$Path contains the local path '$local'." }
        }
    }
}

# Compress-Archive of Windows PowerShell writes '\' into entry names, which other systems do not read as folders.
function New-Package {
    param([string]$ZipPath, [string]$ExePath)
    $entries = [ordered]@{ 'tiagen.exe' = $ExePath }
    foreach ($name in 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'README.md', 'CHANGELOG.md') {
        $entries[$name] = Join-Path $repoRoot $name
    }
    # Only tracked files, so nothing left in a working folder gets published.
    foreach ($name in Invoke-Git -c core.quotepath=false ls-files examples) { $entries[$name] = Join-Path $repoRoot $name }
    if (@($entries.Keys | Where-Object { (Split-Path $_ -Leaf) -like 'Siemens.*' }).Count -gt 0) { throw 'The package contains a Siemens assembly.' }

    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $ZipPath) -Force
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath -Force }
    $zip = [System.IO.Compression.ZipFile]::Open($ZipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $entries.GetEnumerator()) {
            $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, $entry.Value, $entry.Key, [System.IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally { $zip.Dispose() }
}

function New-ReleaseNotes {
    param([string]$Tag, [string]$ZipName, [string]$Sha256)
    $verification = "### Artifact verification`n- ``$ZipName`` SHA256: ``$Sha256``"
    if ($NotesFile) {
        return (Get-Content -LiteralPath $NotesFile -Raw -Encoding UTF8).TrimEnd() + "`n`n" + $verification
    }

    $previous = Invoke-Git tag --sort=-v:refname | Where-Object { $_ -ne $Tag } | Select-Object -First 1
    $range = if ($previous) { "$previous..HEAD" } else { 'HEAD' }
    $changes = @(Invoke-Git log $range --no-merges '--pretty=format:- %s (%h)' -n 30)
    @(
        "## TiaGen $Tag"
        ''
        'Portable single-file CLI for TIA Portal Openness. `Siemens.Engineering*.dll` is loaded from the local TIA Portal installation and is not included.'
        ''
        '### Changes'
        $changes
        ''
        '### Quick start'
        '```powershell'
        '# Once, as Administrator, in the target folder:'
        '.\tiagen.exe setup whitelist --tia 17'
        '.\tiagen.exe doctor --tia 17'
        '```'
        ''
        $verification
    ) -join "`n"
}

function Publish-Release {
    param([string]$Tag, [string]$ApiBase, [hashtable]$Headers, [string]$Notes, [string]$ZipPath)

    $title = if ($ReleaseTitle) { $ReleaseTitle } elseif ($Prerelease) { "TiaGen $Tag (Pre-release)" } else { "TiaGen $Tag" }
    $json = @{ tag_name = $Tag; name = $title; body = $Notes; draft = $false; prerelease = [bool]$Prerelease } | ConvertTo-Json
    $request = @{ Headers = $Headers; ContentType = 'application/json; charset=utf-8'; Body = [System.Text.Encoding]::UTF8.GetBytes($json) }

    $existing = $null
    try { $existing = Invoke-RestMethod -Uri "$ApiBase/releases/tags/$Tag" -Headers $Headers }
    catch {
        # 404 means that the release does not exist yet; anything else is a real failure.
        if (-not $_.Exception.Response -or [int]$_.Exception.Response.StatusCode -ne 404) { throw }
    }
    $release = if ($existing) { Invoke-RestMethod -Method Patch -Uri "$ApiBase/releases/$($existing.id)" @request }
    else { Invoke-RestMethod -Method Post -Uri "$ApiBase/releases" @request }

    $zipName = Split-Path $ZipPath -Leaf
    foreach ($asset in @($release.assets | Where-Object { $_.name -eq $zipName })) {
        $null = Invoke-RestMethod -Method Delete -Uri "$ApiBase/releases/assets/$($asset.id)" -Headers $Headers
    }
    $uploadUrl = ($release.upload_url -replace '\{\?.*$', '') + '?name=' + [Uri]::EscapeDataString($zipName)
    $null = Invoke-RestMethod -Method Post -Uri $uploadUrl -Headers $Headers -ContentType 'application/zip' -InFile $ZipPath
    $release.html_url
}

Push-Location $repoRoot
try {
    $tag = "v$(Get-ReleaseVersion)"
    $remoteUrl = Invoke-Git remote get-url $Remote
    if ($remoteUrl -notmatch 'github\.com[:/](?<owner>[^/]+)/(?<repo>[^/]+?)(?:\.git)?$') {
        throw "Remote '$Remote' is not a GitHub repository: $remoteUrl"
    }
    $apiBase = "https://api.github.com/repos/$($Matches.owner)/$($Matches.repo)"
    Write-Host "TiaGen $tag" -ForegroundColor Cyan

    if (-not $DryRun) {
        Write-Host 'Checking the repository and CI...' -ForegroundColor Yellow
        $headers = @{
            Authorization          = "Bearer $(Get-GitHubToken)"
            Accept                 = 'application/vnd.github+json'
            'X-GitHub-Api-Version' = '2022-11-28'
            'User-Agent'           = 'TiaGen-Release-Script'
        }
        Assert-Repository -Tag $tag -ApiBase $apiBase -Headers $headers
    }

    if (-not $SkipTests) {
        Write-Host 'Testing...' -ForegroundColor Yellow
        & dotnet test 'tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj' -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }

    Write-Host 'Building...' -ForegroundColor Yellow
    & dotnet build 'TiaGen.sln' -c Release --no-incremental
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

    $exePath = Join-Path $repoRoot 'src\TiaGen.Cli\bin\Release\net48\tiagen.exe'
    Assert-NoLocalPath $exePath
    $zipPath = Join-Path $repoRoot ".tiagen\tiagen-$tag-portable-win-net48.zip"
    New-Package -ZipPath $zipPath -ExePath $exePath
    $sha256 = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash
    Write-Host "ZIP:    $zipPath"
    Write-Host "SHA256: $sha256"
    if ($DryRun) {
        Write-Host 'Dry run: nothing was tagged or published.' -ForegroundColor Cyan
        return
    }

    $notes = New-ReleaseNotes -Tag $tag -ZipName (Split-Path $zipPath -Leaf) -Sha256 $sha256
    Write-Host "Publishing $tag..." -ForegroundColor Yellow
    if (-not (Invoke-Git tag -l $tag)) { Invoke-Git tag -a $tag -m "Release $tag" }
    Invoke-Git push $Remote "refs/tags/$tag"
    $url = Publish-Release -Tag $tag -ApiBase $apiBase -Headers $headers -Notes $notes -ZipPath $zipPath
    Write-Host "Published: $url" -ForegroundColor Green
}
finally {
    Pop-Location
}
