<#
.SYNOPSIS
Fetches SQLite's pinned sqlite3.dll into artifacts/tools/ and checks it, returning its path.

.DESCRIPTION
Serves ADR 0031 and DEV-10. Downloads sqlite.org's sqlite-dll-win-x64 zip of the version pinned below into
artifacts/tools/sqlite-<version>/ when the DLL is not there yet, checks the zip's SHA-256, extracts sqlite3.dll
alone, and checks the DLL's SHA-256, every time, so that a DLL changed after its download is caught too. Writes the
DLL's full path to the pipeline. Called by check.ps1 before the build, so that the build and the tests find the DLL
(src/Backend/Mags.Store/Mags.Store.csproj copies it into the output, and its build fails without it), and by
publish.ps1, before its build too, which then copies it beside the executable. Changes only artifacts/tools/sqlite-<version>/.

.EXAMPLE
pwsh scripts/get-sqlite.ps1
Prints the checked DLL's path.

.NOTES
Throws when the download fails or a hash differs; a zip that fails its check is deleted, and so is a DLL.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot

# SQLite's version, as src/Backend/Mags.Store/Sqlite/SqliteLibrary.cs and Mags.Store.csproj pin it (ADR 0031).
# To move to a newer one, take its zip's SHA-256 and the DLL's into that file too, and check the exports and compile
# options the ADR names again.
$version = '3540100'
$year = '2026'
$zipSha256 = 'f436f53ad8f965af43f3817b42c99c0689e6787f6b7ace208fe38dab7ffc4971'
$dllSha256 = '4b59d3cded9dc1608544160f3b4b10ac974c6ac0d6ffc23064e5f4c8dbd05aea'

$tools = Join-Path $root "artifacts/tools/sqlite-$version"
$dll = Join-Path $tools 'sqlite3.dll'

if (-not (Test-Path $dll)) {
    New-Item -ItemType Directory -Force $tools | Out-Null
    $zip = Join-Path $tools "sqlite-dll-win-x64-$version.zip"
    Invoke-WebRequest "https://www.sqlite.org/$year/sqlite-dll-win-x64-$version.zip" -OutFile $zip
    $actual = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($actual -ne $zipSha256.ToUpperInvariant()) {
        Remove-Item $zip
        throw "SQLite $version's download has SHA-256 $actual, not the pinned $zipSha256"
    }
    $extracted = Join-Path $tools 'extracted'
    Expand-Archive $zip -DestinationPath $extracted -Force
    Move-Item (Join-Path $extracted 'sqlite3.dll') $dll
    Remove-Item $extracted -Recurse -Force
    Remove-Item $zip
}

$actual = (Get-FileHash $dll -Algorithm SHA256).Hash
if ($actual -ne $dllSha256.ToUpperInvariant()) {
    Remove-Item $dll
    throw "SQLite $version's sqlite3.dll has SHA-256 $actual, not the pinned $dllSha256"
}
$dll
