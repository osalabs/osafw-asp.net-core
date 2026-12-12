#Requires -Version 7.6

[CmdletBinding()]
param(
    [string]$RepoRoot,

    [string[]]$PrivateIdentifier = @()
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = Join-Path $PSScriptRoot "..\..\.."
}

$root = (Resolve-Path -LiteralPath $RepoRoot).Path
$utf8 = [System.Text.UTF8Encoding]::new($false, $true)
$failures = [System.Collections.Generic.List[string]]::new()
$passes = [System.Collections.Generic.List[string]]::new()

function Add-Failure {
    param([string]$Message)
    $failures.Add($Message)
}

function Add-Pass {
    param([string]$Message)
    $passes.Add($Message)
}

function Get-RepoPath {
    param([string]$RelativePath)
    if (-not $RelativePath -or $RelativePath -match '(^/|\\|//|[:\x00-\x1f]|(^|/)\.\.?(/|$))') {
        throw "Instruction path must use canonical repository-relative forward slashes (value omitted)."
    }
    foreach ($part in $RelativePath.Split('/')) {
        if (-not $part -or $part -match '[. ]$|[<>"|?*]|~[0-9]' -or $part -match '^(?i:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\.|$)') {
            throw "Instruction path has a noncanonical filesystem spelling (value omitted)."
        }
    }
    $path = [IO.Path]::GetFullPath((Join-Path $root ($RelativePath -replace '/', [IO.Path]::DirectorySeparatorChar)))
    if (-not $path.StartsWith($root.TrimEnd([char[]]"\/") + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Instruction path escapes the repository (value omitted)."
    }
    $cursor = $path
    while ($cursor) {
        $item = Get-Item -LiteralPath $cursor -Force -ErrorAction SilentlyContinue
        if ($null -ne $item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Instruction path traverses a symlink or junction (value omitted)."
        }
        if ($cursor -eq $root) { break }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
    return $path
}

# The same paths are outside both instruction imports and portable-content scans.
$protectedPathPattern = '^docs/agents/(domain|glossary|heuristics|fpf-app|local_instructions)\.md$|^docs/agents/(tasks|adr|local|artifacts)/|^docs/agents/(pr-review-policy|fpf-adoption)\.json$|^docs/adr/|^\.codex-local/|^\.codex/config\.toml$'
function Test-ActiveInstructionPath {
    param([string]$Path)
    if ($Path -match $protectedPathPattern) { return $false }
    return $Path -match '^docs/agents/[^/]+\.md$|^docs/agents/(tools|reviewers|migrations)/|^docs/prompts/(README|agent_[^/]+|fw_upgrade|orchestrator|pr_code_review)\.md$'
}

function Read-StrictUtf8 {
    param([string]$Path)

    $bytes = [System.IO.File]::ReadAllBytes($Path)
    $hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    if ($hasBom) {
        throw "UTF-8 BOM detected"
    }
    try {
        return $utf8.GetString($bytes)
    }
    catch [System.Text.DecoderFallbackException] {
        throw "not strict UTF-8"
    }
}

function Remove-TomlLineComment {
    param([string]$Line)

    $inBasicString = $false
    $inLiteralString = $false
    $escaped = $false

    for ($i = 0; $i -lt $Line.Length; $i++) {
        $character = $Line[$i]
        if ($inBasicString) {
            if ($escaped) {
                $escaped = $false
                continue
            }
            if ($character -eq '\') {
                $escaped = $true
                continue
            }
            if ($character -eq '"') {
                $inBasicString = $false
            }
            continue
        }
        if ($inLiteralString) {
            if ($character -eq "'") {
                $inLiteralString = $false
            }
            continue
        }
        if ($character -eq '#') {
            return $Line.Substring(0, $i)
        }
        if ($character -eq '"') {
            $inBasicString = $true
        }
        elseif ($character -eq "'") {
            $inLiteralString = $true
        }
    }

    return $Line
}

function Get-TomlSimpleKeyName {
    param([string]$KeyText)

    $key = $KeyText.Trim()
    if ($key.Length -ge 2 -and $key[0] -eq '"' -and $key[$key.Length - 1] -eq '"') {
        $value = $key.Substring(1, $key.Length - 2)
        $builder = [System.Text.StringBuilder]::new()
        for ($i = 0; $i -lt $value.Length; $i++) {
            $character = $value[$i]
            if ($character -ne '\') {
                [void]$builder.Append($character)
                continue
            }
            if ($i + 1 -ge $value.Length) {
                throw "Invalid TOML basic-key escape."
            }
            $i++
            $escape = $value[$i]
            switch -CaseSensitive ($escape) {
                'b' { [void]$builder.Append([char]0x0008) }
                't' { [void]$builder.Append([char]0x0009) }
                'n' { [void]$builder.Append([char]0x000A) }
                'f' { [void]$builder.Append([char]0x000C) }
                'r' { [void]$builder.Append([char]0x000D) }
                '"' { [void]$builder.Append('"') }
                '\' { [void]$builder.Append('\') }
                'u' {
                    if ($i + 4 -ge $value.Length) {
                        throw "Invalid TOML Unicode key escape."
                    }
                    $hex = $value.Substring($i + 1, 4)
                    if ($hex -notmatch '^[0-9A-Fa-f]{4}$') {
                        throw "Invalid TOML Unicode key escape."
                    }
                    [void]$builder.Append([char]::ConvertFromUtf32([Convert]::ToInt32($hex, 16)))
                    $i += 4
                }
                'U' {
                    if ($i + 8 -ge $value.Length) {
                        throw "Invalid TOML Unicode key escape."
                    }
                    $hex = $value.Substring($i + 1, 8)
                    if ($hex -notmatch '^[0-9A-Fa-f]{8}$') {
                        throw "Invalid TOML Unicode key escape."
                    }
                    [void]$builder.Append([char]::ConvertFromUtf32([Convert]::ToInt32($hex, 16)))
                    $i += 8
                }
                default { throw "Invalid TOML basic-key escape." }
            }
        }
        $key = $builder.ToString()
    }
    elseif ($key.Length -ge 2 -and $key[0] -eq "'" -and $key[$key.Length - 1] -eq "'") {
        $key = $key.Substring(1, $key.Length - 2)
    }
    return $key
}

function Test-NonemptyTomlString {
    param([string]$Text, [string]$Key, [string]$RequiredText = '')

    $basicLine = '"(?<basicLine>(?:\\[^\r\n]|[^"\\\r\n])*)"'
    $literalLine = "'(?<literalLine>[^'\r\n]*)'"
    $basicMulti = '"""(?<basicMulti>(?:\\[\s\S]|[^"\\]|"{1,2}(?!"))*)(?<basicEnd>"{3,5})'
    $literalMulti = "'''(?<literalMulti>(?:[^']|'{1,2}(?!'))*)(?<literalEnd>'{3,5})"
    $pattern = '(?m)^' + [regex]::Escape($Key) + '[ \t]*=[ \t]*(?:' +
        ($basicMulti, $literalMulti, $basicLine, $literalLine -join '|') +
        ')[ \t]*(?:#[^\r\n]*)?\r?$'
    $match = [regex]::Match($Text, $pattern)
    if (-not $match.Success) {
        return $false
    }

    $isBasic = $false
    $isMultiline = $false
    if ($match.Groups['basicMulti'].Success) {
        $value = $match.Groups['basicMulti'].Value + ('"' * ($match.Groups['basicEnd'].Length - 3))
        $isBasic = $true
        $isMultiline = $true
    }
    elseif ($match.Groups['literalMulti'].Success) {
        $value = $match.Groups['literalMulti'].Value + ("'" * ($match.Groups['literalEnd'].Length - 3))
    }
    elseif ($match.Groups['basicLine'].Success) {
        $value = $match.Groups['basicLine'].Value
        $isBasic = $true
    }
    else {
        $value = $match.Groups['literalLine'].Value
    }
    if ($value -match '[\x00-\x08\x0B\x0C\x0E-\x1F\x7F]') {
        return $false
    }

    try {
        if ($isBasic) {
            if ($isMultiline) {
                $value = [regex]::Replace($value, '(?<!\\)((?:\\\\)*)\\[ \t]*\r?\n[ \t\r\n]*', '$1')
            }
            # Quoted TOML keys and basic-string values use the same escape decoder.
            $value = Get-TomlSimpleKeyName ('"' + $value + '"')
        }
        return -not [string]::IsNullOrWhiteSpace($value) -and $value.IndexOf($RequiredText, [StringComparison]::OrdinalIgnoreCase) -ge 0
    }
    catch {
        return $false
    }
}

function Get-TomlInlineTableEntries {
    param([string]$Value)

    $entries = [System.Collections.Generic.List[string]]::new()
    $entryStart = 1
    $braceDepth = 1
    $bracketDepth = 0
    $inBasicString = $false
    $inLiteralString = $false
    $escaped = $false

    for ($i = 1; $i -lt $Value.Length; $i++) {
        $character = $Value[$i]
        if ($inBasicString) {
            if ($escaped) {
                $escaped = $false
                continue
            }
            if ($character -eq '\') {
                $escaped = $true
                continue
            }
            if ($character -eq '"') {
                $inBasicString = $false
            }
            continue
        }
        if ($inLiteralString) {
            if ($character -eq "'") {
                $inLiteralString = $false
            }
            continue
        }

        switch ($character) {
            '"' { $inBasicString = $true }
            "'" { $inLiteralString = $true }
            '{' { $braceDepth++ }
            '}' {
                $braceDepth--
                if ($braceDepth -eq 0) {
                    $entries.Add($Value.Substring($entryStart, $i - $entryStart))
                    break
                }
            }
            '[' { $bracketDepth++ }
            ']' { $bracketDepth-- }
            ',' {
                if ($braceDepth -eq 1 -and $bracketDepth -eq 0) {
                    $entries.Add($Value.Substring($entryStart, $i - $entryStart))
                    $entryStart = $i + 1
                }
            }
        }

        if ($braceDepth -eq 0) {
            break
        }
    }

    return @($entries)
}

function Test-TomlHasUnescapedBasicStringDelimiter {
    param([string]$Text)

    $escaped = $false
    for ($i = 0; $i -lt $Text.Length; $i++) {
        $character = $Text[$i]
        if ($escaped) {
            $escaped = $false
            continue
        }
        if ($character -eq '\') {
            $escaped = $true
            continue
        }
        if (
            $character -eq '"' -and
            $i + 2 -lt $Text.Length -and
            $Text[$i + 1] -eq '"' -and
            $Text[$i + 2] -eq '"'
        ) {
            return $true
        }
    }

    return $false
}

function Get-DisallowedCodexProjectConfigPins {
    param([string]$Text)

    $pins = [System.Collections.Generic.List[string]]::new()
    $section = "root"
    $multilineStringDelimiter = $null
    $simpleKeyPattern = '(?:"(?:\\.|[^"])*"|''[^'']*''|[A-Za-z0-9_-]+)'

    foreach ($rawLine in [regex]::Split($Text, "`r`n|`n|`r")) {
        if ($null -ne $multilineStringDelimiter) {
            $hasClosingDelimiter = if ($multilineStringDelimiter -eq '"""') {
                Test-TomlHasUnescapedBasicStringDelimiter $rawLine
            }
            else {
                $rawLine.IndexOf($multilineStringDelimiter, [System.StringComparison]::Ordinal) -ge 0
            }
            if ($hasClosingDelimiter) {
                $multilineStringDelimiter = $null
            }
            continue
        }

        $code = Remove-TomlLineComment $rawLine
        $trimmed = $code.Trim()
        if ($trimmed.Length -eq 0) {
            continue
        }
        $tableHeader = [regex]::Match($trimmed, "^\[\s*(?<table>$simpleKeyPattern)\s*\]\s*$")
        if ($tableHeader.Success) {
            $tableName = Get-TomlSimpleKeyName $tableHeader.Groups['table'].Value
            $section = if ($tableName -ceq "agents") { "agents" } else { "other" }
            continue
        }
        if ($trimmed -match '^\[(?:\[[^\]]+\]\]|[^\]]+\])\s*$') {
            $section = "other"
            continue
        }

        $dottedAssignment = [regex]::Match(
            $code,
            "^\s*(?<table>$simpleKeyPattern)\s*\.\s*(?<key>$simpleKeyPattern)\s*="
        )
        if ($section -eq "root" -and $dottedAssignment.Success) {
            $tableName = Get-TomlSimpleKeyName $dottedAssignment.Groups['table'].Value
            $keyName = Get-TomlSimpleKeyName $dottedAssignment.Groups['key'].Value
            if ($tableName -ceq "agents" -and @("default_subagent_model", "default_subagent_reasoning_effort") -ccontains $keyName) {
                $pins.Add("agents.$keyName")
            }
        }

        $assignment = [regex]::Match($code, "^\s*(?<key>$simpleKeyPattern)\s*=")
        $value = $null
        if ($dottedAssignment.Success -or $assignment.Success) {
            $equalsIndex = $code.IndexOf('=')
            $value = $code.Substring($equalsIndex + 1).TrimStart()
        }
        if ($assignment.Success) {
            $keyName = Get-TomlSimpleKeyName $assignment.Groups['key'].Value
            if ($section -eq "root" -and @("model", "model_reasoning_effort") -ccontains $keyName) {
                $pins.Add($keyName)
            }
            elseif ($section -eq "agents" -and @("default_subagent_model", "default_subagent_reasoning_effort") -ccontains $keyName) {
                $pins.Add("agents.$keyName")
            }

            if ($section -eq "root" -and $keyName -ceq "agents" -and $value.StartsWith("{")) {
                foreach ($inlineEntry in @(Get-TomlInlineTableEntries $value)) {
                    $inlineKeyMatch = [regex]::Match($inlineEntry, "^\s*(?<key>$simpleKeyPattern)\s*=")
                    if (-not $inlineKeyMatch.Success) {
                        continue
                    }
                    $inlineKeyName = Get-TomlSimpleKeyName $inlineKeyMatch.Groups['key'].Value
                    if (@("default_subagent_model", "default_subagent_reasoning_effort") -ccontains $inlineKeyName) {
                        $pins.Add("agents.$inlineKeyName")
                    }
                }
            }

        }
        if ($null -ne $value) {
            foreach ($delimiter in @('"""', "'''")) {
                if ($value.StartsWith($delimiter)) {
                    $remainder = $value.Substring($delimiter.Length)
                    $hasClosingDelimiter = if ($delimiter -eq '"""') {
                        Test-TomlHasUnescapedBasicStringDelimiter $remainder
                    }
                    else {
                        $remainder.IndexOf($delimiter, [System.StringComparison]::Ordinal) -ge 0
                    }
                    if (-not $hasClosingDelimiter) {
                        $multilineStringDelimiter = $delimiter
                    }
                    break
                }
            }
        }
    }

    return @($pins | Select-Object -Unique)
}

$profileFiles = [ordered]@{}
foreach ($role in @(
    "discovery_fast", "implementation_fast", "implementation_standard", "implementation_high",
    "architect_high", "reviewer_fast", "reviewer_high"
)) {
    $profileFiles[".codex/agents/$role.toml"] = $role
}

# Independent of the manifest so deleting both a required file and its entry still fails.
$requiredFiles = @(
    "AGENTS.md",
    ".gitignore",
    "CLAUDE.md",
    "docs/README.md",
    "docs/agents/workflow.md",
    "docs/agents/delegation.md",
    "docs/agents/instruction-upgrade-scenarios.md",
    "docs/agents/verification.md",
    "docs/agents/review-routing.md",
    "docs/agents/pr-review.md",
    "docs/agents/code_reviewer.md",
    "docs/agents/reviewers/agent-workflow.md",
    "docs/agents/reviewers/consumer-contract.md",
    "docs/agents/reviewers/performance-scale.md",
    "docs/agents/reviewers/security-boundary.md",
    "docs/agents/reviewers/state-integrity.md",
    "docs/agents/domain.md",
    "docs/agents/glossary.md",
    "docs/agents/heuristics.md",
    "docs/agents/mcp.md",
    "docs/agents/fpf.md",
    "docs/agents/fpf-profile.md",
    "docs/agents/model-selection.md",
    "docs/agents/learning-scenarios.md",
    "docs/prompts/README.md",
    "docs/prompts/agent_upgrade.md",
    "docs/prompts/fw_upgrade.md",
    "docs/prompts/agent_reflection.md",
    "docs/prompts/pr_code_review.md",
    "docs/agents/tasks/index.md",
    "docs/agents/instruction-pack.json",
    "docs/agents/tools/Normalize-TextFiles.ps1",
    "docs/agents/tools/Search-Repo.ps1",
    "docs/agents/tools/Get-PrReviewFacts.ps1",
    "docs/agents/tools/Get-LearningSignals.ps1",
    "docs/agents/tools/Test-LearningSignals.ps1",
    "docs/agents/tools/Test-AgentInstructions.ps1",
    "docs/agents/tools/Test-AgentInstructionFixtures.ps1",
    "docs/agents/tools/Fpf.Common.ps1",
    "docs/agents/tools/Sync-Fpf.ps1",
    "docs/agents/tools/Read-Fpf.ps1",
    "docs/agents/tools/Test-Fpf.ps1"
) + @($profileFiles.Keys)

foreach ($relativePath in $requiredFiles) {
    if (-not (Test-Path -LiteralPath (Get-RepoPath $relativePath))) {
        Add-Failure "Required instruction route is missing: $relativePath"
    }
}
if ($failures.Count -eq 0) {
    Add-Pass "Required instruction and routing files exist."
}

$agentsText = Read-StrictUtf8 (Get-RepoPath "AGENTS.md")
$gitIgnoreText = Read-StrictUtf8 (Get-RepoPath ".gitignore")
$claudeText = Read-StrictUtf8 (Get-RepoPath "CLAUDE.md")
$docsMapText = Read-StrictUtf8 (Get-RepoPath "docs/README.md")
$reviewRoutingText = Read-StrictUtf8 (Get-RepoPath "docs/agents/review-routing.md")
$fpfGuideText = Read-StrictUtf8 (Get-RepoPath "docs/agents/fpf.md")
$fpfProfileText = Read-StrictUtf8 (Get-RepoPath "docs/agents/fpf-profile.md")

if ($claudeText -ne "@AGENTS.md`r`n") {
    Add-Failure "CLAUDE.md must contain only the @AGENTS.md import."
}
else {
    Add-Pass "CLAUDE.md imports AGENTS.md without duplicate guidance."
}

$rootRoutes = @(
    "docs/prompts/agent_upgrade.md",
    "docs/prompts/fw_upgrade.md",
    "docs/agents/workflow.md",
    "docs/agents/verification.md",
    "docs/agents/review-routing.md",
    "docs/agents/pr-review.md",
    "docs/agents/code_reviewer.md",
    "docs/agents/mcp.md",
    "docs/agents/fpf.md",
    "docs/agents/tasks/index.md"
)
foreach ($route in $rootRoutes) {
    if ($agentsText.IndexOf($route, [System.StringComparison]::Ordinal) -lt 0) {
        Add-Failure "AGENTS.md does not route to $route."
    }
}

$mapRoutes = @(
    "agents/workflow.md",
    "agents/delegation.md",
    "agents/instruction-upgrade-scenarios.md",
    "agents/verification.md",
    "agents/review-routing.md",
    "agents/pr-review.md",
    "agents/code_reviewer.md",
    "agents/reviewers/",
    "agents/fpf.md",
    "agents/fpf-profile.md",
    "agents/learning-scenarios.md"
)
foreach ($route in $mapRoutes) {
    if ($docsMapText.IndexOf($route, [System.StringComparison]::Ordinal) -lt 0) {
        Add-Failure "docs/README.md does not route to $route."
    }
}

$overlays = @(
    "reviewers/agent-workflow.md",
    "reviewers/consumer-contract.md",
    "reviewers/performance-scale.md",
    "reviewers/security-boundary.md",
    "reviewers/state-integrity.md"
)
foreach ($overlay in $overlays) {
    if ($reviewRoutingText.IndexOf($overlay, [System.StringComparison]::Ordinal) -lt 0) {
        Add-Failure "Review routing does not reference $overlay."
    }
}
if ($failures.Count -eq 0) {
    Add-Pass "Root, documentation-map, and reviewer routes are connected."
}

$fpfIgnoreRuleCount = [regex]::Matches($gitIgnoreText, '(?m)^/\.codex-local/\r?$').Count
if ($fpfIgnoreRuleCount -ne 1) {
    Add-Failure ".gitignore must contain the exact /.codex-local/ rule once; application-owned rules must be preserved."
}

$fpfGuideRequirements = @(
    "docs/agents/tools/Sync-Fpf.ps1",
    "docs/agents/tools/Read-Fpf.ps1",
    "docs/agents/tools/Test-Fpf.ps1",
    "docs/agents/fpf-adoption.json",
    "-RepositoryEdition",
    "docs/agents/fpf-app.md",
    "https://github.com/ailev/FPF",
    "CC BY 4.0",
    "full commit SHA",
    "last attempt",
    "last success",
    "candidate revision",
    "accepted revision"
)
foreach ($requiredText in $fpfGuideRequirements) {
    if ($fpfGuideText.IndexOf($requiredText, [System.StringComparison]::OrdinalIgnoreCase) -lt 0) {
        Add-Failure "FPF guide is missing required portable contract text: $requiredText"
    }
}
foreach ($requiredText in @("Decision Design", "Systems Engineering", "Computational Thinking", "docs/agents/fpf-app.md", "FPF Core")) {
    if ($fpfProfileText.IndexOf($requiredText, [System.StringComparison]::OrdinalIgnoreCase) -lt 0) {
        Add-Failure "FPF profile is missing required route text: $requiredText"
    }
}
if (-not ($failures | Where-Object { $_ -like 'FPF guide*' -or $_ -like 'FPF profile*' -or $_ -like '.gitignore must contain*' })) {
    Add-Pass "Optional FPF routes, cache boundary, profile families, attribution, and exact ignored cache rule are connected."
}

$delegationConsumers = @{
    "docs/agents/workflow.md" = "delegation.md"
    "docs/agents/review-routing.md" = "docs/agents/delegation.md"
    "docs/prompts/orchestrator.md" = "docs/agents/delegation.md"
}
foreach ($consumer in $delegationConsumers.Keys) {
    $consumerText = Read-StrictUtf8 (Get-RepoPath $consumer)
    if ($consumerText.IndexOf($delegationConsumers[$consumer], [System.StringComparison]::Ordinal) -lt 0) {
        Add-Failure "Delegation consumer does not reach its role/profile owner: $consumer"
    }
}

$delegationText = Read-StrictUtf8 (Get-RepoPath "docs/agents/delegation.md")
foreach ($role in $profileFiles.Values) {
    $isReviewer = $role.StartsWith("reviewer_", [StringComparison]::Ordinal)
    $relativePath = if ($isReviewer) { "docs/agents/review-routing.md" } else { "docs/agents/delegation.md" }
    $text = if ($isReviewer) { $reviewRoutingText } else { $delegationText }
    if ($text -cnotmatch ('(?<![a-zA-Z0-9_])' + [regex]::Escape($role) + '(?![a-zA-Z0-9_])')) {
        Add-Failure "Canonical role owner is missing '$role': $relativePath"
    }
}
if (-not ($failures | Where-Object { $_ -like 'Canonical role owner is missing*' })) {
    Add-Pass "Canonical routing names every project custom-agent role."
}

$textFiles = [System.Collections.Generic.List[string]]::new()
foreach ($relativePath in @("AGENTS.md", ".gitignore", "CLAUDE.md", "docs/README.md", "docs/agents/tasks/index.md")) {
    $path = Get-RepoPath $relativePath
    if (Test-Path -LiteralPath $path) {
        $textFiles.Add($path)
    }
}
$instructionPackPath = Get-RepoPath "docs/agents/instruction-pack.json"
$trackedInstructionPaths = @(& git -C $root ls-files -- "docs/agents" "docs/prompts" 2>$null)
if ($LASTEXITCODE -ne 0) { Add-Failure "git ls-files failed while inventorying active instruction filenames." }
$instructionPack = $null
$managedPaths = @()
try {
    $instructionPack = Read-StrictUtf8 $instructionPackPath | ConvertFrom-Json
    $managedPaths = @($instructionPack.files | ForEach-Object { [string]$_.path })
}
catch { Add-Failure "Instruction-pack metadata cannot be read: $($_.Exception.Message)" }
foreach ($relativePath in @($trackedInstructionPaths + $managedPaths + @($profileFiles.Keys) | Select-Object -Unique)) {
    if (-not (Test-ActiveInstructionPath $relativePath) -and $relativePath -notin $profileFiles.Keys) { continue }
    $path = Get-RepoPath $relativePath
    if ([IO.File]::Exists($path) -and [IO.Path]::GetExtension($path) -in @(".md", ".ps1", ".json", ".toml") -and -not $textFiles.Contains($path)) {
        $textFiles.Add($path)
    }
}
if ((Test-Path -LiteralPath $instructionPackPath) -and -not $textFiles.Contains($instructionPackPath)) {
    $textFiles.Add($instructionPackPath)
}
$codexProjectConfigPath = Get-RepoPath ".codex/config.toml"
if ((Test-Path -LiteralPath $codexProjectConfigPath) -and -not $textFiles.Contains($codexProjectConfigPath)) {
    $textFiles.Add($codexProjectConfigPath)
}

foreach ($path in $textFiles) {
    try {
        $text = Read-StrictUtf8 $path
    }
    catch {
        Add-Failure "${path}: $($_.Exception.Message)"
        continue
    }
    if ([regex]::IsMatch($text, "(?<!`r)`n")) {
        Add-Failure "$path contains LF not preceded by CR."
    }
    if ([regex]::IsMatch($text, "`r(?!`n)")) {
        Add-Failure "$path contains a CR not followed by LF."
    }
}
if (-not ($failures | Where-Object { $_ -match 'UTF-8|BOM|preceded by CR|followed by LF' })) {
    Add-Pass "Active instruction, routing, prompt, and helper text is strict UTF-8 without BOM and CRLF."
}

$seenProfileNames = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
foreach ($relativePath in $profileFiles.Keys) {
    if (-not (Test-Path -LiteralPath (Get-RepoPath $relativePath) -PathType Leaf)) {
        continue
    }
    $text = Read-StrictUtf8 (Get-RepoPath $relativePath)
    foreach ($key in @("name", "description", "model", "model_reasoning_effort")) {
        if (-not (Test-NonemptyTomlString -Text $text -Key $key)) {
            Add-Failure "Custom-agent profile requires a nonempty TOML string for '$key': $relativePath"
        }
    }
    $nameMatch = [regex]::Match($text, '(?m)^name\s*=\s*"(?<name>[^"]+)"\s*$')
    if (-not $nameMatch.Success -or $nameMatch.Groups['name'].Value -cne $profileFiles[$relativePath]) {
        Add-Failure "Custom-agent profile name does not match its stable role id: $relativePath"
    }
    if ($nameMatch.Success -and -not $seenProfileNames.Add($nameMatch.Groups['name'].Value)) {
        Add-Failure "Custom-agent profile name is duplicated: $relativePath"
    }
    # Codex inherits session permissions. Role text describes the task boundary.
    if ($text -match '(?m)^\s*["'']?(sandbox_mode|approval_policy)["'']?\s*=') {
        Add-Failure "Custom-agent profile cannot set inherited permissions: $relativePath"
    }
    $role = $profileFiles[$relativePath]
    $boundary = if ($role.StartsWith("implementation_")) { "assigned files" } else { "read-only" }
    if (-not (Test-NonemptyTomlString -Text $text -Key "developer_instructions" -RequiredText $boundary)) {
        Add-Failure "Custom-agent profile must state its '$boundary' scope in developer_instructions: $relativePath"
    }
}
$semanticPolicyFiles = @(
    "AGENTS.md",
    "docs/agents/workflow.md",
    "docs/agents/delegation.md",
    "docs/agents/review-routing.md",
    "docs/agents/fpf.md",
    "docs/agents/fpf-profile.md",
    "docs/prompts/orchestrator.md",
    "docs/prompts/agent_upgrade.md",
    "docs/prompts/fw_upgrade.md"
)
foreach ($relativePath in $semanticPolicyFiles) {
    $text = Read-StrictUtf8 (Get-RepoPath $relativePath)
    if ($text -match '(?i)\bgpt-\d|model_reasoning_effort\s*=') {
        Add-Failure "Durable semantic workflow contains a model/reasoning pin: $relativePath"
    }
}

if (Test-Path -LiteralPath $codexProjectConfigPath) {
    $projectConfigText = Read-StrictUtf8 $codexProjectConfigPath
    foreach ($pin in @(Get-DisallowedCodexProjectConfigPins $projectConfigText)) {
        Add-Failure "Codex project config contains a disallowed model/reasoning pin: $pin"
    }
}
if (-not ($failures | Where-Object { $_ -match 'Custom-agent profile|semantic workflow|Codex project config' })) {
    Add-Pass "Custom-agent profiles contain replaceable role settings; durable workflow and project configuration remain primary-model-neutral."
}

if ($reviewRoutingText -notmatch '(?i)initial verdict' -or $reviewRoutingText -notmatch '(?i)changed active summar') {
    Add-Failure "Canonical review policy is missing its post-verdict summary-audit guidance."
}
$policyRoutes = @{
    "docs/prompts/agent_upgrade.md" = @("agent_reflection.md", "../agents/fpf.md#self-improvement", "../agents/review-routing.md")
    "docs/prompts/agent_reflection.md" = @("../agents/tools/Get-LearningSignals.ps1", "../agents/fpf-profile.md")
    "docs/agents/code_reviewer.md" = @("docs/agents/review-routing.md")
    "docs/prompts/orchestrator.md" = @("docs/agents/workflow.md", "docs/agents/review-routing.md", "docs/agents/code_reviewer.md")
}
foreach ($relativePath in $profileFiles.Keys) {
    if ($profileFiles[$relativePath].StartsWith("reviewer_", [System.StringComparison]::Ordinal)) {
        $policyRoutes[$relativePath] = @("docs/agents/review-routing.md", "docs/agents/code_reviewer.md")
    }
}
foreach ($relativePath in $policyRoutes.Keys) {
    if (-not (Test-Path -LiteralPath (Get-RepoPath $relativePath) -PathType Leaf)) {
        continue
    }
    $text = Read-StrictUtf8 (Get-RepoPath $relativePath)
    foreach ($route in $policyRoutes[$relativePath]) {
        if ($text.IndexOf($route, [System.StringComparison]::Ordinal) -lt 0) {
            Add-Failure "Policy consumer does not route to ${route}: $relativePath"
        }
    }
}
if (-not ($failures | Where-Object { $_ -like 'Canonical review policy*' -or $_ -like 'Policy consumer*' })) {
    Add-Pass "Maintenance, review and summary-audit routes are connected."
}

try {
    if ([int]$instructionPack.schemaVersion -ne 1 -or [string]::IsNullOrWhiteSpace([string]$instructionPack.packVersion) -or @($instructionPack.files).Count -eq 0) {
        Add-Failure "Instruction-pack metadata has an unsupported schema or missing version."
    }
    elseif ([string]$instructionPack.packVersion -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
        Add-Failure "Instruction-pack version must use major.minor.patch release format."
    }
    foreach ($entry in @($instructionPack.files)) {
        if ([string]::IsNullOrWhiteSpace([string]$entry.path) -or [string]::IsNullOrWhiteSpace([string]$entry.upgradeMode)) {
            Add-Failure "Instruction-pack entry is missing path or upgradeMode."
            continue
        }
        if (-not (Test-Path -LiteralPath (Get-RepoPath ([string]$entry.path)) -PathType Leaf)) {
            Add-Failure "Instruction-pack managed path is missing: $($entry.path)"
        }
    }
    foreach ($duplicate in @($managedPaths | Group-Object | Where-Object { $_.Count -gt 1 })) {
        Add-Failure "Instruction-pack managed path is duplicated: $($duplicate.Name)"
    }
    foreach ($relativePath in $trackedInstructionPaths) {
        if (-not (Test-ActiveInstructionPath $relativePath)) { continue }
        # A deliberate working-tree deletion may retire its ownership in the same change.
        if ([IO.File]::Exists((Get-RepoPath $relativePath)) -and $managedPaths -notcontains $relativePath) {
            Add-Failure "Instruction-pack omits tracked instruction/helper/test file: $relativePath"
        }
    }
    foreach ($relativePath in $managedPaths) {
        if ($relativePath -match $protectedPathPattern) {
            Add-Failure "Instruction-pack must preserve this application/private path: $relativePath"
        }
    }
    foreach ($relativePath in $requiredFiles) {
        if ($relativePath -match $protectedPathPattern) { continue }
        $mode = switch ($relativePath) {
            ".gitignore" { "merge-ignore-rule" }
            "CLAUDE.md" { "replace-import" }
            "docs/agents/instruction-pack.json" { "replace-metadata" }
            default { if ($profileFiles.Contains($relativePath)) { "replace-profile" } else { "merge" } }
        }
        $entries = @($instructionPack.files | Where-Object { $_.path -ceq $relativePath })
        if ($entries.Count -ne 1 -or $entries[0].upgradeMode -cne $mode) {
            Add-Failure "Instruction-pack must manage required path exactly once with ${mode}: $relativePath"
        }
    }
    $preservedApplicationPaths = @($instructionPack.preserveInCopiedApplications | ForEach-Object { [string]$_ })
    foreach ($preservedPath in @("docs/agents/fpf-app.md", "docs/agents/fpf-adoption.json", "docs/agents/pr-review-policy.json", ".codex-local/fpf/")) {
        if ($preservedApplicationPaths -notcontains $preservedPath) {
            Add-Failure "Instruction-pack copied-application preservation is missing: $preservedPath"
        }
    }
    $validationCommands = @($instructionPack.validation | ForEach-Object { [string]$_ })
    foreach ($expectedCommand in @(
        "pwsh -NoProfile -File docs/agents/tools/Test-AgentInstructions.ps1",
        "pwsh -NoProfile -File docs/agents/tools/Test-AgentInstructionFixtures.ps1",
        "pwsh -NoProfile -File docs/agents/tools/Test-Fpf.ps1",
        "pwsh -NoProfile -File docs/agents/tools/Test-LearningSignals.ps1",
        "pwsh -NoProfile -File docs/agents/tools/Normalize-TextFiles.ps1 -Check <changed-pack-files>",
        "git diff --check"
    )) {
        if ($validationCommands -notcontains $expectedCommand) {
            Add-Failure "Instruction-pack validation command is missing: $expectedCommand"
        }
    }
    if ($instructionPack.minimumPowerShellVersion -cne "7.6") {
        Add-Failure "Instruction-pack development tools must require PowerShell 7.6 or newer."
    }
    foreach ($relativePath in $managedPaths) {
        if ($relativePath -notmatch '^docs/agents/tools/.+\.ps1$') { continue }
        $path = Get-RepoPath $relativePath
        if (-not [IO.File]::Exists($path)) { continue }
        $parseErrors = $null
        $ast = [Management.Automation.Language.Parser]::ParseFile($path, [ref]$null, [ref]$parseErrors)
        if ($parseErrors) { Add-Failure "Managed script has a PowerShell parse error: $relativePath" }
        if ($ast.ScriptRequirements?.RequiredPSVersion -ne [version]$instructionPack.minimumPowerShellVersion) {
            Add-Failure "Managed development script must require PowerShell 7.6: $relativePath"
        }
    }
}
catch {
    Add-Failure "Instruction-pack metadata is invalid: $($_.Exception.Message)"
}
if (-not ($failures | Where-Object { $_ -match '^Instruction-pack' })) {
    Add-Pass "Versioned instruction-pack metadata resolves every managed file."
}

$portableSharedFiles = @($requiredFiles + $managedPaths | Select-Object -Unique | Where-Object {
    $_ -and $_ -notmatch $protectedPathPattern
})
$privateIdentifiers = @($PrivateIdentifier | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
foreach ($relativePath in $portableSharedFiles) {
    $text = Read-StrictUtf8 (Get-RepoPath $relativePath)
    if ($text -match '(?i)C:\\Users\\|C:\\DOCS_PROJ\\') {
        Add-Failure "Portable shared file contains a private machine path: $relativePath"
    }
    foreach ($identifier in $privateIdentifiers) {
        if ($text.IndexOf($identifier, [System.StringComparison]::OrdinalIgnoreCase) -ge 0) {
            Add-Failure "Portable shared file contains a supplied private identifier: $relativePath"
        }
    }
}
if ($null -ne $instructionPack -and -not ($failures | Where-Object { $_ -match '^Portable shared file contains .*private' })) {
    Add-Pass "Portable shared policy files, including every instruction-pack managed file, contain no private machine paths or supplied private identifiers."
}

$linkFiles = $portableSharedFiles | Where-Object { $_.EndsWith(".md", [System.StringComparison]::OrdinalIgnoreCase) -and $_ -ne "CLAUDE.md" }
foreach ($relativePath in $linkFiles) {
    $filePath = Get-RepoPath $relativePath
    $baseDirectory = [System.IO.Path]::GetDirectoryName($filePath)
    $text = Read-StrictUtf8 $filePath
    foreach ($match in [regex]::Matches($text, '(?<!!)\[[^\]]+\]\((?<target>[^)]+)\)')) {
        $target = $match.Groups['target'].Value.Trim()
        if ($target.StartsWith('<') -and $target.EndsWith('>')) {
            $target = $target.Substring(1, $target.Length - 2)
        }
        if ($target -match '^(?i:https?://|mailto:|#|/)') {
            continue
        }
        $pathPart = ($target -split '#', 2)[0]
        if ([string]::IsNullOrWhiteSpace($pathPart)) {
            continue
        }
        $decoded = [System.Uri]::UnescapeDataString($pathPart)
        $resolvedTarget = [System.IO.Path]::GetFullPath((Join-Path $baseDirectory $decoded))
        if (-not (Test-Path -LiteralPath $resolvedTarget)) {
            Add-Failure "Broken local link in ${relativePath}: $target"
        }
    }
}
if (-not ($failures | Where-Object { $_ -like 'Broken local link*' })) {
    Add-Pass "Local links in shared policy and managed Markdown files resolve."
}

$tasksDirectory = Get-RepoPath "docs/agents/tasks"
$indexText = Read-StrictUtf8 (Join-Path $tasksDirectory "index.md")
$indexMatches = [regex]::Matches($indexText, '`(?<name>summary-[^`/\\]+\.md)`')
$indexNames = @($indexMatches | ForEach-Object { $_.Groups['name'].Value })
$trackedSummaryPaths = @(& git -C $root ls-files -- "docs/agents/tasks/summary-*.md" 2>$null)
if ($LASTEXITCODE -ne 0) {
    Add-Failure "git ls-files failed while validating tracked task-summary index coverage."
    $trackedSummaryPaths = @()
}

$indexCounts = @{}
foreach ($group in $indexNames | Group-Object) {
    $indexCounts[$group.Name] = $group.Count
    if ($group.Count -ne 1) {
        Add-Failure "Task index references $($group.Name) $($group.Count) times."
    }
    if (-not (Test-Path -LiteralPath (Join-Path $tasksDirectory $group.Name))) {
        Add-Failure "Task index references a missing summary: $($group.Name)"
    }
}
foreach ($summaryPath in $trackedSummaryPaths) {
    $summaryName = [System.IO.Path]::GetFileName($summaryPath)
    $count = [int]$indexCounts[$summaryName]
    if ($count -ne 1) {
        Add-Failure "Tracked task summary must have exactly one index entry: $summaryName (found $count)."
    }
}
if (-not ($failures | Where-Object { $_ -match '^Task index|^Tracked task summary|task-summary index coverage' })) {
    Add-Pass "Task index entries resolve and tracked summaries are indexed exactly once; unrelated untracked summaries and status wording were not interpreted."
}

$trackedUrlFiles = @(& git -C $root ls-files -- "*/url.html" 2>$null)
if ($LASTEXITCODE -ne 0) {
    Add-Failure "git ls-files failed while validating ParsePage url.html literals."
}
else {
    foreach ($relativePath in $trackedUrlFiles) {
        $bytes = [System.IO.File]::ReadAllBytes((Get-RepoPath $relativePath))
        if ($bytes -contains 0x0A -or $bytes -contains 0x0D) {
            Add-Failure "ParsePage route literal contains a newline byte: $relativePath"
        }
    }
}
if (-not ($failures | Where-Object { $_ -match 'url\.html|git ls-files' })) {
    Add-Pass "Tracked ParsePage url.html route literals are single-line with no newline byte."
}

foreach ($message in $passes) {
    Write-Host "PASS: $message"
}
foreach ($message in $failures) {
    Write-Host "FAIL: $message" -ForegroundColor Red
}

if ($failures.Count -gt 0) {
    exit 1
}

Write-Host "Agent instruction validation passed."
