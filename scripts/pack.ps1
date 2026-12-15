<#
.SYNOPSIS
Packs a release of the app and its installer with Velopack's vpk, printing only what needs reading.

.DESCRIPTION
Serves ADR 0045, DEV-15, DEV-16 and DEV-17 (docs/security/development.md "The Package"). Refuses a build with
uncommitted changes to tracked files, so that every package is the code of one commit, and a version that is not above
the latest full package in artifacts/releases/, so that the feed's releases stay in order. The version is <Version>
from Directory.Build.props, three parts with no build metadata. Restores vpk, the local tool .config/dotnet-tools.json
pins, and checks its package, as NuGet restored it, against the SHA-256 pinned below before it runs it. Runs
publish.ps1, without the transcript and with its privacy scan of each executable, refuses an executable whose version
names the transcript (DEV-18), then runs vpk pack into artifacts/releases/: the installer
(MagsApp-win-Setup.exe), the full package, a delta from the previous release when there is one, and the feed's files.
No portable zip is made. Every file vpk pack wrote or changed is scanned with check-privacy.ps1 -Path, the installer
among them, and each full package entry by entry with check-package.ps1. A release that fails a scan, or that vpk fails
to pack, keeps none of its files: those it added are deleted and those it changed put back. Changes only
artifacts/publish/, artifacts/releases/, artifacts/scan/ and artifacts/tools/.

With -Runner, for the release workflow on one of GitHub's hosted runners (ADR 0056, docs/app-install.md "The Release
Workflow"), it skips the privacy scans, which bind only a build on the developer's PC (DEV-6, DEV-16), and takes the
latest GitHub release, drafts included, as the one to be above: it downloads that release's full package into
artifacts/releases/ with gh, checked against that release's SHA256SUMS.txt, so that vpk makes the delta from it,
then takes GH_TOKEN and the paths of the runner's step files out of its environment, so that nothing the build runs
is handed the token. It refuses -Runner anywhere but on a GitHub-hosted runner. Every
other check stays.

.EXAMPLE
pwsh scripts/pack.ps1
Packs the committed code's version into artifacts/releases/.

.EXAMPLE
./scripts/pack.ps1 -Runner
In the release workflow: packs above the latest GitHub release, without the privacy scans.

.NOTES
Exits 0 when the release was packed and passed every scan, 1 when the tree is dirty, the version is not above the
latest, vpk's package differs from its pin, the publish or the pack failed or warned, an executable names the
transcript, a scan found something or could not run, -Runner was given off a GitHub-hosted runner, or the latest
release's full package could not be downloaded, and 2 when the C++ build tools are missing, as publish.ps1 says, or
git, gh or the .NET SDK can't be run.
#>
[CmdletBinding()]
param(
    # On a GitHub-hosted runner only: no privacy scans, and the latest GitHub release as the one to be above.
    [switch] $Runner
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot

# The package's ID and title, the install folder's name and the shortcut's (ADR 0045).
$packId = 'MagsApp'
$packTitle = 'Mags'

# vpk's version, as .config/dotnet-tools.json pins it and the Velopack package in Directory.Packages.props matches
# (DEV-17), the SHA-256 of its .nupkg as NuGet restored it from nuget.org, and the SHA-256 of the tool's files NuGet
# extracted from it, which are what runs (Get-ToolsHash). To move to a newer one, change the versions and take both
# hashes here from the new package.
$vpkVersion = '1.2.161'
$vpkSha256 = 'ac9be73846d9a7a76483f8684abd1503cd50703b992727429dcdc045589c5e08'
$vpkToolsSha256 = '2583f8c67e3669fca68eef1c4af4f18540dc78b9ed9a850f4319b33fc016adbf'

# The SHA-256 of one line per file under the folder, "<relative path> <file's SHA-256>", in ordinal order of the paths,
# hidden files included, so that a file changed, added or removed changes it.
function Get-ToolsHash([string] $folder) {
    $base = $folder.TrimEnd('\', '/')
    [string[]] $lines = @(Get-ChildItem -LiteralPath $base -File -Recurse -Force | ForEach-Object {
            '{0} {1}' -f $_.FullName.Substring($base.Length + 1).Replace('\', '/'), (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        })
    [Array]::Sort($lines, [StringComparer]::Ordinal)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($lines -join "`n"))).ToLowerInvariant()
}

function Fail([string] $text, [int] $code = 1) {
    Write-Host "pack FAILED: $text" -ForegroundColor Red
    exit $code
}

Push-Location $root
try {
    $watch = [Diagnostics.Stopwatch]::StartNew()

    # ADR 0056: the scans are skipped only where every input is public already, a hosted runner's clean checkout.
    if ($Runner -and ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted')) {
        Fail '-Runner is only for the release workflow on a GitHub-hosted runner, so nothing was packed'
    }

    # DEV-15: one commit's code. Untracked files count too, since a source file not yet added would still be built;
    # ignored ones, such as the build's output, don't.
    $changes = @(git status --porcelain 2>&1)
    if ($LASTEXITCODE -ne 0) { Fail 'git status could not run' 2 }
    if ($changes.Count -gt 0) { Fail "the tree has $($changes.Count) uncommitted change(s), untracked files included: commit them first" }

    # The version, three parts with no build metadata, so that Velopack orders the releases as the versions are.
    $versionNode = ([xml](Get-Content -Raw (Join-Path $root 'Directory.Build.props'))).SelectSingleNode('//Version')
    if ($null -eq $versionNode) { Fail 'Directory.Build.props has no <Version>' }
    $version = $versionNode.InnerText.Trim()
    if ($version -notmatch '^\d+\.\d+\.\d+$') { Fail "<Version> in Directory.Build.props is '$version', not three parts" }

    $releases = Join-Path $root 'artifacts/releases'

    # ADR 0056: on a runner, the order of releases is GitHub's, drafts included, and the latest one's full package is
    # put where vpk reads the earlier releases from, so that it makes the delta. A tag that isn't v and three parts is
    # not one of the app's releases.
    if ($Runner) {
        if ($null -eq (Get-Command gh -ErrorAction SilentlyContinue)) { Fail 'gh is not on the runner, so the releases could not be read' 2 }
        $list = @(gh release list --limit 1000 --json tagName --jq '.[].tagName' 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) {
            $list | Select-Object -Last 5 | ForEach-Object { Write-Host "  $_" }
            Fail "the repo's releases could not be listed with gh" 2
        }
        $latestTag = @($list | ForEach-Object { if ($_ -match '^v(\d+\.\d+\.\d+)$') { [version] $Matches[1] } } |
                Sort-Object -Descending | Select-Object -First 1)
        if ($latestTag.Count -gt 0) {
            $previous = $latestTag[0].ToString()
            if ([version] $version -le $latestTag[0]) {
                Fail "version $version is not above the latest GitHub release, ${previous}: raise <Version> in Directory.Build.props"
            }
            # The package, and that release's SHA-256s apart from it, so that a package changed or cut short since its
            # draft was made is never the base of a delta.
            $previousName = "$packId-$previous-full.nupkg"
            $sumsFolder = Join-Path $root ('artifacts/scan/' + [IO.Path]::GetRandomFileName())
            New-Item -ItemType Directory -Force $releases, $sumsFolder | Out-Null
            $download = @(gh release download "v$previous" --pattern $previousName --dir $releases --clobber 2>&1 | ForEach-Object { "$_" })
            if ($LASTEXITCODE -eq 0) {
                $download = @(gh release download "v$previous" --pattern 'SHA256SUMS.txt' --dir $sumsFolder 2>&1 | ForEach-Object { "$_" })
            }
            if ($LASTEXITCODE -ne 0) {
                $download | Select-Object -Last 5 | ForEach-Object { Write-Host "  $_" }
                Fail "release v$previous's full package or its SHA256SUMS.txt could not be downloaded, so no delta can be made"
            }
            $expected = @(Get-Content -LiteralPath (Join-Path $sumsFolder 'SHA256SUMS.txt') |
                    ForEach-Object { if ($_ -match '^([0-9a-f]{64})  (.+)$' -and $Matches[2] -eq $previousName) { $Matches[1] } })
            Remove-Item $sumsFolder -Recurse -Force
            $previousPackage = Join-Path $releases $previousName
            $actualPrevious = (Get-FileHash -LiteralPath $previousPackage -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($expected.Count -ne 1 -or $actualPrevious -ne $expected[0]) {
                Remove-Item -LiteralPath $previousPackage -Force
                Fail "release v$previous's full package does not match its SHA256SUMS.txt, so no delta was made from it"
            }
        }
        # Nothing after this needs GitHub, so the build and vpk are started without the token that can write releases,
        # and without the paths of the runner's files that set a later step's environment and PATH, so that what the
        # build runs can't easily hand the token's step a command of its own.
        Remove-Item Env:GH_TOKEN, Env:GITHUB_TOKEN, Env:GITHUB_ENV, Env:GITHUB_PATH, Env:GITHUB_OUTPUT, Env:GITHUB_STATE, Env:GITHUB_STEP_SUMMARY -ErrorAction SilentlyContinue
    }

    # DEV-15: above the latest full package in the folder vpk reads the earlier releases from.
    $pattern = '^' + [regex]::Escape($packId) + '-(\d+\.\d+\.\d+)-full\.nupkg$'
    $latest = @(Get-ChildItem $releases -File -ErrorAction SilentlyContinue |
            ForEach-Object { if ($_.Name -match $pattern) { [version] $Matches[1] } } |
            Sort-Object -Descending | Select-Object -First 1)
    if ($latest.Count -gt 0 -and [version] $version -le $latest[0]) {
        Fail "version $version is not above the latest release, $($latest[0]): raise <Version> in Directory.Build.props"
    }

    # DEV-17: vpk restored from nuget.org alone, and its package checked before it runs.
    $restore = @(dotnet tool restore 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $restore | Select-Object -Last 5 | ForEach-Object { Write-Host "  $_" }
        Fail 'vpk could not be restored' 2
    }
    $globalPackages = @(dotnet nuget locals global-packages --list 2>&1 | ForEach-Object { "$_" } |
            Where-Object { $_ -match '^\s*global-packages:\s*(.+)$' } | ForEach-Object { $Matches[1].Trim() })
    if ($globalPackages.Count -ne 1) { Fail "NuGet's packages folder can't be found" 2 }
    $vpkFolder = Join-Path $globalPackages[0] "vpk/$vpkVersion"
    $vpkPackage = Join-Path $vpkFolder "vpk.$vpkVersion.nupkg"
    if (-not (Test-Path -LiteralPath $vpkPackage)) { Fail "vpk $vpkVersion's package is not where NuGet restores it" }
    $actual = (Get-FileHash -LiteralPath $vpkPackage -Algorithm SHA256).Hash
    if ($actual -ne $vpkSha256.ToUpperInvariant()) {
        Fail "vpk $vpkVersion's package has SHA-256 $actual, not the pinned $vpkSha256, so it was not run"
    }
    $actualTools = Get-ToolsHash (Join-Path $vpkFolder 'tools')
    if ($actualTools -ne $vpkToolsSha256) {
        Fail "vpk $vpkVersion's extracted files have SHA-256 $actualTools, not the pinned $vpkToolsSha256, so it was not run"
    }

    # DEV-15: what publish.ps1 has just published, with its privacy scan passed where DEV-6 asks for one.
    $publishArguments = @('-NoProfile', '-File', (Join-Path $PSScriptRoot 'publish.ps1'))
    if ($Runner) { $publishArguments += '-Runner' }
    $publish = @(& pwsh @publishArguments 2>&1 | ForEach-Object { "$_" })
    $publishExit = $LASTEXITCODE
    if ($publishExit -ne 0) {
        $publish | ForEach-Object { Write-Host "  $_" }
        Fail 'the publish failed, so nothing was packed' $publishExit
    }

    # DEV-18: the publish above is without the transcript, and an executable whose version names it anyway is refused,
    # so that no release writes the player's words to a file (DATA-30).
    # A version that can't be read, or isn't this one's, fails too, so that the check never passes by default.
    foreach ($exe in 'Mags.exe', 'MagsUI.exe') {
        $productVersion = [string] (Get-Item (Join-Path $root "artifacts/publish/$exe")).VersionInfo.ProductVersion
        if (-not $productVersion.StartsWith("$version+", [StringComparison]::Ordinal)) {
            Fail "$exe's version is '$productVersion', not $version with its commit, so nothing was packed"
        }
        if ($productVersion -match '\.transcript|\+transcript') {
            Fail "$exe was built with the transcript ($productVersion), so nothing was packed"
        }
    }

    # What the folder held before, so that a release that fails keeps none of its files: the files it adds are deleted,
    # and those it changes, the feed's, are put back from a copy. Earlier packages are never rewritten.
    New-Item -ItemType Directory -Force $releases | Out-Null
    $before = @{}
    Get-ChildItem $releases -File | ForEach-Object { $before[$_.Name] = '{0}|{1}' -f $_.Length, $_.LastWriteTimeUtc.Ticks }
    $backup = Join-Path $root ('artifacts/scan/' + [IO.Path]::GetRandomFileName())
    New-Item -ItemType Directory -Force $backup | Out-Null
    Get-ChildItem $releases -File | Where-Object { $_.Extension -ne '.nupkg' } | Copy-Item -Destination $backup

    function Undo-Release {
        Get-ChildItem $releases -File | Where-Object { -not $before.ContainsKey($_.Name) } | Remove-Item -Force
        Get-ChildItem $backup -File | Copy-Item -Destination $releases -Force
    }

    # Set only once every scan has passed, so that a release left by any failure, an error thrown included, is undone.
    $kept = $false
    try {
        $publishFolder = Join-Path $root 'artifacts/publish'
        $packArguments = @(
            'vpk', '--skip-updates', 'pack',
            '--packId', $packId,
            '--packVersion', $version,
            '--packTitle', $packTitle,
            '--packDir', $publishFolder,
            '--mainExe', 'Mags.exe',
            '--outputDir', $releases,
            '--shortcuts', 'StartMenuRoot',
            '--framework', 'vcredist143-x64',
            '--runtime', 'win10.0.26100-x64',
            '--noPortable'
        )
        $pack = @(& dotnet @packArguments 2>&1 | ForEach-Object { "$_" })
        if ($LASTEXITCODE -ne 0) {
            $pack | Select-Object -Last 15 | ForEach-Object { Write-Host "  $_" }
            Fail "vpk could not pack version $version, and the release's files were removed"
        }

        # DEV-16: on the developer's PC, every file the pack wrote or changed, as a file, and each full package entry
        # by entry.
        $written = @(Get-ChildItem $releases -File | Where-Object {
                -not $before.ContainsKey($_.Name) -or $before[$_.Name] -ne ('{0}|{1}' -f $_.Length, $_.LastWriteTimeUtc.Ticks)
            })
        $full = Join-Path $releases "$packId-$version-full.nupkg"
        $setup = Join-Path $releases "$packId-win-Setup.exe"
        if (-not (Test-Path -LiteralPath $full) -or -not (Test-Path -LiteralPath $setup)) {
            Fail "vpk wrote no full package or installer for version $version, and the release's files were removed"
        }

        # In this process, so that the paths reach -Path as an array; each script's exit sets $LASTEXITCODE.
        if (-not $Runner) {
            $scan = @(& (Join-Path $PSScriptRoot 'check-privacy.ps1') -Path ($written | ForEach-Object { $_.FullName }) 6>&1 2>&1 | ForEach-Object { "$_" })
            $scanExit = $LASTEXITCODE
            if ($scanExit -eq 0) {
                $scan = @(& (Join-Path $PSScriptRoot 'check-package.ps1') -Path $full 6>&1 2>&1 | ForEach-Object { "$_" })
                $scanExit = $LASTEXITCODE
            }
            if ($scanExit -ne 0) {
                $scan | ForEach-Object { Write-Host "  $_" }
                Fail "version $version did not pass the privacy scan, so none of its files were kept"
            }
        }
        $kept = $true
    }
    finally {
        if (-not $kept) { Undo-Release }
        Remove-Item $backup -Recurse -Force -ErrorAction SilentlyContinue
    }

    Write-Host ("pack ok: artifacts/releases, {0} {1}, {2} {3:F1} MB, full package {4:F1} MB, {5} file(s) written ({6:F0} s)" -f
        $packId, $version, (Split-Path -Leaf $setup), ((Get-Item $setup).Length / 1MB), ((Get-Item $full).Length / 1MB),
        $written.Count, $watch.Elapsed.TotalSeconds) -ForegroundColor Green
    exit 0
}
finally {
    Pop-Location
}
