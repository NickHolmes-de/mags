<#
.SYNOPSIS
Publishes the app's two NativeAOT executables for win-x64, printing only what needs reading.

.DESCRIPTION
Serves CLAUDE.md "Build and Test", ADR 0001, ADR 0043 and the conventions' `publish` and `version-stamp` extras.
Runs dotnet publish with NativeAOT on src/Backend/Mags, the background app, and on src/UI/MagsUI, the UI
executable, into artifacts/publish/ (or -Output), which it empties first so that nothing of an earlier publish stays.
The version is the one Directory.Build.props stamps on both: <Version> and the commit, with .transcript after it for
a build with the transcript (-Transcript) and .dirty after that for uncommitted changes to tracked files. The documentation files stay out of the output (Directory.Build.props), and so
do the symbols, so that the output is the two executables, Avalonia's native DLLs (Skia, HarfBuzz and ANGLE), the
speech-to-text's and SQLite's DLLs, and THIRD-PARTY-NOTICES.txt, the one
documentation file shipped, which MagsUI.csproj publishes and the script checks is there
(docs/app-ui.md). Fails on any warning, the AOT and trim ones
included, since a warning there means an executable may not run. Copies whisper.cpp's DLLs beside the executable (ADR
0013): whisper.dll, ggml.dll, ggml-base.dll and the ggml-cpu-*.dll variants of the release pinned below,
downloaded into artifacts/tools/ if absent and verified by the zip's SHA-256 (DEV-10); the app checks each DLL
against its own pin before it loads one (DEV-13). Copies
SQLite's sqlite3.dll (ADR 0031), which get-sqlite.ps1 downloads and checks by the zip's and the DLL's SHA-256. Then scans
each executable with check-privacy.ps1 -Path, and fails when the scan finds a detail of the developer's or can't run,
so that a published executable is one that passed it (DEV-6). With -Runner, for the release workflow on one of
GitHub's hosted runners, it skips that scan, which binds only a build on the developer's PC (ADR 0056), and it refuses
-Runner anywhere else. Prints one summary line when it passes. Changes only the output folder and artifacts/tools/.

.EXAMPLE
pwsh scripts/publish.ps1
Publishes to artifacts/publish/.

.EXAMPLE
pwsh scripts/publish.ps1 -Output C:\Temp\mags
Publishes to another folder, which is emptied first.

.EXAMPLE
pwsh scripts/publish.ps1 -Transcript
Publishes the developer's build that writes the transcript of each exchange (docs/app-files.md "The Transcript",
DATA-30): it defines TRANSCRIPT and stamps .transcript on the version, and scripts/pack.ps1 refuses it (DEV-18).

.EXAMPLE
./scripts/publish.ps1 -Runner
In the release workflow, through scripts/pack.ps1 -Runner: publishes without the privacy scan.

.NOTES
Exits 0 when both executables were published without a warning and passed the privacy scan, 1 when a publish
failed or warned, the scan found something or could not run, or -Runner was given off a GitHub-hosted runner, 2 when the
C++ build tools NativeAOT links with are missing ("Desktop development with C++" in Visual Studio's installer).
#>
param(
    # The folder to publish into, relative to the repository's root unless absolute. It is emptied first.
    [string] $Output = 'artifacts/publish',

    # Builds with the transcript (DATA-30): for the developer's own play, never for a release (DEV-18).
    [switch] $Transcript,

    # On a GitHub-hosted runner only: no privacy scan, since every input is public already (ADR 0056).
    [switch] $Runner
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$rootPrefix = $root.TrimEnd('\') + '\'
# The background app, then the UI executable, each with the name of the executable it publishes.
$projects = [ordered]@{
    'src/Backend/Mags/Mags.csproj' = 'Mags.exe'
    'src/UI/MagsUI/MagsUI.csproj'                    = 'MagsUI.exe'
}
$folder = [IO.Path]::GetFullPath($Output, $root)

# whisper.cpp's release, as src/Backend/Mags.Voice/Recognition/SpeechFiles.cs pins it. To move to a newer one,
# take its whisper-bin-x64.zip's SHA-256 and each DLL's into that file too.
$whisperRelease = 'b5907'
$whisperSha256 = 'ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b'

function Shorten([string] $line) {
    $line.Replace($rootPrefix, '') -replace '\s+\[[^\]]+\.csproj[^\]]*\]$', ''
}

# The release's Release folder, downloaded and extracted once into artifacts/tools/, and never committed.
function Get-WhisperFolder {
    $tools = Join-Path $root "artifacts/tools/whisper-$whisperRelease"
    $bin = Join-Path $tools 'bin'
    if (Test-Path (Join-Path $bin 'whisper.dll')) { return $bin }
    New-Item -ItemType Directory -Force $tools | Out-Null
    $zip = Join-Path $tools 'whisper-bin-x64.zip'
    Invoke-WebRequest "https://github.com/ggml-org/whisper.cpp/releases/download/$whisperRelease/whisper-bin-x64.zip" -OutFile $zip
    $actual = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($actual -ne $whisperSha256.ToUpperInvariant()) {
        Remove-Item $zip
        throw "whisper.cpp $whisperRelease's download has SHA-256 $actual, not the pinned $whisperSha256"
    }
    $extracted = Join-Path $tools 'extracted'
    Expand-Archive $zip -DestinationPath $extracted -Force
    Move-Item (Join-Path $extracted 'Release') $bin
    Remove-Item $extracted -Recurse -Force
    Remove-Item $zip
    return $bin
}

Push-Location $root
try {
    $watch = [Diagnostics.Stopwatch]::StartNew()

    if ($Runner -and ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted')) {
        Write-Host 'publish FAILED: -Runner is only for the release workflow on a GitHub-hosted runner' -ForegroundColor Red
        exit 1
    }

    # A folder that is not under the repository's artifacts is never emptied, so that a wrong -Output
    # can't delete anything else.
    $artifacts = [IO.Path]::GetFullPath('artifacts', $root).TrimEnd('\') + '\'
    if (-not $folder.StartsWith($artifacts, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path $folder) -and @(Get-ChildItem $folder -Force).Count -gt 0) {
        Write-Host "publish FAILED: $folder is not empty and is not under artifacts/, so it is not emptied" -ForegroundColor Red
        exit 1
    }
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }

    # SQLite's DLL (ADR 0031), fetched and checked by get-sqlite.ps1 as check.ps1 fetches it, before the build, since
    # Mags.Store's build fails without it in artifacts/tools/, as on a fresh checkout.
    try {
        $sqlite = & (Join-Path $PSScriptRoot 'get-sqlite.ps1')
    }
    catch {
        Write-Host "publish FAILED: SQLite's DLL can't be fetched: $($_.Exception.Message)" -ForegroundColor Red
        exit 1
    }

    # Both into the one folder, so that the background app starts the UI executable from beside its own. Both are
    # given the transcript's switch alike, so that their versions match.
    $transcriptSwitch = if ($Transcript) { '-p:Transcript=true' } else { '-p:Transcript=false' }
    foreach ($project in $projects.Keys) {
        $log = @(dotnet publish $project --configuration Release --runtime win-x64 --output $folder --nologo --verbosity quiet -tl:off -p:DebugType=none -p:DebugSymbols=false $transcriptSwitch 2>&1 | ForEach-Object { "$_" })
        $exit = $LASTEXITCODE
        $problems = @($log | Where-Object { $_ -match '(error|warning)( [A-Z]+\d+)?:' -or $_ -match '\b(error|warning) [A-Z]+\d+' } | Select-Object -Unique | ForEach-Object { Shorten $_ })
        $problems | ForEach-Object { Write-Host "  $_" }

        if ($exit -ne 0 -and ($log -match 'linker not found|vswhere|Platform linker')) {
            Write-Host 'publish FAILED: the C++ build tools are missing: install "Desktop development with C++" in the Visual Studio installer' -ForegroundColor Red
            exit 2
        }
        if ($exit -ne 0) {
            if ($problems.Count -eq 0) { $log | Select-Object -Last 15 | ForEach-Object { Write-Host "  $(Shorten $_)" } }
            Write-Host ("publish FAILED: {0} ({1:F0} s)" -f $project, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
            exit 1
        }
        if ($problems.Count -gt 0) {
            Write-Host ("publish FAILED: {0}, {1} warnings ({2:F0} s)" -f $project, $problems.Count, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
            exit 1
        }
    }

    # NativeAOT writes its native symbols beside the executable whatever DebugType says, and SkiaSharp's and
    # HarfBuzzSharp's packages carry theirs.
    Get-ChildItem $folder -Filter *.pdb | Remove-Item -Force

    # The speech-to-text's DLLs, and none of the release's others (its tools, llama.dll, parakeet.dll, SDL2.dll).
    try {
        $whisper = Get-WhisperFolder
    }
    catch {
        Write-Host "publish FAILED: whisper.cpp's DLLs can't be fetched: $($_.Exception.Message)" -ForegroundColor Red
        exit 1
    }
    Get-ChildItem $whisper -File | Where-Object { $_.Name -in 'whisper.dll', 'ggml.dll', 'ggml-base.dll' -or $_.Name -like 'ggml-cpu-*.dll' } |
        Copy-Item -Destination $folder

    # SQLite's DLL, fetched before the build.
    Copy-Item $sqlite -Destination $folder

    # The third-party notices, the one documentation file shipped, which MagsUI.csproj publishes beside the
    # executables and About shows (docs/app-ui.md "The Settings Window").
    if (-not (Test-Path (Join-Path $folder 'THIRD-PARTY-NOTICES.txt'))) {
        Write-Host 'publish FAILED: THIRD-PARTY-NOTICES.txt was not published beside the executables' -ForegroundColor Red
        exit 1
    }

    $files = @(Get-ChildItem $folder -File)
    $sizes = @()
    $versions = @()
    foreach ($name in $projects.Values) {
        $exe = Join-Path $folder $name
        if (-not (Test-Path $exe)) {
            Write-Host "publish FAILED: $exe was not produced" -ForegroundColor Red
            exit 1
        }
        # DEV-6: each executable is scanned for the developer's details before it can be shared, so that a path the
        # build's PathMap misses (DEV-5) is still caught. Not on a runner, which builds from public inputs alone.
        if (-not $Runner) {
            $scan = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'check-privacy.ps1') -Path $exe 2>&1 | ForEach-Object { "$_" })
            if ($LASTEXITCODE -ne 0) {
                $scan | ForEach-Object { Write-Host "  $_" }
                Write-Host "publish FAILED: $name did not pass the privacy scan, so it must not be shared" -ForegroundColor Red
                exit 1
            }
        }
        $sizes += '{0} {1:F1} MB' -f $name, ((Get-Item $exe).Length / 1MB)
        $versions += (Get-Item $exe).VersionInfo.ProductVersion
    }
    # Both are stamped from one Directory.Build.props, so a difference means one build is stale.
    if (@($versions | Select-Object -Unique).Count -ne 1) {
        Write-Host "publish FAILED: the executables' versions differ: $($versions -join ', ')" -ForegroundColor Red
        exit 1
    }
    Write-Host ("publish ok: {0}, {1} file(s), {2}, version {3} ({4:F0} s)" -f $Output, $files.Count, ($sizes -join ', '), $versions[0], $watch.Elapsed.TotalSeconds) -ForegroundColor Green
    exit 0
}
finally {
    Pop-Location
}
