<#
.SYNOPSIS
  Write the GitHub release notes for a tag: a fixed header (no game files, how to play) and the tag's CHANGELOG.md
  section ("## <tag> ..." up to the next "## "). Used by the release workflow.
#>
param([Parameter(Mandatory)][string]$Tag, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$lines = Get-Content "$Root\CHANGELOG.md" -Encoding UTF8
$start = -1
for ($i = 0; $i -lt $lines.Count; $i++) { if ($lines[$i] -match "^## $([regex]::Escape($Tag))(\s|$)") { $start = $i; break } }
$section = @()
if ($start -ge 0) {
    for ($i = $start + 1; $i -lt $lines.Count -and $lines[$i] -notmatch '^## '; $i++) { $section += $lines[$i] }
} else { $section = @('See [CHANGELOG.md](https://github.com/KakaoXI/PlayroomNative/blob/main/CHANGELOG.md).') }
$zip = "PlayroomNative-$Tag-Windows-x64.zip"
$text = @"
PlayroomNative for **Astro's Playroom** (PS5, ``PPSA01325``, ``01.905.000``) on Windows with [AnyKyty](https://github.com/simnJS/AnyPS5/tree/AnyKyty).

> **No game files are in this release.** You need your own legally obtained, decrypted dump of the game (a folder with ``eboot.bin`` and ``sce_sys``). Not affiliated with Sony Interactive Entertainment or Team ASOBI.

### How to play
1. Download **``$zip``** below and unzip it anywhere.
2. Start ``PlayroomNative.exe`` and choose the folder of your dump.
3. Press **Convert** (under a minute; your dump is only read), then **Play**.

With [RecompLauncher](https://recomplauncher.com), all of this happens from the launcher's game page.

### Changes
$(($section -join "`n").Trim())

The package was built by GitHub Actions from this tag ([workflow](https://github.com/KakaoXI/PlayroomNative/blob/main/.github/workflows/release.yml)). Sources of every binary: ``SOURCE.txt`` in the zip. Licenses: ``licenses/`` and [THIRD_PARTY_NOTICES.md](https://github.com/KakaoXI/PlayroomNative/blob/main/THIRD_PARTY_NOTICES.md).
"@
Set-Content -Path $Out -Value $text -Encoding UTF8
"notes: $Out"
