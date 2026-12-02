<#
.SYNOPSIS
  Repeatable benchmark without a controller: starts Output\anykyty\AstroPlayroom.exe with a scripted pad
  (APS5_PAD_INPUT_FILE + AnyKyty tools\pad_input.py), skips the opening, picks CONTINUE, waits until a
  gameplay level is loaded and settled, pans the camera with the right stick while sampling, then quits
  normally (so the pipeline cache is kept). Results come from AnyKyty's flip telemetry and [kyty-frames] lines.

.EXAMPLE
  powershell -File Tools\bench_anykyty.ps1 -Name base
  powershell -File Tools\bench_anykyty.ps1 -Name async2 -Vars "KYTY_ASYNC_PIPELINES=2"
  Results are appended to Logs\bench_anykyty.txt.
#>
param(
    [string]$Name = 'bench',
    [string]$Vars = '',                  # "KEY=VALUE;KEY=VALUE" set for this run only
    [int]$SettleSec = 20,
    [int]$SampleSec = 40,
    [int]$BootTimeoutSec = 300,
    [string]$LevelPattern = 'LoadLevelResources: cpuplaza[a-z_0-9]*'
)
$ErrorActionPreference = 'Continue'
$Root = Split-Path -Parent $PSScriptRoot
$Out = "$Root\Output\anykyty"
$PadTool = "$Root\References\simnJS_AnyKyty\tools\pad_input.py"
$Stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$Dir = "$Root\Logs\bench_${Name}_$Stamp"
New-Item -ItemType Directory -Force $Dir | Out-Null
$Log = "$Dir\run.log"
$Pad = "$Dir\pad.cmd"

$envs = [ordered]@{ APS5_PAD_INPUT_FILE = $Pad; APS5_VIDEOOUT_TELEMETRY_DIR = $Dir }
foreach ($pair in ($Vars -split ';' | Where-Object { $_ -match '=' })) { $k, $v = $pair -split '=', 2; $envs[$k.Trim()] = $v.Trim() }
foreach ($k in $envs.Keys) { Set-Item "env:$k" $envs[$k] }

function Send-Pad([string]$Cmd) { $a = @($PadTool, $Pad) + ($Cmd -split ' '); & python -I @a | Out-Null }
function Get-LogText { if (Test-Path $Log) { [IO.File]::ReadAllText($Log) } else { '' } }

if (Get-Process AstroPlayroom -ErrorAction SilentlyContinue) { throw 'AstroPlayroom is already running' }
# cmd /c strips one pair of outer quotes, so the whole command line is wrapped in an extra pair.
Start-Process -FilePath cmd.exe -ArgumentList "/d /c `"`"$Out\AstroPlayroom.exe`" > `"$Log`" 2>&1`"" -WorkingDirectory $Out -WindowStyle Minimized | Out-Null
$t0 = Get-Date
$p = $null
while (-not $p -and ((Get-Date) - $t0).TotalSeconds -lt 30) { Start-Sleep -Milliseconds 500; $p = Get-Process AstroPlayroom -ErrorAction SilentlyContinue | Select-Object -First 1 }
if (-not $p) { throw 'AstroPlayroom did not start' }

$level = $null
while (-not $level) {
    Start-Sleep -Seconds 3
    if ($p.HasExited) { throw "game exited during boot (code $($p.ExitCode)); see $Log" }
    if (((Get-Date) - $t0).TotalSeconds -gt $BootTimeoutSec) { $p.CloseMainWindow() | Out-Null; throw 'boot timeout: no gameplay level loaded' }
    $txt = Get-LogText
    $m = [regex]::Matches($txt, $LevelPattern)
    if ($m.Count) { $level = $m[$m.Count - 1].Value }
    # Pressing before the opening starts races the haptics loader on slow disks.
    elseif ($txt -match 'LoadLevelResources: opening') { Send-Pad 'cross' }
}
$bootSec = ((Get-Date) - $t0).TotalSeconds
"level after {0:N0} s: {1}" -f $bootSec, $level
# Title menu: CONTINUE needs a moment before it accepts input, and entering the game asks for a swipe on the
# touchpad. Alternate Cross with a left-to-right swipe; extra presses in gameplay are only jumps.
function Send-Swipe {
    foreach ($x in 300, 700, 1100, 1500) { Send-Pad "release --touch $x 540 1 1 --hold-ms 150"; Start-Sleep -Milliseconds 120 }
    Send-Pad 'release --touch 1500 540 1 0 --hold-ms 100'   # ACTIVE 0 lifts the finger
}
foreach ($i in 1..6) { Start-Sleep -Seconds 2; Send-Pad 'cross'; Start-Sleep -Seconds 2; Send-Swipe }
Start-Sleep -Seconds $SettleSec

function Get-SteadyNs { [long]([Diagnostics.Stopwatch]::GetTimestamp() * (1e9 / [Diagnostics.Stopwatch]::Frequency)) }   # same clock as the telemetry t_ns
$winA = Get-SteadyNs
$tStart = Get-Date
$dir = 1
while (((Get-Date) - $tStart).TotalSeconds -lt $SampleSec) {
    if ($p.HasExited) { break }
    $x = if ($dir -gt 0) { 255 } else { 0 }
    Send-Pad "release --right-stick $x 128 --hold-ms 2500"   # pan the camera, alternating direction
    Start-Sleep -Milliseconds 3000
    $dir = -$dir
}
$tEnd = Get-Date
$winB = Get-SteadyNs
if (-not $p.HasExited) {
    $p.CloseMainWindow() | Out-Null
    if (-not $p.WaitForExit(30000)) { Write-Warning 'game did not quit within 30 s' }
}
Start-Sleep -Seconds 2

# Summary from the flip telemetry and the console log (window = the scripted camera panning).
"boot {0:N0} s" -f $bootSec
$rep = @("$PSScriptRoot\bench_report.py", $Dir, "--name", $Name, "--window-ns", $winA, $winB, "--append", "$Root\Logs\bench_anykyty.txt")
if ($Vars) { $rep += @("--vars", $Vars) }   # PowerShell 5.1 drops empty arguments to native programs
& python -I @rep
