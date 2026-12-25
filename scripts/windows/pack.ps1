# Builds OddPDFs for Windows and makes the installer, the portable copy and the files automatic updates use.
#
#   scripts/windows/pack.ps1 win-x64|win-arm64 <folder for the result> [-Version 1.2.3]
#
# Needs the .NET SDK and "dotnet tool install -g vpk --version 0.0.1298". Signs when WINDOWS_SIGN_THUMBPRINT names a
# certificate of this user. -Version makes a package that says it is that version, which the test of updates needs.
param(
    [Parameter(Mandatory)] [ValidateSet('win-x64', 'win-arm64')] [string] $Rid,
    [Parameter(Mandatory)] [string] $Out,
    [string] $Version
)

$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../..')
if (-not $Version) { $Version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version }
$processor = $Rid -replace '^win-', ''
$publish = "artifacts/build-$Rid/publish"
New-Item -ItemType Directory -Force $Out | Out-Null
if (-not (Test-Path $publish)) {
    dotnet publish src/OddPdfs/OddPdfs.csproj -c Release -r $Rid -p:PublishSingleFile=true -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'It could not be built.' }
    # What people type in a terminal. In a folder of its own, because Windows takes its name for the same as that of the app.
    dotnet publish src/OddPdfs.Cli/OddPdfs.Cli.csproj -c Release -r $Rid -p:PublishSingleFile=true -p:BesideTheApp=true -o $publish/command
    if ($LASTEXITCODE -ne 0) { throw 'The command could not be built.' }
    # Only needed to look for mistakes.
    Get-ChildItem $publish -Recurse -Filter *.pdb | Remove-Item
}
# The licenses of everything in the package go with it.
Copy-Item LICENSE, THIRD-PARTY-NOTICES.md $publish

$options = @('pack', '--packId', 'JasperDevs.OddPDFs', '--packVersion', $Version, '--packDir', $publish, '--mainExe', 'OddPDFs.exe',
    '--packTitle', 'OddPDFs', '--packAuthors', 'jasperdevs', '--icon', 'src/OddPdfs/Assets/oddpdfs.ico', '--channel', $Rid, '--runtime', $Rid,
    '--releaseNotes', 'docs/CHANGELOG.md', '--outputDir', $Out,
    # What setup and updates install when it is missing.
    '--framework', "net10.0-$processor-desktop")
if ($env:WINDOWS_SIGN_THUMBPRINT) {
    $options += @('--signParams', "/fd SHA256 /sha1 $env:WINDOWS_SIGN_THUMBPRINT /tr https://timestamp.digicert.com /td SHA256")
}
vpk @options
if ($LASTEXITCODE -ne 0) { throw "Velopack failed ($LASTEXITCODE)." }
# These names stay the same in every release, so that links to the newest one work.
Move-Item (Join-Path $Out 'JasperDevs.OddPDFs*-Setup.exe') (Join-Path $Out "App-OddPDFs-Setup-$processor.exe") -Force
Move-Item (Join-Path $Out 'JasperDevs.OddPDFs*-Portable.zip') (Join-Path $Out "App-OddPDFs-Portable-$processor.zip") -Force
python scripts/release/tidy.py $Out $Rid $Version
if ($LASTEXITCODE -ne 0) { throw 'The files for updates are not complete.' }
Get-ChildItem $Out | Format-Table Length, Name
