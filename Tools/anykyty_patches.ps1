function Sync-AnyKytyPatches {
    param([string]$Source, [System.IO.FileInfo[]]$Patches, [switch]$Verify)

    $originalIndex = $env:GIT_INDEX_FILE
    $index = Join-Path ([IO.Path]::GetTempPath()) ("playroomnative-{0}.index" -f [Guid]::NewGuid().ToString('N'))
    try {
        $env:GIT_INDEX_FILE = $index
        & git -C $Source read-tree HEAD
        if ($LASTEXITCODE -ne 0) { throw 'cannot read the pinned AnyKyty tree' }
        foreach ($patch in $Patches) {
            & git -C $Source apply --cached --ignore-whitespace $patch.FullName
            if ($LASTEXITCODE -ne 0) { throw "AnyKyty patch failed: $($patch.Name)" }
        }

        if ($Verify) {
            $changed = @(& git -C $Source diff --name-only)
            if ($LASTEXITCODE -ne 0) { throw 'cannot verify the AnyKyty working tree' }
            $untracked = @(& git -C $Source ls-files --others --exclude-standard)
            if ($LASTEXITCODE -ne 0) { throw 'cannot list extra AnyKyty files' }
            if ($changed.Count -or $untracked.Count) {
                $changed + $untracked | Out-Host
                throw 'the AnyKyty checkout must match the pinned commit and Source\anykyty-patches'
            }
        } elseif ($Patches.Count) {
            $touched = @(& git -C $Source diff --cached --no-renames --diff-filter=AM --name-only HEAD)
            if ($LASTEXITCODE -ne 0) { throw 'cannot list the AnyKyty patch contents' }
            if ($touched.Count) {
                # The temporary index includes files introduced by a patch. Write only files that differ.
                $changed = @(& git -C $Source diff --name-only '--' @touched)
                if ($LASTEXITCODE -ne 0) { throw 'cannot compare the AnyKyty patch contents' }
                if ($changed.Count) {
                    & git -C $Source checkout-index --force '--' @changed
                    if ($LASTEXITCODE -ne 0) { throw 'cannot materialize the AnyKyty patches' }
                }
            }
        }
    } finally {
        $env:GIT_INDEX_FILE = $originalIndex
        if (Test-Path -LiteralPath $index) { Remove-Item -LiteralPath $index }
    }
}
