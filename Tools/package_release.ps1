<#
.SYNOPSIS
  Make the Windows release package PlayroomNative-<version>-Windows-x64.zip (for GitHub releases and RecompLauncher).

.DESCRIPTION
  The package holds NO game files. It carries:
    PlayroomNative.exe, recomplauncher.json, README, LICENSE, THIRD_PARTY_NOTICES.md, SOURCE.txt
    runtime\relinker.exe and runtime\libs\   AnyKyty built from the pinned commit (GPL-2.0), with the MinGW runtime DLLs
    runtime\patches\, runtime\input\         the game patches and the keyboard/mouse profile
    runtime\fonts\                           Noto Sans substitutes for the console's system fonts (SIL OFL 1.1)
    licenses\                                license texts of AnyKyty, its third-party components, the MinGW runtime, Noto
  The player's PlayroomNative.exe converts their own dump with it (PlayroomNative.exe --prepare --game <dump>).
  Needs a finished AnyKyty build (Tools\build_anykyty.ps1); the fonts are downloaded and checked by Tools\get_fonts.ps1.
#>
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Src = "$Root\References\simnJS_AnyKyty"
$B = "$Root\Build\anykyty"
$name = "PlayroomNative-$Version-Windows-x64"
$stage = "$Root\Build\package\$name"
$zip = "$Root\Build\package\$name.zip"

foreach ($need in "$B\core\relinker\relinker.exe", "$B\core\libs\libs\libkernel.prx") {
    if (-not (Test-Path $need)) { throw "missing: $need (build AnyKyty first: Tools\build_anykyty.ps1)" }
}
$commit = (& git -C $Src rev-parse HEAD).Trim()
$own = (& git -C $Root rev-parse HEAD).Trim()
# The AnyKyty checkout may differ from the pinned commit only by the project's patches (Source\anykyty-patches).
. (Join-Path $PSScriptRoot 'anykyty_patches.ps1')
$patches = @(Get-ChildItem "$Root\Source\anykyty-patches\*.patch" -ErrorAction SilentlyContinue | Sort-Object Name)
Sync-AnyKytyPatches -Source $Src -Patches $patches -Verify

powershell -NoProfile -ExecutionPolicy Bypass -File "$Root\Tools\build_launcher.ps1" | Out-Host
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
New-Item -ItemType Directory -Force "$stage\runtime\libs", "$stage\runtime\patches", "$stage\runtime\input", "$stage\runtime\fonts", "$stage\licenses\third-party" | Out-Null

Copy-Item "$Root\PlayroomNative.exe", "$Root\Source\package\recomplauncher.json", "$Root\LICENSE", "$Root\THIRD_PARTY_NOTICES.md" $stage
Copy-Item "$B\core\relinker\relinker.exe" "$stage\runtime\"
if (-not (Test-Path "$B\zarextract.exe")) { throw "missing: $B\zarextract.exe (run Tools\build_anykyty.ps1)" }
Copy-Item "$B\zarextract.exe" "$stage\runtime\"   # reads dumps packed as .zar (ZArchive MIT-0, zstd BSD)
Get-ChildItem "$B\core\libs\libs" -File | Where-Object { $_.Extension -in '.prx', '.dll' } | Copy-Item -Destination "$stage\runtime\libs\"
foreach ($d in 'libgcc_s_seh-1.dll', 'libstdc++-6.dll', 'libwinpthread-1.dll') { Copy-Item "$Root\Tools\toolchains\winlibs\mingw64\bin\$d" "$stage\runtime\libs\" }
Copy-Item "$Root\Source\patches\PPSA01325.toml" "$stage\runtime\patches\"
Copy-Item "$Root\Source\patches\PPSA01325-dlss-*.toml" "$stage\runtime\patches\"
Copy-Item "$Root\Source\input\anyps5-input.PPSA01325.ini" "$stage\runtime\input\"
powershell -NoProfile -ExecutionPolicy Bypass -File "$Root\Tools\get_fonts.ps1" -Destination "$stage\runtime\fonts" | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'font download failed' }

# Licenses: AnyKyty itself, every third-party component in its tree, the MinGW runtime and the fonts.
Copy-Item "$Src\LICENSE" "$stage\licenses\AnyKyty-LICENSE.txt"
if ($patches.Count) {   # the changes made to AnyKyty, as GPL-2.0 section 2 asks
    New-Item -ItemType Directory -Force "$stage\licenses\anykyty-patches" | Out-Null
    $patches | Copy-Item -Destination "$stage\licenses\anykyty-patches\"
}
Copy-Item "$Root\Source\package\licenses\*" "$stage\licenses\"
Get-ChildItem "$Src\3rdparty" -Directory | ForEach-Object {
    $files = @(Get-ChildItem $_.FullName -File | Where-Object { $_.Name -match '^(license|licence|copying|copyright|notice)' })
    if ($_.Name -eq 'libressl-openbsd') { $files = @(Get-Item "$($_.FullName)\src\lib\libssl\LICENSE") }
    if ($files.Count) {
        $dir = New-Item -ItemType Directory -Force "$stage\licenses\third-party\$($_.Name)"
        $files | Copy-Item -Destination $dir
    }
}

@"
PlayroomNative $Version - Astro's Playroom (PPSA01325, 01.905.000) on Windows, from your own dump

No game files are in this package. You need your own legally obtained, decrypted dump of the game.

How to play
  1. Unzip this folder anywhere (a path without special characters is best).
  2. Start PlayroomNative.exe, choose the folder of your dump (with eboot.bin and sce_sys), press Convert.
     The conversion takes under a minute and only reads your dump; the game data is linked, not copied.
  3. Press Play. Settings are in the same window. Saves: Output\anykyty\_sd_mem. Logs: Logs\.
  With RecompLauncher, all of this happens from the launcher's own game page.

Controls: DualSense / controllers work directly. Keyboard and mouse: WASD to move, Space to jump,
left mouse to punch; press the middle mouse button (or F7) to use the mouse as the camera.

Project, source and help: https://github.com/KakaoXI/PlayroomNative
"@ | Set-Content "$stage\README.txt" -Encoding UTF8

@"
Source code for the programs in this package (GNU GPL version 2)

PlayroomNative (PlayroomNative.exe, patches, input profile): https://github.com/KakaoXI/PlayroomNative
  commit $own

AnyKyty (runtime\relinker.exe, runtime\libs\*): https://github.com/simnJS/AnyPS5 (branch AnyKyty)
  commit $commit with its submodules, $(if ($patches.Count) { "plus the PlayroomNative patches in licenses\anykyty-patches ($($patches.Name -join ', '))" } else { 'unmodified' });
  build script: Tools/build_anykyty.ps1 in PlayroomNative.
  FFmpeg static libraries used by that build: https://github.com/KytyPS5/ext-ffmpeg-core/releases/tag/9ac4cfd195f1

MinGW-w64 runtime DLLs (libgcc_s_seh-1.dll, libstdc++-6.dll, libwinpthread-1.dll): WinLibs GCC 15.2.0 UCRT r7,
  https://github.com/brechtsanders/winlibs_mingw/releases/tag/15.2.0posix-14.0.0-ucrt-r7

Noto Sans fonts: https://github.com/notofonts/notofonts.github.io (commit 4dba672c5e3c703bc97966db0f39995bc5d43b5f), SIL OFL 1.1.

License texts: the licenses folder.
"@ | Set-Content "$stage\SOURCE.txt" -Encoding UTF8

# Nothing from a game may be in the package.
$bad = Get-ChildItem $stage -Recurse -File | Where-Object { $_.Name -match '(?i)eboot|\.elf$|\.self$|\.sprx$|guest\.prx$|param\.json|\.pkg$' -or $_.FullName -match '(?i)\\app0\\|_sd_mem|_PipelineCache' }
if ($bad) { $bad | ForEach-Object FullName; throw 'game files found in the package' }

# No folder names of the machine that built it: the build folder, the user profile and the user name, as ASCII and
# as UTF-16 (build_anykyty.ps1 maps the build folder away with -ffile-prefix-map).
$private = @($Root, ($Root -replace '\\', '/'), $env:USERPROFILE, ($env:USERPROFILE -replace '\\', '/'), "\$env:USERNAME\", "/$env:USERNAME/") | Sort-Object -Unique
$leaks = @()
foreach ($f in Get-ChildItem $stage -Recurse -File) {
    $bytes = [IO.File]::ReadAllBytes($f.FullName)
    $ascii = [Text.Encoding]::ASCII.GetString($bytes); $wide = [Text.Encoding]::Unicode.GetString($bytes)
    foreach ($p in $private) { if ($ascii.IndexOf($p, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or $wide.IndexOf($p, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $leaks += $f.FullName.Substring($stage.Length + 1); break } }
}
if ($leaks) { $leaks | Select-Object -First 20; throw "$($leaks.Count) file(s) contain folder names of this machine: rebuild AnyKyty with Tools\build_anykyty.ps1" }
"privacy check: no folder names of this machine in the package"

if (Test-Path $zip) { Remove-Item $zip -Force }
Push-Location "$Root\Build\package"
& tar.exe -a -c -f $zip $name
Pop-Location
if ($LASTEXITCODE -ne 0) { throw 'zip failed' }
$size = [math]::Round((Get-Item $zip).Length / 1MB, 1)
$sha = (Get-FileHash $zip).Hash.ToLowerInvariant()
"package: $zip ($size MB)"
"sha256:  $sha"
