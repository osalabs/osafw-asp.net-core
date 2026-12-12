#Requires -Version 7.6

<#
.SYNOPSIS
Tests instruction inventory, project configuration and protected paths in an isolated Git fixture.
#>
[CmdletBinding()]
param([switch]$KeepArtifacts)
. (Join-Path $PSScriptRoot "Fpf.Common.ps1")
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../../.."))
$fixtureRoot = Join-Path $repoRoot ("artifacts/instruction-fixtures-" + [guid]::NewGuid().ToString("N"))
$passed = 0
$isComplete = $false

function Write-InstructionFixture {
    param([string]$Relative, [string]$Content)
    $path = Join-Path $script:fixtureRoot $Relative
    Assert-FpfDirectory $path
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::WriteAllText($path, ($Content -replace "\r?\n", "`r`n"), $script:FpfUtf8)
}

function Invoke-InstructionFixtureGit {
    param([string[]]$Arguments)
    [void](Invoke-FpfGit -Arguments (@("-C", $script:fixtureRoot) + $Arguments))
}

function Assert-InstructionFixture {
    param([bool]$Condition, [string]$Name)
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:passed++
    Write-Output "PASS: $Name"
}

function Invoke-InstructionValidator {
    param([int]$ExpectedExit = 0, [string]$PrivateIdentifier)
    $arguments = @("-NoProfile", "-NonInteractive", "-File",
        (Join-Path $PSScriptRoot "Test-AgentInstructions.ps1"), "-RepoRoot", $script:fixtureRoot)
    if ($PrivateIdentifier) { $arguments += @("-PrivateIdentifier", $PrivateIdentifier) }
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = [Environment]::ProcessPath
    foreach ($arg in $arguments) { $info.ArgumentList.Add($arg) }
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $info
    try {
        [void]$process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(90000)) { $process.Kill(); throw "Instruction fixture timed out." }
        $exitCode = $process.ExitCode
        $text = $stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult()
    }
    finally { $process.Dispose() }
    if ($exitCode -ne $ExpectedExit) { throw "Validator returned $exitCode instead of $ExpectedExit : $text" }
    return $text
}

function Save-InstructionFixtureManifest {
    param($Manifest)
    Write-InstructionFixture "docs/agents/instruction-pack.json" (($Manifest | ConvertTo-Json -Depth 12) + "`n")
}

try {
    [void][IO.Directory]::CreateDirectory($fixtureRoot)
    Invoke-InstructionFixtureGit @("init", "-b", "main", "--template=")
    $manifestText = [IO.File]::ReadAllText((Join-Path $repoRoot "docs/agents/instruction-pack.json"))
    $manifest = $manifestText | ConvertFrom-Json
    foreach ($entry in $manifest.files) {
        $source = Join-Path $repoRoot $entry.path
        $destination = Join-Path $fixtureRoot $entry.path
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
        [IO.File]::Copy($source, $destination)
    }
    foreach ($name in @("domain", "glossary", "heuristics")) { Write-InstructionFixture ("docs/agents/" + $name + ".md") "# Application-owned fixture`n" }
    # Keep fixture cost and contents independent of the checkout's task history.
    $indexPath = "docs/agents/tasks/index.md"
    $summaryEntry = '- `summary-fixture.md` - Isolated history.'
    Write-InstructionFixture $indexPath $summaryEntry
    Write-InstructionFixture "docs/agents/tasks/summary-fixture.md" "# Fixture"
    # Local-link validation needs existing destinations, not application contents.
    foreach ($entry in @($manifest.files | Where-Object { $_.path.EndsWith(".md") })) {
        $file = Join-Path $fixtureRoot $entry.path
        foreach ($match in [regex]::Matches([IO.File]::ReadAllText($file), '(?<!!)\[[^\]]+\]\((?<target>[^)]+)\)')) {
            $target = $match.Groups["target"].Value.Trim().Trim("<", ">")
            if ($target -match '^(?i:https?://|mailto:|#|/)') { continue }
            $target = [Uri]::UnescapeDataString(($target -split "#", 2)[0])
            if (-not $target) { continue }
            $destination = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetDirectoryName($file)) $target))
            if (-not $destination.StartsWith($fixtureRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw "Fixture link escapes its root." }
            if (Test-Path -LiteralPath $destination) { continue }
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
            if ($target.EndsWith("/")) { [void][IO.Directory]::CreateDirectory($destination) }
            else { [IO.File]::WriteAllText($destination, "# Link-target fixture`r`n", $script:FpfUtf8) }
        }
    }
    Invoke-InstructionFixtureGit @("add", ".")
    $null = Invoke-InstructionValidator
    Assert-InstructionFixture $true "copied instruction pack passes with preserved application-owned destinations"

    Write-InstructionFixture $indexPath "# Empty index"
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*summary-fixture.md (found 0)*") "missing index entry for a tracked summary is detected"
    Write-InstructionFixture $indexPath "$summaryEntry`n$summaryEntry"
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*summary-fixture.md (found 2)*") "duplicate index entries for a tracked summary are detected"
    Write-InstructionFixture $indexPath $summaryEntry

    # Exercise the real project configuration path only in this disposable copy.
    $configPolicyCases = @(
        @{ Name = "model-neutral agents table"; Pin = ""
           Text = "[agents]`r`nmax_concurrent_threads_per_session = 8`r`ninterrupt_message = true`r`n" }
        @{ Name = "model-neutral dotted agents key"; Pin = ""
           Text = "agents.max_concurrent_threads_per_session = 6`r`n" }
        @{ Name = "comments and multiline values"; Pin = ""
           Text = "# model = `"ignored`"`r`nnotes = `"`"`"`r`nmodel = `"also ignored`"`r`n`"`"`"`r`n" }
        @{ Name = "escaped multiline basic-string delimiter"; Pin = ""
           Text = 'developer_instructions = """' + "`r`n" + 'example = \"""' + "`r`n" + 'model = "inside instructions"' + "`r`n" + '"""' + "`r`n" }
        @{ Name = "dotted multiline value then primary pin"; Pin = "model"
           Text = "metadata.note = `"`"`"`r`nmodel = `"ignored`"`r`n`"`"`"`r`nmodel = `"pinned`"`r`n" }
        @{ Name = "primary model pin"; Pin = "model"
           Text = "model = `"pinned`"`r`n" }
        @{ Name = "quoted primary reasoning pin"; Pin = "model_reasoning_effort"
           Text = "`"model_reasoning_effort`" = `"high`"`r`n" }
        @{ Name = "agents table model default"; Pin = "agents.default_subagent_model"
           Text = "[agents]`r`ndefault_subagent_model = `"pinned`"`r`n" }
        @{ Name = "dotted agents reasoning default"; Pin = "agents.default_subagent_reasoning_effort"
           Text = "agents.default_subagent_reasoning_effort = `"high`"`r`n" }
        @{ Name = "inline agents model default"; Pin = "agents.default_subagent_model"
           Text = "agents = { max_concurrent_threads_per_session = 4, default_subagent_model = `"pinned`" }`r`n" }
        @{ Name = "inline text and nested values mentioning defaults"; Pin = ""
           Text = "agents = { note = `", default_subagent_model = text only`", values = [{ default_subagent_reasoning_effort = `"nested`" }], max_concurrent_threads_per_session = 4 }`r`n" }
        @{ Name = "case-sensitive unrelated keys"; Pin = ""
           Text = "Model = `"not a Codex model key`"`r`nAgents.default_subagent_model = `"not an agents key`"`r`n" }
        @{ Name = "escaped primary model pin"; Pin = "model"
           Text = "`"mo\u0064el`" = `"pinned`"`r`n" }
        @{ Name = "escaped agents table model default"; Pin = "agents.default_subagent_model"
           Text = "[`"a\u0067ents`"]`r`ndefault_subagent_model = `"pinned`"`r`n" }
        @{ Name = "escaped dotted agents reasoning default"; Pin = "agents.default_subagent_reasoning_effort"
           Text = "`"a\u0067ents`".default_subagent_reasoning_effort = `"high`"`r`n" }
        @{ Name = "escaped inline agents model default"; Pin = "agents.default_subagent_model"
           Text = "agents = { `"default_subagent_\u006dodel`" = `"pinned`" }`r`n" }
    )
    foreach ($case in $configPolicyCases) {
        Write-InstructionFixture ".codex/config.toml" $case.Text
        $output = Invoke-InstructionValidator -ExpectedExit ([int][bool]$case.Pin)
        $pins = [regex]::Matches($output, '(?m)^FAIL: Codex project config contains a disallowed model/reasoning pin: ([^\r\n]+)')
        Assert-InstructionFixture (($pins | ForEach-Object { $_.Groups[1].Value }) -join "|" -ceq $case.Pin) $case.Name
    }
    Write-InstructionFixture ".codex/config.toml" "[agents]`nmax_concurrent_threads_per_session = 6`n"

    $modified = $manifestText | ConvertFrom-Json
    $modified.files = @($modified.files | Where-Object { $_.path -notin @(".codex/agents/reviewer_high.toml", "docs/prompts/fw_upgrade.md") })
    Save-InstructionFixtureManifest $modified
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*replace-profile: .codex/agents/reviewer_high.toml*") "a required role cannot be omitted from the pack"
    Assert-InstructionFixture ($failure -like "*merge: docs/prompts/fw_upgrade.md*") "the framework upgrade prompt ships with copied instructions"
    Write-InstructionFixture "docs/agents/instruction-pack.json" $manifestText

    $rootInstructions = [IO.File]::ReadAllText((Join-Path $fixtureRoot "AGENTS.md"))
    Write-InstructionFixture "AGENTS.md" ($rootInstructions -replace 'docs/prompts/(agent|fw)_upgrade\.md', 'docs/prompts/README.md')
    $failure = Invoke-InstructionValidator 1
    foreach ($promptPath in @("docs/prompts/agent_upgrade.md", "docs/prompts/fw_upgrade.md")) {
        Assert-InstructionFixture ($failure -like "*AGENTS.md does not route to $promptPath*") "root instructions route directly to $promptPath"
    }
    Write-InstructionFixture "AGENTS.md" $rootInstructions

    $upgradePath = "docs/prompts/agent_upgrade.md"
    $upgrade = [IO.File]::ReadAllText((Join-Path $fixtureRoot $upgradePath))
    Write-InstructionFixture $upgradePath ($upgrade.Replace("agent_reflection.md", "README.md").Replace("../agents/fpf.md#self-improvement", "../agents/fpf.md"))
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*does not route to agent_reflection.md*" -and
        $failure -like "*does not route to ../agents/fpf.md#self-improvement*") "maintenance must reach experience review and FPF adoption even when other links resolve"
    Write-InstructionFixture $upgradePath $upgrade

    $searchPath = "docs/agents/tools/Search-Repo.ps1"
    $search = [IO.File]::ReadAllText((Join-Path $fixtureRoot $searchPath))
    Write-InstructionFixture $searchPath ($search -replace '(?im)^#Requires -Version .+', '#Requires -Version 7.4')
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*must require PowerShell 7.6*") "a managed helper cannot silently lower the development prerequisite"
    Write-InstructionFixture $searchPath $search

    $profilePath = ".codex/agents/reviewer_high.toml"
    $profile = [IO.File]::ReadAllText((Join-Path $fixtureRoot $profilePath))
    Write-InstructionFixture $profilePath ($profile -replace '(?m)^model = "[^"]+"', 'model = "fixture-model"')
    $null = Invoke-InstructionValidator
    Assert-InstructionFixture $true "a copied application can change the model while retaining the role contract"
    Write-InstructionFixture $profilePath ($profile + "`nsandbox_mode = `"read-only`"`n")
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*cannot set inherited permissions*") "profile cannot promise a sandbox setting the runtime ignores"
    Write-InstructionFixture $profilePath ($profile -replace '(?i)read-only', 'unrestricted')
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*scope in developer_instructions*") "reviewer instructions require an explicit read-only boundary"
    Write-InstructionFixture $profilePath $profile

    foreach ($relative in @("docs/agents/pr-review-policy.json", "docs/agents/fpf-adoption.json")) {
        Write-InstructionFixture $relative "Application-owned fixture"
        $modified = $manifestText | ConvertFrom-Json
        $modified.files += [pscustomobject]@{ path = $relative; upgradeMode = "merge" }
        Save-InstructionFixtureManifest $modified
        $failure = Invoke-InstructionValidator 1
        Assert-InstructionFixture ($failure -like "*must preserve this application/private path*") "instruction upgrades cannot own application review or adoption decisions"
    }
    Write-InstructionFixture "docs/agents/instruction-pack.json" $manifestText

    foreach ($relative in @("docs/agents/domain.md", "docs/agents/glossary.md", "docs/agents/heuristics.md",
            "docs/agents/local_instructions.md", "docs/agents/fpf-app.md", "docs/agents/tools/unrelated-untracked.ps1",
            ".codex/agents/personal-profile.toml")) {
        Write-InstructionFixture $relative ""
        [IO.File]::WriteAllBytes((Join-Path $fixtureRoot $relative), [byte[]]@(0xc3, 0x28))
    }
    $null = Invoke-InstructionValidator
    Assert-InstructionFixture $true "protected knowledge private context personal profiles and unrelated untracked content are not read"

    $newPath = "docs/agents/tools/tests/unowned-fixture.ps1"
    Write-InstructionFixture $newPath "# New tracked helper fixture`n"
    Invoke-InstructionFixtureGit @("add", "--", $newPath)
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*omits tracked instruction/helper/test file*") "tracked nested helpers and tests require manifest ownership"
    [IO.File]::Delete((Join-Path $fixtureRoot $newPath))
    $null = Invoke-InstructionValidator
    Assert-InstructionFixture $true "a working-tree deletion can retire its manifest ownership in the same change"
    Invoke-InstructionFixtureGit @("rm", "--cached", "--", $newPath)

    $modified = $manifestText | ConvertFrom-Json
    $modified.files = @($modified.files | Where-Object { $_.path -ne "docs/agents/tools/Search-Repo.ps1" })
    Save-InstructionFixtureManifest $modified
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*omits tracked instruction/helper/test file: docs/agents/tools/Search-Repo.ps1*") "removing a live managed helper cannot evade the inventory"
    Write-InstructionFixture "docs/agents/instruction-pack.json" $manifestText

    $modified = $manifestText | ConvertFrom-Json
    $modified.files += [pscustomobject]@{ path = "docs/agents/tools/unrelated-untracked.ps1"; upgradeMode = "merge" }
    Save-InstructionFixtureManifest $modified
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*UTF-8*") "a deliberately declared untracked helper is validated"
    Write-InstructionFixture "docs/agents/tools/unrelated-untracked.ps1" "#Requires -Version 7.6`n# Explicit active helper`n"
    $null = Invoke-InstructionValidator
    Assert-InstructionFixture $true "a valid explicitly declared new helper passes without staging"
    Write-InstructionFixture "docs/agents/instruction-pack.json" $manifestText

    $modified = $manifestText | ConvertFrom-Json
    $modified.files += [pscustomobject]@{ path = "docs/agents/fpf-app.md"; upgradeMode = "merge" }
    Save-InstructionFixtureManifest $modified
    $failure = Invoke-InstructionValidator 1
    Assert-InstructionFixture ($failure -like "*must preserve*" -and $failure -notlike "*not strict UTF-8*") "manifest cannot take ownership of a protected application profile or read its contents"
    Write-InstructionFixture "docs/agents/instruction-pack.json" $manifestText

    foreach ($alias in @('docs\agents\fpf-app.md', 'docs//agents/local_instructions.md', 'docs/agents/fpf-app.md.', 'docs/agents/FPF-AP~1.MD')) {
        $modified = $manifestText | ConvertFrom-Json
        $modified.files += [pscustomobject]@{ path = $alias; upgradeMode = "merge" }
        Save-InstructionFixtureManifest $modified
        $failure = Invoke-InstructionValidator 1
        Assert-InstructionFixture ($failure -like "*canonical*" -and $failure -notlike "*not strict UTF-8*") "manifest aliases are rejected before protected content access"
    }
    Write-InstructionFixture "docs/agents/instruction-pack.json" $manifestText

    $outside = Join-Path $fixtureRoot "outside-managed"
    [void][IO.Directory]::CreateDirectory($outside)
    [IO.File]::WriteAllText((Join-Path $outside "escape.ps1"), "SYNTHETIC-PRIVATE-CONTENT", $script:FpfUtf8)
    $redirect = Join-Path $fixtureRoot "docs/agents/tools/redirected"
    [void](New-Item -ItemType Junction -Path $redirect -Target $outside)
    try {
        $modified = $manifestText | ConvertFrom-Json
        $modified.files += [pscustomobject]@{ path = "docs/agents/tools/redirected/escape.ps1"; upgradeMode = "merge" }
        Save-InstructionFixtureManifest $modified
        $failure = Invoke-InstructionValidator 1
        Assert-InstructionFixture ($failure -like "*symlink or junction*" -and $failure -notlike "*SYNTHETIC-PRIVATE-CONTENT*") "managed redirected paths are rejected before content access"
    }
    finally { [IO.Directory]::Delete($redirect, $false) }
    Write-InstructionFixture "docs/agents/instruction-pack.json" $manifestText
    $guidePath = Join-Path $fixtureRoot "docs/agents/workflow.md"
    $guide = [IO.File]::ReadAllText($guidePath)
    Write-InstructionFixture "docs/agents/workflow.md" ($guide + "`nSynthetic-private-marker`n")
    $failure = Invoke-InstructionValidator 1 "Synthetic-private-marker"
    Assert-InstructionFixture ($failure -like "*supplied private identifier*" -and $failure -notlike "*Synthetic-private-marker*") "private-identifier checks accept transient inputs and report paths without echoing values"
    Write-InstructionFixture "docs/agents/workflow.md" $guide
    $null = Invoke-InstructionValidator
    Assert-InstructionFixture $true "restored fixture passes after negative controls"
    $isComplete = $true
}
finally {
    if ($isComplete -and -not $KeepArtifacts) {
        $allowed = Join-Path $repoRoot "artifacts"
        if (-not [IO.Path]::GetFullPath($fixtureRoot).StartsWith($allowed + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw "Unsafe fixture cleanup root." }
        [void]@(Get-FpfTreePaths $fixtureRoot)
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
    else { Write-Output "Fixture evidence retained: $fixtureRoot" }
}
Write-Output "Passed $passed instruction fixture assertions on PowerShell $($PSVersionTable.PSVersion)."
