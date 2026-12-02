<#
.SYNOPSIS
  Check that PlayroomNative.exe's C# port of unwrap_self.py and prepare_eboot.py writes exactly the same bytes as the
  Python originals, for eboot.bin and every sce_module\*.prx of your dump. The dump is only read.
#>
param([string]$DumpDir, [string]$Work = (Join-Path $env:TEMP 'playroomnative-unwrap-check'))
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
if (-not $DumpDir) {
    $cfg = Get-Content "$Root\astro.paths.json" -Raw | ConvertFrom-Json
    if (Test-Path "$Root\astro.paths.local.json") { $cfg = Get-Content "$Root\astro.paths.local.json" -Raw | ConvertFrom-Json }
    $DumpDir = $cfg.dumpDir -replace '/', '\'
}
$Exe = Join-Path $Root 'PlayroomNative.exe'
$Unwrap = Join-Path $Root 'References\simnJS_AnyKyty\tools\unwrap_self.py'
New-Item -ItemType Directory -Force "$Work\py", "$Work\cs" | Out-Null
$inputs = @(Get-Item (Join-Path $DumpDir 'eboot.bin')) + @(Get-ChildItem (Join-Path $DumpDir 'sce_module') -Filter *.prx -ErrorAction SilentlyContinue)
$failures = 0
foreach ($file in $inputs) {
    $name = if ($file.Name -eq 'eboot.bin') { 'eboot.elf' } else { $file.Name }
    & python -I $Unwrap $file.FullName "$Work\py\$name" | Out-Null
    $p = Start-Process -FilePath $Exe -ArgumentList '--unwrap', "`"$($file.FullName)`"", "`"$Work\cs\$name`"" -Wait -PassThru -NoNewWindow
    if ($p.ExitCode -ne 0) { "FAIL  ${name}: the C# unwrap exited with $($p.ExitCode)"; $failures++; continue }
    if ($name -eq 'eboot.elf') {
        & python -I (Join-Path $Root 'Tools\prepare_eboot.py') "$Work\py\$name" | Out-Null
        $p = Start-Process -FilePath $Exe -ArgumentList '--prepare-eboot', "`"$Work\cs\$name`"" -Wait -PassThru -NoNewWindow
        if ($p.ExitCode -ne 0) { "FAIL  ${name}: the C# prepare step exited with $($p.ExitCode)"; $failures++; continue }
    }
    $a = (Get-FileHash "$Work\py\$name").Hash; $b = (Get-FileHash "$Work\cs\$name").Hash
    if ($a -eq $b) { "same  $name  $((Get-Item "$Work\cs\$name").Length) bytes  $($a.Substring(0, 16))" } else { "DIFF  $name"; $failures++ }
}
Remove-Item -Recurse -Force $Work
if ($failures) { "$failures file(s) differ"; exit 1 } else { 'all identical' }
