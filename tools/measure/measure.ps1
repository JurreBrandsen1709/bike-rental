#!/usr/bin/env pwsh
# Measures one agent run. See tools/measure/README.md. Needs PowerShell 7.
#   measure.ps1 start <feature> [--at <ref>] [--force]    record where the run starts
#   measure.ps1 <feature> [--seed <n>]                    score the run
#   measure.ps1 compare <x.json> <y.json>                 explain the difference between two receipts
# The scorer is taken from $env:MEASURE_SCORER_REF (default origin/main), never from your working folder.
# Same steps as measure.sh; keep the two in line.

$root = git rev-parse --show-toplevel 2>$null
if ($LASTEXITCODE -ne 0) { [Console]::Error.WriteLine('Run this inside the git working folder.'); exit 2 }
$ref = if ($env:MEASURE_SCORER_REF) { $env:MEASURE_SCORER_REF } else { 'origin/main' }
git -C $root rev-parse --verify --quiet "${ref}^{commit}" *> $null
if ($LASTEXITCODE -ne 0) {
    [Console]::Error.WriteLine("Scorer ref '$ref' not found. Fetch it (git fetch origin) or set MEASURE_SCORER_REF.")
    exit 2
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    [Console]::Error.WriteLine('dotnet not found. Install the .NET SDK first.')
    exit 2
}

$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ([System.IO.Path]::GetRandomFileName())
New-Item -ItemType Directory -Path $tmp | Out-Null
$code = 2
try {
    # The scorer and its build files come from the ref, so a run cannot change how it is scored.
    # Through a tar file, because PowerShell's pipeline is not safe for binary data.
    # tar gets a relative path: GNU tar (Git for Windows) reads 'C:\...' as host 'C' and a remote path.
    $tar = Join-Path $tmp 'scorer.tar'
    git -C $root archive -o $tar $ref tools/measure features.json Directory.Build.props Directory.Packages.props global.json .editorconfig
    $archived = $LASTEXITCODE -eq 0
    if ($archived) {
        Push-Location $tmp
        try {
            tar -x -f scorer.tar
            $archived = $LASTEXITCODE -eq 0
        }
        finally {
            Pop-Location
        }
        Remove-Item $tar -ErrorAction SilentlyContinue
    }
    if (-not $archived) {
        [Console]::Error.WriteLine("Could not export the scorer from '$ref'.")
    }
    else {
        $commit = git -C $root rev-parse --short $ref

        # start and compare go to the scorer as they are; anything else is a feature id and means "measure".
        $first = if ($args.Count -gt 0) { $args[0] } else { '' }
        $rest = if ($args.Count -gt 1) { @($args[1..($args.Count - 1)]) } else { @() }
        switch ($first) {
            'start' { $cmd = 'start'; $extra = @('--repo', $root, '--scorer-dir', $tmp) }
            'compare' { $cmd = 'compare'; $extra = @() }
            default {
                $cmd = 'measure'
                $rest = @($args)
                $extra = @('--repo', $root, '--scorer-dir', $tmp, '--scorer-commit', $commit, '--scorer-ref', $ref)
            }
        }

        dotnet run --project (Join-Path $tmp 'tools/measure/Scorer') -c Release -- $cmd @rest @extra
        $code = $LASTEXITCODE
    }
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
exit $code
