#Requires -Version 7.6

<#
.SYNOPSIS
Collects explicit learning signals from bounded, committed task summaries.
.DESCRIPTION
Read-only. Requires an ancestor commit range; ignores working-tree and untracked
content, fenced examples, and empty placeholders. Summary counts are an advisory
proxy, not proof of completed substantive tasks. Never executes collected text.
MaxChars bounds compact Files JSON; revision/count/continuation metadata is extra.
FindText optionally locates literal text in ordinary lines, without quoting them
or treating matches as signals. Repeat the query and pins on each page.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[a-fA-F0-9]{40}([a-fA-F0-9]{24})?$')]
    [string]$Since,

    [string]$Revision = "HEAD",
    [string]$RepositoryRoot,
    [ValidateRange(0, 2147483647)][int]$Offset = 0,
    [ValidateRange(1, 100)][int]$MaxTasks = 20,
    [ValidateRange(512, 32000)][int]$MaxChars = 6000,
    [ValidateNotNullOrWhiteSpace()][string]$FindText
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
$MAX_SUMMARY_BYTES = 65536
$MAX_SIGNALS_PER_SUMMARY = 3
$MAX_SIGNAL_CHARS = 1000
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$originalOutputEncoding = [Console]::OutputEncoding
[Console]::OutputEncoding = $utf8

function Invoke-LearningGit {
    param([string[]]$Arguments, [switch]$IsNonzeroAllowed, [string[]]$BlobIds, [switch]$Binary)

    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $script:gitPath
    foreach ($arg in @("-C", $script:root) + $Arguments) { $info.ArgumentList.Add($arg) }
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.Environment["GIT_NO_LAZY_FETCH"] = "1"
    if ($null -ne $BlobIds) {
        $info.RedirectStandardInput = $true
        $info.StandardInputEncoding = $script:utf8
    }
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $info.StandardErrorEncoding = $script:utf8
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    $output = [IO.MemoryStream]::new()

    try {
        [void]$process.Start()
        $copy = $process.StandardOutput.BaseStream.CopyToAsync($output)
        $errorOutput = $process.StandardError.ReadToEndAsync()
        if ($null -ne $BlobIds) {
            $process.StandardInput.Write(($BlobIds -join "`n") + "`n")
            $process.StandardInput.Close()
        }
        if (-not $process.WaitForExit(30000)) {
            $process.Kill()
            throw "Git read timed out."
        }

        $null = $copy.GetAwaiter().GetResult()
        [void]$errorOutput.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0 -and -not $IsNonzeroAllowed) {
            throw "Git could not read the requested repository, commit, or path."
        }

        $bytes = $output.ToArray()
        if ($Binary) { return ,$bytes }
        return [pscustomobject]@{ Text = $script:utf8.GetString($bytes); ExitCode = $process.ExitCode }
    }
    finally {
        $output.Dispose()
        $process.Dispose()
    }
}

function Read-SummaryBatch {
    param([object[]]$Entries)

    # Preflight one page (at most 100 blobs). Never request an oversized body.
    $headers = (Invoke-LearningGit @("cat-file", "--batch-check") -BlobIds $Entries.Blob).Text.Split("`n")
    if ($headers.Count -ne $Entries.Count + 1 -or $headers[-1]) { throw "Incomplete Git size report." }
    for ($i = 0; $i -lt $Entries.Count; $i++) {
        $entry = $Entries[$i]
        if ($headers[$i] -cnotmatch '^([a-f0-9]+) blob ([0-9]+)$' -or $Matches[1] -cne $entry.Blob) {
            throw "Git did not report the requested summary blob."
        }
        $entry.Size = [long]$Matches[2]
    }

    $small = @($Entries | Where-Object Size -le $script:MAX_SUMMARY_BYTES)
    if (!$small.Count) { return }
    $bytes = Invoke-LearningGit @("cat-file", "--batch") -BlobIds $small.Blob -Binary
    $cursor = 0
    foreach ($entry in $small) {
        $end = [Array]::IndexOf($bytes, [byte]10, $cursor)
        $expected = "$($entry.Blob) blob $($entry.Size)"
        if ($end - $cursor -ne $expected.Length -or
            [Text.Encoding]::ASCII.GetString($bytes, $cursor, $end - $cursor) -cne $expected) {
            throw "Unexpected Git summary header."
        }
        $entry.Start = $end + 1
        $cursor = $entry.Start + $entry.Size
        if ($cursor -ge $bytes.Length -or $bytes[$cursor] -ne 10) { throw "Truncated Git summary." }
        $cursor++
    }
    if ($cursor -ne $bytes.Length) { throw "Unexpected trailing Git summary data." }
    return ,$bytes
}

function Get-SummarySignals {
    param([string]$Text)

    $signals = [Collections.Generic.List[object]]::new()
    $matchLines = [Collections.Generic.List[int]]::new()
    $omittedMatches = 0
    $lines = [regex]::Split($Text, '\r\n|\n|\r')
    $fenceCharacter = ""
    $fenceLength = 0
    $omitted = 0

    for ($i = 0; $i -lt $lines.Length; $i++) {
        $line = $lines[$i]
        $fence = [regex]::Match($line, '^ {0,3}(`{3,}|~{3,})(.*)$')
        if ($fence.Success) {
            $run = $fence.Groups[1].Value
            $tail = $fence.Groups[2].Value
            if ($fenceLength -gt 0) {
                if ($run.Substring(0, 1) -ceq $fenceCharacter -and
                    $run.Length -ge $fenceLength -and [string]::IsNullOrWhiteSpace($tail)) {
                    $fenceLength = 0
                }
            }
            elseif ($run[0] -ne [char]96 -or $tail.IndexOf([char]96) -lt 0) {
                $fenceCharacter = $run.Substring(0, 1)
                $fenceLength = $run.Length
            }
            continue
        }

        if ($fenceLength -gt 0) {
            continue
        }

        $match = [regex]::Match($line, '^ {0,3}- Learning signal:[ \t]*(\S.*)$')
        if (-not $match.Success) {
            if ($script:FindText -and $line -notmatch '^(?: {4}| {0,3}\t)' -and
                $line.Contains($script:FindText, [StringComparison]::OrdinalIgnoreCase)) {
                if ($matchLines.Count -lt 3) { $matchLines.Add($i + 1) }
                else { $omittedMatches++ }
            }
            continue
        }

        $value = $match.Groups[1].Value.Trim()
        if ($value -match '^(?i:none|n/a|no (new )?signals?)[.!]?$') {
            continue
        }

        if ($signals.Count -ge $script:MAX_SIGNALS_PER_SUMMARY) {
            $omitted++
            continue
        }

        $isTruncated = $value.Length -gt $script:MAX_SIGNAL_CHARS
        if ($isTruncated) {
            $value = $value.Substring(0, $script:MAX_SIGNAL_CHARS)
            if ([char]::IsHighSurrogate($value[$value.Length - 1])) {
                $value = $value.Substring(0, $value.Length - 1)
            }
        }

        $signals.Add([pscustomobject]@{
            Line = $i + 1
            Text = $value
            IsTextTruncated = $isTruncated
        })
    }

    return [pscustomobject]@{
        Signals = $signals.ToArray(); OmittedSignals = $omitted
        MatchLines = $matchLines.ToArray(); OmittedMatches = $omittedMatches
    }
}

try {
    if ([string]::IsNullOrWhiteSpace($RepositoryRoot)) {
        $RepositoryRoot = Join-Path $PSScriptRoot "../../.."
    }

    $root = (Resolve-Path -LiteralPath $RepositoryRoot).Path
    $gitPath = (Get-Command git -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
    $from = (Invoke-LearningGit @("rev-parse", "--verify", "--end-of-options", "$Since^{commit}")).Text.Trim()
    $through = (Invoke-LearningGit @("rev-parse", "--verify", "--end-of-options", "$Revision^{commit}")).Text.Trim()
    $ancestor = Invoke-LearningGit @("merge-base", "--is-ancestor", $from, $through) -IsNonzeroAllowed
    if ($ancestor.ExitCode -ne 0) {
        throw "Since must be an ancestor of Revision. Select a valid reviewed checkpoint; do not silently reset it."
    }

    $diff = (Invoke-LearningGit @("diff", "--raw", "--no-abbrev", "-z", "--no-renames", "--diff-filter=AM",
        $from, $through, "--", "docs/agents/tasks")).Text
    $tokens = $diff.Split([char]0)
    $changes = [Collections.Generic.List[object]]::new()

    for ($i = 0; $i + 1 -lt $tokens.Length; $i += 2) {
        $path = $tokens[$i + 1]
        if ($path -cmatch '^docs/agents/tasks/summary-[^/\\\x00-\x1f]+\.md$') {
            # Raw diff provides the exact object ID, so filenames never enter the batch protocol.
            $fields = $tokens[$i].Split(' ')
            if ($fields.Count -ne 5 -or $fields[3] -cnotmatch '^(?:[a-f0-9]{40}|[a-f0-9]{64})$') {
                throw "Invalid Git summary diff."
            }
            $changes.Add([pscustomobject]@{
                Path = $path; Change = $fields[4]; Blob = $fields[3]; Size = 0L; Start = 0
            })
        }
    }

    if ($Offset -gt $changes.Count) {
        throw "Offset exceeds the number of changed summaries in this pinned range."
    }

    $files = [Collections.Generic.List[object]]::new()
    $characters = 2
    $next = $Offset
    $isIncomplete = $false
    $signalCount = 0

    $count = [Math]::Min($changes.Count - $Offset, $MaxTasks)
    if ($count) { $batch = Read-SummaryBatch $changes.GetRange($Offset, $count) }
    while ($next -lt $Offset + $count) {
        $change = $changes[$next]
        $entry = [ordered]@{
            Path = $change.Path
            Change = $change.Change
            Status = "read"
            IsIncomplete = $false
            Signals = @()
        }

        if ($change.Size -gt $MAX_SUMMARY_BYTES) {
            $entry.Status = "summary-too-large"
            $entry.IsIncomplete = $true
            $entry["Bytes"] = $change.Size
        }
        else {
            # Decode only at this cursor, preserving character-budget pagination and strict UTF-8.
            $sourceText = $utf8.GetString($batch, $change.Start, $change.Size)
            $extracted = Get-SummarySignals $sourceText
            $entry.Signals = @($extracted.Signals)
            if ($FindText) {
                $entry["MatchLines"] = $extracted.MatchLines
                if ($extracted.OmittedMatches) {
                    $entry["OmittedMatches"] = $extracted.OmittedMatches
                    $entry.IsIncomplete = $true
                }
            }
            if ($extracted.OmittedSignals -gt 0) {
                $entry["OmittedSignals"] = $extracted.OmittedSignals
                $entry.IsIncomplete = $true
            }
            if (@($entry.Signals | Where-Object { $_.IsTextTruncated }).Count -gt 0) {
                $entry.IsIncomplete = $true
            }
        }

        $cost = ($entry | ConvertTo-Json -Depth 6 -Compress).Length + 1
        if ($characters + $cost -gt $MaxChars) {
            if ($files.Count -gt 0) {
                break
            }

            $entry = [ordered]@{
                Path = $change.Path
                Change = $change.Change
                Status = "page-budget-exceeded"
                IsIncomplete = $true
                Signals = @()
            }
            $cost = ($entry | ConvertTo-Json -Compress).Length + 1
            if ($characters + $cost -gt $MaxChars) {
                throw "A summary locator exceeds MaxChars; increase the output budget."
            }
        }

        $files.Add([pscustomobject]$entry)
        $characters += $cost
        $signalCount += @($entry.Signals).Count
        $isIncomplete = $isIncomplete -or $entry.IsIncomplete
        $next++
    }

    [pscustomobject]@{
        FromRevision = $from
        ThroughRevision = $through
        AddedSummaryCount = @($changes | Where-Object { $_.Change -ceq "A" }).Count
        ChangedSummaryCount = $changes.Count
        IsTaskCountEstimate = $true
        Offset = $Offset
        Files = $files.ToArray()
        SignalsInPage = $signalCount
        IsIncomplete = $isIncomplete
        NextOffset = $(if ($next -lt $changes.Count) { $next } else { $null })
    } | ConvertTo-Json -Depth 7
}
catch {
    [pscustomobject]@{ Status = "error"; Message = $_.Exception.Message } | ConvertTo-Json -Compress
    exit 1
}
finally {
    [Console]::OutputEncoding = $originalOutputEncoding
}
