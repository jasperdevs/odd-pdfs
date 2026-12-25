# Size, start and memory of OddPDFs next to OddSnap, on the same machine. For the machines of GitHub.
#
#   scripts/windows/measure.ps1 -Setup <setup of OddPDFs> -Other <setup of OddSnap>
param([Parameter(Mandatory)] [string] $Setup, [Parameter(Mandatory)] [string] $Other)

$ErrorActionPreference = 'Stop'
Get-ChildItem Env:DOTNET_ROOT* | Remove-Item
New-Item -ItemType Directory -Force "$env:APPDATA/OddSnap", "$env:APPDATA/OddPDFs" | Out-Null
'{"HasCompletedSetup":true}' | Set-Content "$env:APPDATA/OddSnap/settings.json"
'{"IsSetUp":true}' | Set-Content "$env:APPDATA/OddPDFs/settings.json"
$guide = (Resolve-Path 'samples/Garden guide.pdf').Path

function Measure-App([string] $name, [string] $setup, [string] $arguments, [string] $what) {
    $program = "$env:LOCALAPPDATA/JasperDevs.$name/current/$name.exe"
    if (-not (Test-Path $program)) { Start-Process $setup -ArgumentList '--silent' -Wait }
    $times = @()
    foreach ($n in 1..6) {
        Get-Process $name -ErrorAction Ignore | Stop-Process -Force
        Start-Sleep 2
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $run = if ($arguments) { Start-Process $program -ArgumentList $arguments -PassThru } else { Start-Process $program -PassThru }
        while ($run.MainWindowHandle -eq 0 -and $clock.Elapsed.TotalSeconds -lt 20) { Start-Sleep -Milliseconds 5; $run.Refresh() }
        $times += [int]$clock.Elapsed.TotalMilliseconds
    }
    Start-Sleep 12
    $run.Refresh()
    # The first start after setup reads everything from the disk.
    $usual = ($times[1..5] | Sort-Object)[2]
    '{0} ({1}): setup {2:0.0} MB, first start {3} ms, usual start {4} ms, private {5:0} MB, working set {6:0} MB' -f $name, $what, ((Get-Item $setup).Length / 1MB), $times[0], $usual, ($run.PrivateMemorySize64 / 1MB), ($run.WorkingSet64 / 1MB)
    Stop-Process $run -Force
}

Measure-App OddPDFs $Setup '' 'empty window'
Measure-App OddPDFs $Setup "`"$guide`"" 'with a file'
Measure-App OddSnap $Other 'settings' 'settings open'

# The command in the terminal, next to the app.
$command = "$env:LOCALAPPDATA/JasperDevs.OddPDFs/current/command/oddpdfs.exe"
foreach ($typed in @('--version'), @('info', $guide), @('printers')) {
    $times = foreach ($n in 1..9) { (Measure-Command { & $command @typed | Out-Null }).TotalMilliseconds }
    'oddpdfs {0}: {1:0} ms' -f $typed[0], ($times | Sort-Object)[4]
}
'oddpdfs: {0:0.0} MB on the disk' -f ((Get-Item $command).Length / 1MB)
