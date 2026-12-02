<#
.SYNOPSIS
  Convert your own decrypted dump of Astro's Playroom (PPSA01325, 01.905.000) with AnyKyty into
  Output\anykyty\AstroPlayroom.exe, applying the game patches in Source\patches\PPSA01325.toml.

.DESCRIPTION
  1. unwrap eboot.bin and sce_module\*.prx (fSELF containers) into Build\elf-input with AnyKyty's
     tools\unwrap_self.py, which refuses encrypted inputs
  2. make the text-segment tail file-backed for the timestep code cave (Tools\prepare_eboot.py)
  3. relink to a Windows PE (--windows --registry --to-intel --patches ...)
  4. copy the system libraries and toolchain runtime DLLs, assemble app0 (small files copied,
     data directories as junctions to the dump), copy Noto substitute fonts if present
  The dump is only read. Its location is "dumpDir" in astro.paths.local.json (or astro.paths.json).
#>
param([switch]$NoToIntel)
$ErrorActionPreference = 'Continue'
$Root = Split-Path -Parent $PSScriptRoot
$B = "$Root\Build\anykyty"
$Src = "$Root\References\simnJS_AnyKyty"
$In = "$Root\Build\elf-input"
$Out = "$Root\Output\anykyty"
$Cfg = Get-Content "$Root\astro.paths.json" -Raw | ConvertFrom-Json
if (Test-Path "$Root\astro.paths.local.json") {
    $local = Get-Content "$Root\astro.paths.local.json" -Raw | ConvertFrom-Json
    foreach ($prop in $local.PSObject.Properties) { $Cfg | Add-Member -NotePropertyName $prop.Name -NotePropertyValue $prop.Value -Force }
}
$Dump = $Cfg.dumpDir -replace '/', '\'
if (-not (Test-Path "$Dump\eboot.bin")) { throw "No eboot.bin in '$Dump': set dumpDir in astro.paths.local.json" }
if (-not (Test-Path "$B\core\relinker\relinker.exe")) { throw 'relinker missing: run Tools\build_anykyty.ps1 first' }
function Assert-Ok([string]$What) { if ($LASTEXITCODE -ne 0) { throw "$What failed (exit $LASTEXITCODE)" } }

python -I "$Root\Tools\check_dump.py" $Dump
New-Item -ItemType Directory -Force "$In\sce_module", "$Out\libs" | Out-Null
python -I "$Src\tools\unwrap_self.py" "$Dump\eboot.bin" "$In\eboot.elf"; Assert-Ok 'unwrap eboot.bin'
Get-ChildItem "$Dump\sce_module" -Filter '*.prx' -ErrorAction SilentlyContinue | ForEach-Object {
    python -I "$Src\tools\unwrap_self.py" $_.FullName "$In\sce_module\$($_.Name)"; Assert-Ok "unwrap $($_.Name)"
}
python -I "$Root\Tools\prepare_eboot.py" "$In\eboot.elf"; Assert-Ok 'prepare_eboot'

$env:PATH = "$Root\Tools\toolchains\winlibs\mingw64\bin;$env:PATH"
$rl = @('--windows', '--registry', '--patches', "$Root\Source\patches\PPSA01325.toml")
if (-not $NoToIntel) { $rl += '--to-intel' }   # Zen 2-only instructions -> Intel-compatible sequences
& "$B\core\relinker\relinker.exe" @rl "$In\eboot.elf" "$Out\AstroPlayroom.exe" *>&1 | Tee-Object "$Root\Logs\relink_anykyty.log" | Select-Object -Last 4
Assert-Ok 'relink'

Copy-Item "$B\core\libs\libs\*.prx" "$Out\libs\" -Force
Get-ChildItem "$B\core\libs\libs\*.dll" -ErrorAction SilentlyContinue | Copy-Item -Destination "$Out\libs\" -Force
foreach ($d in 'libgcc_s_seh-1.dll', 'libstdc++-6.dll', 'libwinpthread-1.dll') { Copy-Item "$Root\Tools\toolchains\winlibs\mingw64\bin\$d" "$Out\libs\" -Force }

$App0 = "$Out\app0"
New-Item -ItemType Directory -Force $App0 | Out-Null
Copy-Item "$Dump\eboot.bin" "$App0\" -Force
Copy-Item "$Dump\sce_sys" "$App0\" -Recurse -Force
Get-ChildItem $Dump -Directory | Where-Object { $_.Name -notin 'sce_sys', 'sce_module' } | ForEach-Object {
    if (-not (Test-Path "$App0\$($_.Name)")) { New-Item -ItemType Junction -Path "$App0\$($_.Name)" -Target $_.FullName | Out-Null }
}
Get-ChildItem $Dump -File | Where-Object { $_.Name -ne 'eboot.bin' -and $_.Length -lt 64MB } | ForEach-Object { Copy-Item $_.FullName "$App0\" -Force }

# Keyboard and mouse profile (PC-style controls); AnyKyty reads it from beside the executable.
Copy-Item "$Root\Source\input\anyps5-input.PPSA01325.ini" "$Out\" -Force

# The game opens the console's system font sets; without them it stops at boot. Noto Sans (SIL OFL) substitutes
# go in Output\anykyty\anyps5-fonts (see BUILD.md); Tools\fonts is used as a source when it exists.
if ((Test-Path "$Root\Tools\fonts") -and -not (Test-Path "$Out\anyps5-fonts")) { Copy-Item "$Root\Tools\fonts" "$Out\anyps5-fonts" -Recurse }
if (-not (Get-ChildItem "$Out\anyps5-fonts\NotoSans-Regular.ttf" -ErrorAction SilentlyContinue)) { Write-Warning 'Noto Sans fonts missing in Output\anykyty\anyps5-fonts (see BUILD.md)' }
"Done: $Out\AstroPlayroom.exe"
