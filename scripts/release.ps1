<#
.SYNOPSIS
    Builds, tests, tags, packages (portable single-file ZIP), and publishes a TiaGen GitHub Release.
.DESCRIPTION
    Reads the current package version automatically from Directory.Build.props (<Version>).
    Does not require GitHub CLI (gh) - uses GitHub REST API directly with GITHUB_TOKEN or a secure prompt.
    Never includes Siemens.Engineering*.dll in release artifacts.
.EXAMPLE
    .\scripts\release.ps1 -Prerelease
.EXAMPLE
    .\scripts\release.ps1 -NotesFile .\CHANGELOG-snippet.md
.EXAMPLE
    .\scripts\release.ps1 -DryRun
#>
[CmdletBinding()]
param(
    [switch]$Prerelease,
    [switch]$SkipTests,
    [switch]$SkipPush,
    [switch]$DryRun,
    [string]$NotesFile,
    [string]$ReleaseTitle,
    [string]$Remote = "origin",
    [string]$Branch = "main"
)

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Push-Location $repoRoot

try {
    # 1. Read <Version> dynamically from Directory.Build.props
    $propsPath = Join-Path $repoRoot "Directory.Build.props"
    if (-not (Test-Path $propsPath)) {
        throw "Directory.Build.props not found at: $propsPath"
    }
    [xml]$propsXml = Get-Content $propsPath -Raw -Encoding UTF8
    $version = ($propsXml.Project.PropertyGroup.Version | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($version)) {
        throw "Could not read <Version> from Directory.Build.props."
    }
    $version = $version.Trim()
    $tag     = "v$version"

    Write-Host "=== TiaGen Release Pipeline ($tag) ===" -ForegroundColor Cyan

    # 2. Parse owner/repo from git remote
    $remoteUrl = (git remote get-url $Remote).Trim()
    if ($remoteUrl -notmatch 'github\.com[:/](?<owner>[^/]+)/(?<repo>[^/]+?)(?:\.git)?$') {
        throw "Could not parse GitHub owner/repo from remote '$Remote': $remoteUrl"
    }
    $owner = $Matches.owner
    $repo  = $Matches.repo

    # 3. Run unit tests
    if (-not $SkipTests) {
        Write-Host "[1/5] Running unit tests..." -ForegroundColor Yellow
        dotnet test "tests\TiaGen.Core.Tests\TiaGen.Core.Tests.csproj" -c Release
        if ($LASTEXITCODE -ne 0) { throw "Unit tests failed." }
    }

    # 4. Clean Release build (produces portable single-file tiagen.exe)
    Write-Host "[2/5] Building Release solution..." -ForegroundColor Yellow
    dotnet build "TiaGen.sln" -c Release --no-incremental
    if ($LASTEXITCODE -ne 0) { throw "Solution build failed." }

    $exePath = Join-Path $repoRoot "src\TiaGen.Cli\bin\Release\net48\tiagen.exe"
    if (-not (Test-Path $exePath)) {
        throw "Built executable not found: $exePath"
    }

    # 5. Stage portable ZIP (single tiagen.exe + README + examples, ZERO Siemens.*.dll)
    Write-Host "[3/5] Packaging portable ZIP..." -ForegroundColor Yellow
    $stageDir = Join-Path $repoRoot ".tiagen\release-$tag"
    $zipName  = "tiagen-$tag-portable-win-net48.zip"
    $zipPath  = Join-Path $repoRoot ".tiagen\$zipName"

    Remove-Item $stageDir, $zipPath -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $stageDir -Force | Out-Null

    Copy-Item $exePath -Destination $stageDir
    if (Test-Path (Join-Path $repoRoot "README.md")) {
        Copy-Item (Join-Path $repoRoot "README.md") -Destination $stageDir
    }
    if (Test-Path (Join-Path $repoRoot "examples")) {
        Copy-Item (Join-Path $repoRoot "examples") -Destination (Join-Path $stageDir "examples") -Recurse
    }

    if (Get-ChildItem $stageDir -Recurse -Filter "Siemens.*") {
        throw "Siemens.* assemblies detected in staging folder — aborting release."
    }

    Compress-Archive -Path "$stageDir\*" -DestinationPath $zipPath -CompressionLevel Optimal
    $sha256   = (Get-FileHash $zipPath -Algorithm SHA256).Hash
    $exeSizeKb = [Math]::Round((Get-Item $exePath).Length / 1KB, 1)

    # 6. Build release notes
    if (-not [string]::IsNullOrWhiteSpace($NotesFile)) {
        if (-not (Test-Path $NotesFile)) { throw "NotesFile not found: $NotesFile" }
        $notes = (Get-Content $NotesFile -Raw -Encoding UTF8).TrimEnd()
        $notes = $notes + "`n`n### Artifact Verification`n- ``$zipName`` SHA256: ``$sha256``"
    } else {
        $prevTag = (git tag --sort=-v:refname | Where-Object { $_ -ne $tag } | Select-Object -First 1)
        $logRange = if ($prevTag) { "$prevTag..HEAD" } else { "HEAD" }
        $commits  = @(git log $logRange --no-merges --pretty=format:"- %s (%h)" -n 30)
        $changes  = if ($commits.Count -gt 0) { $commits -join "`n" } else { "- Release $tag" }
        $label    = if ($Prerelease) { "Pre-release, Portable Single-File" } else { "Portable Single-File" }

        $notes = @(
            "## TiaGen $tag ($label)"
            ""
            "Portable single-file CLI (``tiagen.exe``, $exeSizeKb KB) for TIA Portal Openness."
            "Managed dependencies are embedded in ``tiagen.exe``; ``Siemens.Engineering*.dll`` are resolved dynamically from the local TIA Portal installation."
            ""
            "### Changes"
            $changes
            ""
            "### Quick Start"
            '```powershell'
            "# Run once as Administrator from the target folder:"
            ".\tiagen.exe setup whitelist --tia 17"
            ".\tiagen.exe doctor --tia 17"
            '```'
            ""
            "### Artifact Verification"
            "- ``$zipName`` SHA256: ``$sha256``"
        ) -join "`n"
    }

    if ($DryRun) {
        Write-Host "`n[DryRun] Release artifacts staged without git push or GitHub API publish." -ForegroundColor Cyan
        Write-Host "Version : $version ($tag)"
        Write-Host "Repo    : $owner/$repo"
        Write-Host "ZIP     : $zipPath"
        Write-Host "SHA256  : $sha256"
        return
    }

    # 7. Ensure git working tree is committed, tagged and pushed
    Write-Host "[4/5] Tagging and pushing $tag to $Remote/$Branch..." -ForegroundColor Yellow
    if (-not $SkipPush) {
        if (git status --porcelain) {
            throw "Working tree has uncommitted changes. Commit your changes first (or run with -DryRun)."
        }
        if (-not (git tag -l $tag)) {
            $tagMsg = if ($Prerelease) { "Release $tag (Pre-release)" } else { "Release $tag" }
            git tag -a $tag -m $tagMsg
            if ($LASTEXITCODE -ne 0) { throw "git tag failed." }
        }
        git push $Remote $Branch --follow-tags
        if ($LASTEXITCODE -ne 0) { throw "git push failed." }
    }

    # 8. Publish release via GitHub REST API
    Write-Host "[5/5] Publishing GitHub Release..." -ForegroundColor Yellow
    $token = $env:GITHUB_TOKEN
    if ([string]::IsNullOrWhiteSpace($token)) {
        $sec  = Read-Host "Enter GitHub PAT (repo / Contents:write) for $owner/$repo" -AsSecureString
        $bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($sec)
        try   { $token = [Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr) }
        finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr) }
    }
    if ([string]::IsNullOrWhiteSpace($token)) { throw "GitHub token is required." }

    $headers = @{
        Authorization          = "Bearer $token"
        Accept                 = "application/vnd.github+json"
        "X-GitHub-Api-Version" = "2022-11-28"
        "User-Agent"           = "TiaGen-Release-Script"
    }

    $title = if (-not [string]::IsNullOrWhiteSpace($ReleaseTitle)) {
        $ReleaseTitle
    } elseif ($Prerelease) {
        "TiaGen $tag (Pre-release)"
    } else {
        "TiaGen $tag"
    }

    $apiBase   = "https://api.github.com/repos/$owner/$repo"
    $payload   = @{
        tag_name   = $tag
        name       = $title
        body       = $notes
        draft      = $false
        prerelease = [bool]$Prerelease
    } | ConvertTo-Json -Depth 4
    $bodyBytes = [System.Text.Encoding]::UTF8.GetBytes($payload)

    $existing = $null
    try { $existing = Invoke-RestMethod -Method Get -Uri "$apiBase/releases/tags/$tag" -Headers $headers } catch {}

    if ($existing) {
        $release = Invoke-RestMethod -Method Patch -Uri "$apiBase/releases/$($existing.id)" -Headers $headers -ContentType "application/json; charset=utf-8" -Body $bodyBytes
    } else {
        $release = Invoke-RestMethod -Method Post -Uri "$apiBase/releases" -Headers $headers -ContentType "application/json; charset=utf-8" -Body $bodyBytes
    }

    foreach ($a in @($release.assets)) {
        if ($a.name -eq $zipName) {
            Invoke-RestMethod -Method Delete -Uri "$apiBase/releases/assets/$($a.id)" -Headers $headers | Out-Null
        }
    }

    $uploadUrl = ($release.upload_url -replace '\{\?.*$', '') + "?name=" + [Uri]::EscapeDataString($zipName)
    $uploaded  = Invoke-RestMethod -Method Post -Uri $uploadUrl -Headers $headers -ContentType "application/zip" -InFile $zipPath

    Write-Host "`nRelease published successfully!" -ForegroundColor Green
    Write-Host "Release page : $($release.html_url)"
    Write-Host "Portable ZIP : $($uploaded.browser_download_url)"
    Write-Host "SHA256       : $sha256"
}
finally {
    Pop-Location
}
