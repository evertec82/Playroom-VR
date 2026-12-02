<#
.SYNOPSIS
  Download the Noto Sans substitutes for the console's system fonts (SIL Open Font License 1.1) into a folder,
  from notofonts/notofonts.github.io at a pinned commit, checking each file's SHA-256. Files already there with the
  right digest are kept. Used by install.ps1, Tools\package_release.ps1 and the release workflow.
#>
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$FontCommit = '4dba672c5e3c703bc97966db0f39995bc5d43b5f'   # notofonts/notofonts.github.io, 2025-10-16
$Fonts = [ordered]@{
    'NotoSans-Light.ttf'          = 'ca1cf4f5ae2949be8f65fbdd1c3915be2037c12e6532b202b932c5d9a4414a9d'
    'NotoSans-Regular.ttf'        = 'f5f552c8c5edb61fe6efb824baf4d4de47b1a8689ab4925ff43f7bd6a4ebece5'
    'NotoSans-Medium.ttf'         = '1d1570dd66d70cbcd56646c55580c3cc453c7abc505534230c165f93b55ad394'
    'NotoSans-Bold.ttf'           = '3a08a47daa00cade516425c15c57615aef2fd418ec9811a7b9f465088f92cc05'
    'NotoSans-LightItalic.ttf'    = '6164841f339c49462cf9b70d6df2f61878844e6ad7f7fccb7e7cdf51fa00904e'
    'NotoSans-Italic.ttf'         = '126522ae1bb9cd92120287fc47dfc74ef981e73931d93e52c565fb7e09b2d74a'
    'NotoSans-MediumItalic.ttf'   = 'b49c370b3809895db3d35e235c1f4d521dc85605b2aacfccb3c62a81290886e9'
    'NotoSans-BoldItalic.ttf'     = '2e34b41a4b9c234b1be7dff6d06cba18811ecb694b41350873edf0ec16a0f0fa'
    'NotoSansArabic-Light.ttf'    = 'fdad48f549b7d44e2926d0f19d300a221ae0a480d40e57b394df7359d2f6cf59'
    'NotoSansArabic-Regular.ttf'  = '7ed3fe069312aceac454f17cf613a30f95271d6ed7ce58005ed4d016bd3823d7'
    'NotoSansArabic-Medium.ttf'   = '23c6d6520915f455585ef796db6897393e486637510dd3b255047f7095a11478'
    'NotoSansArabic-Bold.ttf'     = '5ccd1a8914f7c7e8aa8050f2c7c37b10fc5e855f06583c2a2248a436aad3fc0f'
    'NotoSansThai-Light.ttf'      = 'a2a40fbdd72b56b1e6fcc5a45992adc5b3b5b071876156a1f67b1e27972ecfa6'
    'NotoSansThai-Regular.ttf'    = '2101faa471942570d506a394df7da555d15246c7814c7522c63d4fa85b0d8d88'
    'NotoSansThai-Medium.ttf'     = 'c985a1b03881f1b82777b2e6ead45f9233a32871430140d9c5444dbbfa41e38a'
    'NotoSansThai-Bold.ttf'       = 'dd99014fba00806b1d8da54afa978b37149b950b56c6b44b5e0b5c5dcd78f245'
}
New-Item -ItemType Directory -Force $Destination | Out-Null
$fetched = 0
foreach ($name in $Fonts.Keys) {
    $path = Join-Path $Destination $name
    if ((Test-Path $path) -and (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant() -eq $Fonts[$name]) { continue }
    $family = $name.Split('-')[0]
    $url = "https://raw.githubusercontent.com/notofonts/notofonts.github.io/$FontCommit/fonts/$family/full/ttf/$name"
    & curl.exe -sSfL --retry 3 -o "$path.part" $url
    if ($LASTEXITCODE -ne 0) { throw "download failed: $url" }
    if ((Get-FileHash "$path.part" -Algorithm SHA256).Hash.ToLowerInvariant() -ne $Fonts[$name]) {
        Remove-Item "$path.part" -Force; throw "SHA-256 mismatch for $name"
    }
    Move-Item "$path.part" $path -Force
    $fetched++
}
"$($Fonts.Count) fonts verified ($fetched downloaded)"
