# Installs the packaged OddPDFs, uses it, updates it and removes it again. For the machines of GitHub, which have
# nobody's files.
#
#   scripts/windows/try.ps1 -Setup <setup.exe> -Newer <folder with a newer version> -Version <its version> -Pictures <folder>
param(
    [Parameter(Mandatory)] [string] $Setup,
    [Parameter(Mandatory)] [string] $Newer,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Pictures
)

$ErrorActionPreference = 'Stop'
$data = Join-Path $env:APPDATA 'OddPDFs'
$app = Join-Path $env:LOCALAPPDATA 'JasperDevs.OddPDFs'
$program = Join-Path $app 'current\OddPDFs.exe'
$check = Join-Path $data 'logs\check.txt'
$guide = (Resolve-Path 'samples/Garden guide.pdf').Path
if ((Test-Path $data) -or (Test-Path $app)) { throw "OddPDFs is already in use here: $data, $app" }
New-Item -ItemType Directory -Force $Pictures | Out-Null
# A .NET that the machine has for building must not be the one that is found: nobody has these.
Get-ChildItem Env:DOTNET_ROOT* | Remove-Item

function Stop-App {
    Get-Process OddPDFs -ErrorAction Ignore | Stop-Process -Force
    while (Get-Process OddPDFs -ErrorAction Ignore) { Start-Sleep -Milliseconds 100 }
}

function Invoke-App([string[]] $arguments, [int] $expected = 0) {
    $quoted = $arguments | ForEach-Object { if ($_ -match ' ') { "`"$_`"" } else { $_ } }
    $run = Start-Process $program -ArgumentList $quoted -PassThru
    if (-not $run.WaitForExit(90000)) { ./scripts/screen.ps1 (Join-Path $Pictures 'stuck.png'); throw "It did not end: $arguments" }
    if (Test-Path $check) { Get-Content $check | Write-Host }
    if ($run.ExitCode -ne $expected) {
        Get-ChildItem (Join-Path $data 'logs') -ErrorAction Ignore | Get-Content -Tail 40 | Write-Host
        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 1, 2; StartTime = (Get-Date).AddMinutes(-5) } -ErrorAction Ignore | Select-Object -First 3 | ForEach-Object { Write-Host $_.Message }
        throw "It ended with $($run.ExitCode): $arguments"
    }
}

$run = Start-Process $Setup -ArgumentList '--silent' -Wait -PassThru
if ($run.ExitCode -ne 0 -or -not (Test-Path $program)) { throw "Setup ended with $($run.ExitCode)." }
# Silent as it was, setup doesn't start it.
Stop-App
Start-Process $program
Start-Sleep 12
./scripts/screen.ps1 (Join-Path $Pictures '1-first-start.png')
Stop-App
$with = Get-Item 'HKCU:\Software\Classes\.pdf\OpenWithProgids' -ErrorAction Ignore
if (-not $with -or $with.Property -notcontains 'OddPDFs.pdf') { throw 'It is not in "Open with".' }
$shortcut = Get-ChildItem ([Environment]::GetFolderPath('Programs')) -Recurse -Filter 'OddPDFs.lnk'
if (-not $shortcut) { throw 'It is not in the Start menu.' }

# The command, in a terminal that was opened after setup.
$command = Join-Path $app 'current\command'
function Get-Path { [string](Get-Item 'HKCU:\Environment').GetValue('Path', '', 'DoNotExpandEnvironmentNames') -split ';' }
function Invoke-Command-Line([string] $line, [int] $expected = 0) {
    $before = $env:Path
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User')
    $said = cmd /d /c "$line 2>&1"
    $code = $LASTEXITCODE
    $env:Path = $before
    Write-Host "> $line`n$($said -join "`n")"
    if ($code -ne $expected) { throw "It ended with ${code}: $line" }
    if (Get-Process OddPDFs -ErrorAction Ignore) { throw "It left the app open: $line" }
    $said
}
if ((Get-Path) -notcontains $command) { throw 'oddpdfs is not on the path after setup.' }
$work = New-Item -ItemType Directory -Force (Join-Path $env:RUNNER_TEMP 'command')
Invoke-Command-Line 'oddpdfs --version'
$clock = [Diagnostics.Stopwatch]::StartNew(); Invoke-Command-Line "oddpdfs info `"$guide`"" | Out-Null; Write-Host "$($clock.ElapsedMilliseconds) ms"
Invoke-Command-Line "oddpdfs extract `"$guide`" --pages 2 -o - | oddpdfs info - --json" | Select-String '"pages":1' -Quiet | ForEach-Object { if (-not $_) { throw 'The pipe did not work.' } }
# These the app does, without a window.
Invoke-Command-Line "oddpdfs sign `"$guide`" --text `"Jane Doe`" -o `"$work\signed.pdf`" --at 100,600"
Invoke-Command-Line "oddpdfs write `"$guide`" --text Hello --at 100,100 -o `"$work\written.pdf`""
Invoke-Command-Line "oddpdfs languages"
if (Get-Printer 'Microsoft Print to PDF' -ErrorAction Ignore) { Invoke-Command-Line "oddpdfs print `"$guide`" --printer `"Microsoft Print to PDF`" --pages 1 -o `"$work\printed.pdf`" --yes" }
# The settings are those of the window.
Invoke-Command-Line 'oddpdfs settings name "Jane Doe"'
if (-not (Select-String 'Jane Doe' (Join-Path $data 'settings.json') -Quiet)) { throw 'The command has other settings than the window.' }
Invoke-Command-Line 'oddpdfs settings use-in-terminal off'
if ((Get-Path) -contains $command) { throw 'It is still on the path after the switch.' }
$env:Path += ";$command"; oddpdfs settings use-in-terminal on
if ((Get-Path) -notcontains $command) { throw 'It is not on the path after the switch.' }
# A portable copy leaves the path alone, and keeps its settings beside itself.
$portable = Join-Path $env:RUNNER_TEMP 'portable'
Expand-Archive (Join-Path (Split-Path $Setup) ((Split-Path $Setup -Leaf) -replace 'Setup', 'Portable' -replace 'exe$', 'zip')) $portable
& "$portable\current\command\oddpdfs.exe" settings name Portable
if (-not (Test-Path "$portable\OddPDFs Data\settings.json")) { throw 'The portable copy keeps its settings somewhere else.' }
if ((Get-Path) -match 'portable') { throw 'The portable copy went on the path.' }

foreach ($n in 1..3) { Write-Host "Start $n"; Invoke-App '--check', $guide }
if (-not (Select-String 'can_update True' $check -Quiet)) { throw 'It does not know that it can update itself.' }

# As the button in Settings: look for it, load it, end, put it in place, start it.
$server = Start-Process python -ArgumentList '-m', 'http.server', '8123', '--bind', '127.0.0.1', '--directory', "`"$Newer`"" -PassThru -WindowStyle Hidden
for ($i = 0; $i -lt 60; $i++) { try { $null = Invoke-WebRequest http://127.0.0.1:8123/ -TimeoutSec 5; break } catch { Start-Sleep 1 } }
Invoke-App '--check-update', '--update-source', 'http://127.0.0.1:8123', $guide
if (-not (Select-String "update $([regex]::Escape($Version))" $check -Quiet)) { throw "It did not find $Version." }
for ($i = 0; $i -lt 90 -and -not (Get-Process OddPDFs -ErrorAction Ignore); $i++) { Start-Sleep 1 }
Start-Sleep 8
./scripts/screen.ps1 (Join-Path $Pictures '2-after-the-update.png')
if (-not (Get-Process OddPDFs -ErrorAction Ignore)) { throw 'It did not start again after the update.' }
Stop-App
Invoke-App @('--check-update', '--update-source', 'http://127.0.0.1:8123', $guide) 4
Stop-Process $server
if (@((Get-Path) -eq $command).Count -ne 1) { throw 'oddpdfs is not on the path once after the update.' }
Invoke-Command-Line 'oddpdfs --version'

$run = Start-Process (Join-Path $app 'Update.exe') -ArgumentList 'uninstall', '--silent' -Wait -PassThru
Start-Sleep 3
if (Test-Path $program) { throw 'The program is still there after removing it.' }
if ((Get-Item 'HKCU:\Software\Classes\.pdf\OpenWithProgids' -ErrorAction Ignore).Property -contains 'OddPDFs.pdf') { throw 'It is still in "Open with".' }
if ((Get-Path) -contains $command) { throw 'oddpdfs is still on the path.' }
if (Get-ChildItem ([Environment]::GetFolderPath('Programs')) -Recurse -Filter 'OddPDFs.lnk') { throw 'It is still in the Start menu.' }
if (-not (Test-Path $guide)) { throw 'A file is gone.' }
"Installed, started, updated to $Version and removed."
