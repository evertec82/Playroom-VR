<#
.SYNOPSIS
  PlayroomNative one-step installer: checks the tools, finds your decrypted dump of Astro's Playroom
  (PPSA01325, 01.905.000), builds AnyKyty, converts the game into Output\anykyty\AstroPlayroom.exe and
  creates a desktop shortcut.

.DESCRIPTION
  Run it from the repository folder (or double-click install.bat):
      powershell -NoProfile -ExecutionPolicy Bypass -File install.ps1 [-DumpDir D:\Games\PPSA01325]

  What it does, in order. Every download is checked against a pinned SHA-256 digest or a pinned commit.
    1. Git and Python 3.11+: if missing, offers to install them with winget (asks first).
       CMake and Ninja: installed with pip for the current user if missing.
    2. Dump: -DumpDir, else "dumpDir" from astro.paths.local.json / astro.paths.json, else a search for folders
       named *PPSA01325* on your drives (two levels deep), else it asks. The folder must contain eboot.bin and
       sce_sys\param.json with title ID PPSA01325. The choice is saved in astro.paths.local.json.
       The dump is only read, never changed.
    3. Free space check (about 15 GB for a first install).
    4. Tools\build_anykyty.ps1 -Setup -DownloadToolchain: AnyKyty source at the pinned commit, WinLibs GCC and
       LLVM (skipped when already present), FFmpeg libraries, then the build.
    5. Noto Sans fonts (SIL Open Font License) for the console's system fonts, from notofonts at a pinned commit.
    6. Backup of the saves (Output\anykyty\_sd_mem) if they exist, then Tools\build_anykyty_game.ps1.
    7. PlayroomNative.exe, the settings launcher (Tools\build_launcher.ps1, built with the C# compiler that ships with
       Windows), and a desktop shortcut "Astro's Playroom (PlayroomNative)" to it (skip the shortcut with -NoShortcut).

  Re-running it is safe: finished steps are skipped or rebuilt incrementally.
#>
param(
    [string]$DumpDir,
    [int]$Jobs = [Environment]::ProcessorCount,
    [switch]$NoShortcut,
    [switch]$Yes          # answer "yes" to every question (unattended install)
)
# 'Continue': in Windows PowerShell 5.1 'Stop' turns any stderr line of a native program into an exception.
# Every step checks its own result instead.
$ErrorActionPreference = 'Continue'
$Root = $PSScriptRoot
$TitleId = 'PPSA01325'
$AppVer = '01.905.000'
$LogDir = "$Root\Logs"
New-Item -ItemType Directory -Force $LogDir | Out-Null

function Write-Step([string]$Text) { Write-Host ''; Write-Host "==> $Text" -ForegroundColor Cyan }
function Write-Ok([string]$Text) { Write-Host "    $Text" -ForegroundColor Green }
function Write-Note([string]$Text) { Write-Host "    $Text" }
function Stop-Install([string]$Text) { Write-Host ''; Write-Host "ERROR: $Text" -ForegroundColor Red; exit 1 }
function Confirm-Step([string]$Question) {
    if ($Yes) { return $true }
    $a = Read-Host "    $Question [Y/n]"
    return ($a -eq '' -or $a -match '^(y|yes|s|si)$')
}
function Update-SessionPath {
    $env:PATH = [Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('PATH', 'User')
}
function Invoke-Script([string]$Script, [string[]]$ScriptArgs) {
    # Each build script runs in its own PowerShell process; its exit code tells whether it succeeded.
    # Out-Host: the script's own output goes to the screen, so the function returns only the exit code.
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $Script @ScriptArgs | Out-Host
    return $LASTEXITCODE
}

Write-Host 'PlayroomNative installer - Astro''s Playroom (PPSA01325) for Windows, built from your own dump' -ForegroundColor White
if (-not [Environment]::Is64BitOperatingSystem) { Stop-Install 'a 64-bit Windows is required.' }
if ($Root -match '\s') { Write-Warning 'The repository path contains spaces; if a build step fails, move it to a path without spaces.' }

# ---------------------------------------------------------------- 1. tools
Write-Step '1/7  Tools (Git, Python, CMake, Ninja)'
function Test-Python {
    try {
        $v = & python -c "import sys;print('%d.%d' % sys.version_info[:2])" 2>$null
        if ($LASTEXITCODE -eq 0 -and $v -match '^(\d+)\.(\d+)$') { return [version]$v -ge [version]'3.11' }
    } catch { }
    return $false
}
$winget = Get-Command winget.exe -ErrorAction SilentlyContinue
if (-not (Get-Command git.exe -ErrorAction SilentlyContinue)) {
    if (-not $winget) { Stop-Install 'Git is missing. Install Git for Windows (https://git-scm.com/download/win) and run this again.' }
    if (-not (Confirm-Step 'Git is missing. Install Git for Windows with winget?')) { Stop-Install 'Git is required.' }
    & winget.exe install --exact --id Git.Git --source winget --accept-package-agreements
    Update-SessionPath
    if (-not (Get-Command git.exe -ErrorAction SilentlyContinue)) { Stop-Install 'Git was installed but is not on PATH yet: open a new window and run this again.' }
}
Write-Ok ((& git --version) -join ' ')
if (-not (Test-Python)) {
    if (-not $winget) { Stop-Install 'Python 3.11 or newer is missing. Install it from https://www.python.org (tick "Add python.exe to PATH") and run this again.' }
    if (-not (Confirm-Step 'Python 3.11+ is missing. Install Python 3.12 for the current user with winget?')) { Stop-Install 'Python is required.' }
    & winget.exe install --exact --id Python.Python.3.12 --source winget --scope user --accept-package-agreements
    Update-SessionPath
    if (-not (Test-Python)) { Stop-Install 'Python was installed but is not on PATH yet: open a new window and run this again.' }
}
Write-Ok ((& python --version) -join ' ')
& python -c "import cmake, ninja" 2>$null
if ($LASTEXITCODE -ne 0) {
    Write-Note 'Installing CMake and Ninja with pip (current user)...'
    & python -m pip install --user --disable-pip-version-check --quiet cmake ninja
    if ($LASTEXITCODE -ne 0) { Stop-Install 'pip could not install cmake and ninja.' }
}
Write-Ok 'CMake and Ninja available'

# ---------------------------------------------------------------- 2. dump
Write-Step "2/7  Game dump ($TitleId $AppVer)"
function Get-DumpInfo([string]$Dir) {
    if (-not $Dir -or -not (Test-Path -LiteralPath "$Dir\eboot.bin")) { return $null }
    $pj = "$Dir\sce_sys\param.json"
    if (-not (Test-Path -LiteralPath $pj)) { return $null }
    try { $p = Get-Content -LiteralPath $pj -Raw -Encoding UTF8 -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop } catch { return $null }
    if ($p.titleId -ne $TitleId) { return $null }
    return [pscustomobject]@{ Dir = (Resolve-Path -LiteralPath $Dir).Path; Version = $p.contentVersion }
}
$cfg = Get-Content "$Root\astro.paths.json" -Raw | ConvertFrom-Json
$localPath = "$Root\astro.paths.local.json"
$local = if (Test-Path $localPath) { Get-Content $localPath -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
$dump = $null
foreach ($c in @($DumpDir, $local.dumpDir, $cfg.dumpDir)) {
    if ($c) { $dump = Get-DumpInfo ($c -replace '/', '\'); if ($dump) { break } }
}
if (-not $dump) {
    Write-Note "Searching your drives for a folder named *$TitleId* (two levels deep)..."
    $found = @()
    foreach ($d in Get-PSDrive -PSProvider FileSystem | Where-Object { $_.Root -match '^[A-Z]:\\$' -and $_.Free -ne $null }) {
        $found += Get-ChildItem -LiteralPath $d.Root -Directory -Depth 2 -Filter "*$TitleId*" -ErrorAction SilentlyContinue |
            ForEach-Object { Get-DumpInfo $_.FullName } | Where-Object { $_ }
    }
    $found = @($found | Sort-Object Dir -Unique)
    if ($found.Count -eq 1) { $dump = $found[0] }
    elseif ($found.Count -gt 1) {
        for ($i = 0; $i -lt $found.Count; $i++) { Write-Note "[$($i + 1)] $($found[$i].Dir)  (version $($found[$i].Version))" }
        $pick = if ($Yes) { 1 } else { [int](Read-Host '    Which one? (number)') }
        if ($pick -ge 1 -and $pick -le $found.Count) { $dump = $found[$pick - 1] }
    }
}
while (-not $dump) {
    if ($Yes) { Stop-Install "no dump found: pass -DumpDir <folder with eboot.bin and sce_sys>" }
    $typed = (Read-Host '    Folder of your decrypted dump (with eboot.bin and sce_sys), or empty to quit').Trim('" ')
    if (-not $typed) { Stop-Install 'no dump selected.' }
    $dump = Get-DumpInfo $typed
    if (-not $dump) { Write-Warning "'$typed' is not a $TitleId dump (eboot.bin + sce_sys\param.json with titleId $TitleId)." }
}
Write-Ok "Dump: $($dump.Dir)  (version $($dump.Version))"
if ($dump.Version -and $dump.Version -ne $AppVer) {
    Write-Warning "This dump is version $($dump.Version); the game patches are written for $AppVer and will refuse other bytes."
    if (-not (Confirm-Step 'Continue anyway?')) { Stop-Install 'unsupported game version.' }
}
$local | Add-Member -NotePropertyName dumpDir -NotePropertyValue ($dump.Dir -replace '\\', '/') -Force
$local | ConvertTo-Json | Set-Content -LiteralPath $localPath -Encoding UTF8
Write-Ok 'Saved in astro.paths.local.json'
& python -I "$Root\Tools\check_dump.py" $dump.Dir | Select-Object -Last 2 | ForEach-Object { Write-Note $_ }
if ($LASTEXITCODE -ne 0) { Stop-Install 'the dump did not pass the check (see the lines above).' }

# ---------------------------------------------------------------- 3. space
Write-Step '3/7  Disk space'
$firstInstall = -not (Test-Path "$Root\Build\anykyty\core\relinker\relinker.exe")
$needGB = if ($firstInstall) { 15 } else { 2 }
$freeGB = [math]::Round((Get-PSDrive ($Root.Substring(0, 1))).Free / 1GB, 1)
Write-Ok "Free on $($Root.Substring(0, 2)): $freeGB GB (needed: about $needGB GB)"
if ($freeGB -lt $needGB -and -not (Confirm-Step "Less than $needGB GB free. Continue anyway?")) { Stop-Install 'not enough free space.' }

# ---------------------------------------------------------------- 4. AnyKyty
Write-Step '4/7  AnyKyty (source, toolchain, build) - the first build takes 10-30 minutes'
$rc = Invoke-Script "$Root\Tools\build_anykyty.ps1" @('-Setup', '-DownloadToolchain', '-Jobs', "$Jobs")
if ($rc -ne 0) { Stop-Install "the AnyKyty build failed (exit $rc). Log: Logs\anykyty_build.log" }
Write-Ok 'AnyKyty built'

# ---------------------------------------------------------------- 5. fonts
Write-Step '5/7  System-font substitutes (Noto Sans, SIL Open Font License)'
$rc = Invoke-Script "$Root\Tools\get_fonts.ps1" @('-Destination', "$Root\Output\anykyty\anyps5-fonts")
if ($rc -ne 0) { Stop-Install 'the font download failed (see the line above).' }

# ---------------------------------------------------------------- 6. convert
Write-Step '6/7  Convert the game (relink with the game patches)'
$saves = "$Root\Output\anykyty\_sd_mem"
if (Test-Path $saves) {
    $bk = "$Root\Output\backups\sd_mem_$(Get-Date -Format yyyyMMdd_HHmmss)"
    New-Item -ItemType Directory -Force (Split-Path $bk) | Out-Null
    Copy-Item $saves $bk -Recurse
    Write-Ok "Saves backed up to Output\backups\$(Split-Path $bk -Leaf)"
}
$rc = Invoke-Script "$Root\Tools\build_anykyty_game.ps1" @()
if ($rc -ne 0 -or -not (Test-Path "$Root\Output\anykyty\AstroPlayroom.exe")) { Stop-Install "the conversion failed (exit $rc). Log: Logs\relink_anykyty.log" }
Write-Ok 'Output\anykyty\AstroPlayroom.exe ready'

# ---------------------------------------------------------------- 7. shortcut
Write-Step '7/7  Launcher and desktop shortcut'
$rc = Invoke-Script "$Root\Tools\build_launcher.ps1" @()
if ($rc -ne 0 -or -not (Test-Path "$Root\PlayroomNative.exe")) { Write-Warning 'The settings launcher could not be built; Tools\play_anykyty.bat still starts the game.' }
else { Write-Ok 'PlayroomNative.exe built (settings window and Play)' }
$launchTarget = if (Test-Path "$Root\PlayroomNative.exe") { "$Root\PlayroomNative.exe" } else { "$Root\Tools\play_anykyty.bat" }
if ($NoShortcut) { Write-Note 'shortcut skipped (-NoShortcut)' }
else {
    $lnk = Join-Path ([Environment]::GetFolderPath('Desktop')) "Astro's Playroom (PlayroomNative).lnk"
    $sh = New-Object -ComObject WScript.Shell
    $s = $sh.CreateShortcut($lnk)
    $s.TargetPath = $launchTarget
    $s.WorkingDirectory = $Root
    $s.IconLocation = "$Root\Output\anykyty\AstroPlayroom.exe,0"
    $s.Description = 'Astro''s Playroom on Windows (PlayroomNative / AnyKyty)'
    $s.Save()
    Write-Ok "Created: $lnk"
}

Write-Host ''
Write-Host 'All done. Everything is ready.' -ForegroundColor Green
Write-Host '  Play:   PlayroomNative.exe (settings and Play) or the desktop shortcut; Tools\play_anykyty.bat also works.'
Write-Host '          Log: Logs\anykyty_run.log'
Write-Host '  Tips:   do not press buttons before the opening cinematic; quit from the game menu so the'
Write-Host '          graphics pipeline cache is saved (shorter freezes next time).'
Write-Host '  Saves:  Output\anykyty\_sd_mem   Controls: see BUILD.md (keyboard and mouse, DualSense).'
