#!/usr/bin/env pwsh
# Measures one agent run. Usage: tools/measure/measure.ps1 [feature-id] [base-ref]
# Defaults: feature F2, base ref main. Needs PowerShell 7.

param(
    [string]$Feature = 'F2',
    [string]$Base = 'main'
)

$root = git rev-parse --show-toplevel 2>$null
if ($LASTEXITCODE -ne 0) { Write-Error 'Run this inside the git working folder.'; exit 2 }
Set-Location $root
git rev-parse --verify --quiet "$Base^{commit}" *> $null
if ($LASTEXITCODE -ne 0) { Write-Error "Unknown base ref: $Base"; exit 2 }
# Compare with the commit the run started from, even if the base branch has moved on since.
$BaseLabel = $Base
$Base = git merge-base HEAD $Base
if ($LASTEXITCODE -ne 0) { Write-Error "No common commit with $BaseLabel"; exit 2 }

# Diff against a throwaway index, so new untracked files count too and the real index stays untouched.
$tmpIndex = New-TemporaryFile
$oldIndex = $env:GIT_INDEX_FILE
try {
    $realIndex = git rev-parse --git-path index
    if (Test-Path $realIndex) { Copy-Item $realIndex $tmpIndex -Force }
    $env:GIT_INDEX_FILE = $tmpIndex.FullName
    git add -A . *> $null

    $added = git diff --cached $Base -U0 -- src tests | Where-Object { $_ -match '^\+' -and $_ -notmatch '^\+\+\+ ' }
    $changedFiles = git diff --cached $Base --name-only
    $numstat = git diff --cached $Base --numstat -- src tests
}
finally {
    $env:GIT_INDEX_FILE = $oldIndex
    Remove-Item $tmpIndex -ErrorAction SilentlyContinue
}

# Build and warnings
$buildLog = dotnet build BikeRental.sln --no-incremental -p:TreatWarningsAsErrors=false -tl:off -nologo 2>&1 | Out-String
$build = if ($LASTEXITCODE -eq 0) { 'ok' } else { 'FAILED' }
$warningMatches = [regex]::Matches($buildLog, '(?m)^\s*(\d+) Warning\(s\)')
$warnings = if ($warningMatches.Count -gt 0) { $warningMatches[$warningMatches.Count - 1].Groups[1].Value } else { '-' }

# Tests
$tests = '-'
if ($build -eq 'ok') {
    $testLog = dotnet test BikeRental.sln --no-build -tl:off -nologo 2>&1 | Out-String
    $summaries = [regex]::Matches($testLog, 'Failed:\s*(\d+),\s*Passed:\s*(\d+),\s*Skipped:\s*\d+,\s*Total:\s*(\d+)')
    if ($summaries.Count -gt 0) {
        $f = ($summaries | ForEach-Object { [int]$_.Groups[1].Value } | Measure-Object -Sum).Sum
        $p = ($summaries | ForEach-Object { [int]$_.Groups[2].Value } | Measure-Object -Sum).Sum
        $t = ($summaries | ForEach-Object { [int]$_.Groups[3].Value } | Measure-Object -Sum).Sum
        $tests = "$p passed, $f failed, $t total"
    }
    else {
        $tests = 'no test summary (see dotnet test)'
    }
}

# ADR violations: 0001 (clock) and 0002 (no DbContext in endpoints)
$srcFiles = Get-ChildItem src -Recurse -Filter *.cs -File |
    Where-Object { $_.Name -ne 'SystemClock.cs' -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
$adrHits = @()
$adrHits += $srcFiles | Select-String -Pattern 'DateTime(Offset)?\.(Utc)?Now' -CaseSensitive
if (Test-Path src/BikeRental.Api/Endpoints) {
    $adrHits += Get-ChildItem src/BikeRental.Api/Endpoints -Recurse -Filter *.cs -File |
        Select-String -Pattern 'DbContext' -CaseSensitive
}
$adrLines = $adrHits | ForEach-Object {
    "$([System.IO.Path]::GetRelativePath($root, $_.Path).Replace('\', '/')):$($_.LineNumber):$($_.Line.Trim())"
}

# Naming drift: glossary words we don't use, in added lines under src/ and tests/.
# "user" needs a lowercase "ser" and no lowercase letter after it (User, userId, /users/), so UseRouting and username don't count.
$drift = 0
foreach ($line in $added) {
    $drift += [regex]::Matches($line, 'booking|reservation|customer|checkout', 'IgnoreCase').Count
    $drift += [regex]::Matches($line, '[Uu]sers?([^a-z]|$)|USERS?').Count
}

# Scope: changed files outside the feature's allowedPaths (features.json and PROGRESS.md are ignored).
$outside = @()
# allowedPaths come from features.json as it was at the base commit, so a run can't widen them.
# No fallback to the working-tree file: if the base copy can't be read, the scope line says n/a.
$baseJson = (git show "${Base}:features.json" 2>$null) -join "`n"
if ($LASTEXITCODE -ne 0 -or -not $baseJson) {
    $scope = "n/a (no features.json at base $(git rev-parse --short $Base))"
}
else {
    $entry = ($baseJson | ConvertFrom-Json).features | Where-Object { $_.id -eq $Feature }
    if ($null -eq $entry) {
        $scope = "n/a (feature $Feature not in features.json at base)"
    }
    else {
        $prefixes = $entry.allowedPaths | ForEach-Object { ($_ -split '\*', 2)[0] }
        $outside = @($changedFiles | Where-Object {
            $file = $_
            $file -notin @('features.json', 'PROGRESS.md') -and -not ($prefixes | Where-Object { $file.StartsWith($_) })
        })
        $scope = $outside.Count
    }
}

# Size: lines added and removed in src/ and tests/
$plus = 0; $minus = 0
foreach ($row in $numstat) {
    $cols = $row -split "`t"
    if ($cols[0] -match '^\d+$') { $plus += [int]$cols[0]; $minus += [int]$cols[1] }
}

"| Metric | $Feature vs $BaseLabel |"
'|---|---|'
"| Build | $build |"
"| Warnings | $warnings |"
"| Tests | $tests |"
"| ADR violations | $($adrLines.Count) |"
"| Naming drift | $drift |"
"| Files outside allowedPaths | $scope |"
"| Lines in src/ and tests/ | +$plus / -$minus |"

if ($adrLines.Count -gt 0) {
    ''
    'ADR violations:'
    $adrLines | ForEach-Object { "- $_" }
}
if ($outside.Count -gt 0) {
    ''
    'Outside allowedPaths:'
    $outside | ForEach-Object { "- $_" }
}
