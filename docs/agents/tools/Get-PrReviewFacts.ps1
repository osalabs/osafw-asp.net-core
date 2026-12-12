#Requires -Version 7.6

# Run from the repository root using the trusted target's copy of this tool and policy.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('\A(?:[0-9a-fA-F]{40}|[0-9a-fA-F]{64})\z')]
    [string]$Base,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('\A(?:[0-9a-fA-F]{40}|[0-9a-fA-F]{64})\z')]
    [string]$Head
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Read raw NUL-delimited UTF-8 paths without PowerShell line splitting.
function Read-GitOutput([string[]]$GitArguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = 'git'
    $start.ArgumentList.Add('--no-replace-objects')
    foreach ($arg in $GitArguments) { $start.ArgumentList.Add($arg) }
    $start.WorkingDirectory = (Get-Location).ProviderPath
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.StandardOutputEncoding = [Text.UTF8Encoding]::new($false, $true)

    $process = [Diagnostics.Process]::Start($start)
    try {
        $outputText = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) {
            throw "Git failed with exit code $($process.ExitCode): $GitArguments"
        }
        return $outputText
    }
    finally {
        $process.Dispose()
    }
}

function Test-PolicyPath([string]$Path, [string[]]$Entries) {
    foreach ($entry in $Entries) {
        if ($entry.EndsWith('/')) {
            if ($Path.StartsWith($entry, [StringComparison]::OrdinalIgnoreCase)) { return $true }
        }
        elseif ($Path.Equals($entry, [StringComparison]::OrdinalIgnoreCase)) {
            return $true
        }
    }
    return $false
}

$policyFile = Join-Path (Split-Path $PSScriptRoot -Parent) 'pr-review-policy.json'
$policy = Get-Content -LiteralPath $policyFile -Raw -Encoding UTF8 | ConvertFrom-Json
if ($policy.schemaVersion -ne 1) { throw 'Unsupported PR review policy version.' }
foreach ($field in @('maxRuntimeFiles', 'maxRuntimeChangedLines')) {
    $limit = $policy.limits.$field
    if (($limit -isnot [int] -and $limit -isnot [long]) -or $limit -lt 0) {
        throw "Expected a nonnegative integer for $field."
    }
}
foreach ($field in @('documentationPaths', 'testPaths', 'ownerPaths', 'eligibleChanges', 'ownerDecisions')) {
    if ($policy.$field -isnot [array]) { throw "Expected an array for $field." }
    foreach ($entry in $policy.$field) {
        if ($entry -isnot [string] -or [string]::IsNullOrWhiteSpace($entry)) {
            throw "Expected text entries in $field."
        }
        if ($field.EndsWith('Paths') -and ($entry -match '^(?:/|[A-Za-z]:)|[\\*?]|//|(^|/)\.{1,2}(/|$)')) {
            throw "Expected a repository-relative literal path in $field."
        }
    }
}

foreach ($commitId in @($Base, $Head)) {
    if ((Read-GitOutput @('cat-file', '-t', $commitId)).Trim() -ne 'commit') { throw "Expected a commit object: $commitId" }
}
$mergeBase = (Read-GitOutput @('merge-base', '--all', $Base, $Head)).Trim()
if ($mergeBase -notmatch '\A(?:[a-f0-9]{40}|[a-f0-9]{64})\z') {
    throw 'A unique merge base is required for a PR diff.'
}
$rawDiff = Read-GitOutput @('diff', '--no-relative', '--no-ext-diff', '--no-textconv', '--no-renames',
    '--ignore-submodules=none', '--raw', '--numstat', '-z', $mergeBase, $Head, '--')
$tokens = $rawDiff.Split([char]0)
$files = [Collections.Generic.List[object]]::new()
$totals = [ordered]@{}
foreach ($area in @('runtime', 'tests', 'documentation')) {
    $totals[$area] = [ordered]@{ files = 0; added = 0L; deleted = 0L; binaryFiles = 0 }
}

# Combined raw and numstat output lists the same paths in the same order.
$index = 0
while ($tokens[$index] -match '^:([0-7]{6}) ([0-7]{6}) [a-f0-9]+ [a-f0-9]+ ([ADMT])$') {
    $oldMode, $newMode, $status = $Matches[1], $Matches[2], $Matches[3]
    $path = $tokens[$index + 1]
    $index += 2

    $area = 'runtime'
    if (Test-PolicyPath $path $policy.testPaths) { $area = 'tests' }
    elseif (Test-PolicyPath $path $policy.documentationPaths) { $area = 'documentation' }

    $signals = @(
        if (Test-PolicyPath $path $policy.ownerPaths) { 'ownerPath' }
        if ($oldMode -notin @('000000', '100644') -or $newMode -notin @('000000', '100644')) { 'specialMode' }
        if ($status -eq 'A' -and $path.EndsWith('.cs', [StringComparison]::OrdinalIgnoreCase)) { 'newCSharpFile' }
        if ($path.EndsWith('.sql', [StringComparison]::OrdinalIgnoreCase)) { 'sql' }
        if ($status -eq 'D' -and $area -eq 'runtime') { 'deletedRuntimeFile' }
    )
    $files.Add([ordered]@{ path = $path; status = $status; area = $area; signals = $signals; added = $null; deleted = $null })
    $totals[$area].files++
}
foreach ($file in $files) {
    $fields = $tokens[$index] -split "`t", 3
    if ($fields.Count -ne 3 -or $fields[2] -cne $file.path) { throw 'Inconsistent Git raw and numstat paths.' }
    $index++

    $areaTotals = $totals[$file.area]
    if ($fields[0] -eq '-' -and $fields[1] -eq '-') {
        $file.signals += 'binary'
        $areaTotals.binaryFiles++
    }
    else {
        $file.added = [long]::Parse($fields[0])
        $file.deleted = [long]::Parse($fields[1])
        $areaTotals.added += $file.added
        $areaTotals.deleted += $file.deleted
    }
}
if ($index -ne $tokens.Length - 1 -or $tokens[$index].Length -ne 0) {
    throw 'Unrecognized or incomplete Git diff output.'
}

$limitsExceeded = @(
    if ($totals.runtime.files -gt $policy.limits.maxRuntimeFiles) { 'maxRuntimeFiles' }
    if (($totals.runtime.added + $totals.runtime.deleted) -gt $policy.limits.maxRuntimeChangedLines) { 'maxRuntimeChangedLines' }
)
[ordered]@{
    base = $Base
    head = $Head
    mergeBase = $mergeBase
    totals = $totals
    limitsExceeded = $limitsExceeded
    files = $files.ToArray()
} | ConvertTo-Json -Depth 6
