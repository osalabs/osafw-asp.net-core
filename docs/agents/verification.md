# Verification and Work Isolation

Use the smallest check that can falsify the touched behavior, then add checks in proportion to compatibility, security, persistence, deployment, and downstream risk. Record exact commands/results and material omissions in the active summary or final response.

Limit claims to the inputs, configurations, providers and consumers a check actually covers. When combining checks, ask whether they could all pass while the required use fails. For example, if a renderer test supplies a different field shape than the generator emits, verify the renderer with the generated shape when that difference matters.

For a new or changed reusable check, verify that it distinguishes a relevant failure from a legitimate passing case. An aggregate pass rate cannot supply a missing observation. Beyond required coverage, prefer checks that can change the fix, confidence in a claim or the next action enough to justify their cost. Use the [FPF question map](fpf-profile.md) if that connection is unclear. Record material limits in the existing task evidence.

## Development prerequisites

Use PowerShell 7.6 LTS or newer (`pwsh`) for the development scripts. Check a prerequisite when the next step needs it, reusing a known working version. Use `pwsh --version` if uncertain. Git is needed for repository operations, ripgrep for broad search and the project SDK for builds. Deployment and scheduled server scripts retain [Windows PowerShell 5.1 support](../deploy.md#prerequisites).

If `pwsh` is missing or older on Windows, offer the appropriate command through normal Codex permission approval. Use `winget install --id Microsoft.PowerShell --exact --source winget` or `winget upgrade --id Microsoft.PowerShell --exact --source winget`. Respect installation scope and machine policy. Never install or upgrade during read-only or no-setup work. When installation is unavailable, give [manual installation steps](https://learn.microsoft.com/powershell/scripting/install/install-powershell-on-windows) and continue independent work. Reopen the shell if needed and verify the version before retrying.

## Retained tests and everyday execution

Retain a test when it can catch an identifiable behavioral regression. Before adding one, inspect existing coverage and prefer the nearest useful public boundary. A request to run browser/provider checks does not by itself justify new permanent tests; avoid repeating existing scenarios on another provider without a distinct provider-specific risk. Do not test ordinary field storage, repeat direct assignments, pin incidental wording, or duplicate renderer coverage inside controller tests. Simple security defaults, persisted identifiers and compatibility contracts can still justify a small test. Controller tests normally assert authorization, validation, page state and effects.

For routine edits to stock template labels, attributes, or layout, use a one-off render or browser check. When a wrapper changes and alignment matters, compare the affected controls and neighboring rows before and after in the stock layout with its styles loaded. Exercise the relevant widths and layout variants. An accessible-name or keyboard assertion alone cannot establish visual alignment. Keep a rendered-output regression when it protects a distinct template or application contract, such as preventing duplicate attributes, preserving a configured zero, escaping at a new boundary, or keeping private values off the page. Extend the closest existing scenario where it covers the same boundary and assert only the behavior at risk. Test ParsePage behavior in its parser suite.

Merge duplicate scenarios only when distinct boundaries and failure diagnostics survive. Name the retained replacement when deleting duplicate coverage. Temporary diagnostic probes may be discarded; meaningful regression protection must remain. Record verified facts and durable rules, not an agent's confidence or a past passing result as proof of future correctness. Avoid production test-only APIs and speculative abstractions.

**Copied applications.** An instruction-pack upgrade does not install test infrastructure. Check for `scripts/test.ps1` and its build and fixture support before using the runner. If any part is missing, use the app's existing test entrypoints. Follow the app's schema and provider contracts. Do not translate SQL Server-only features to SQLite just for testing.

**Choose a profile.** Run `pwsh -NoProfile -File scripts/test.ps1` for everyday isolated checks. Match the profile to the affected behavior.

- The default `Fast` profile enables SQLite for the test build only and preserves other project symbols. It excludes browser and SQL Server tests.
- Use `-Profile Browser` for browser tests or `-Profile SqlServer` for SQL Server tests.
- Use `-Profile Full` for all four stages (`Default`, `Fast`, `Browser`, `SqlServer`), covering both the default and SQLite builds.

Narrow any profile with `-Filter 'FullyQualifiedName~ClassName'`. Optional compile features still require their symbol-specific checks. See [checks by change type](#verification-entrypoints-by-change-type) for separate tooling fixtures.

**Setup and prerequisites.** Use the runner for automatic profile selection and setup. Raw `dotnet test` does not provision SQL Server. A missing prerequisite for a build or a matched test fails the run.

- Browser tests in `Browser` and `Full` require browser dependencies and restored frontend assets. The runner does not install them or silently skip matching tests.
- SQL Server tests require [explicit permission to create a disposable database](#resource-ownership-and-concurrency). They create and remove a uniquely named database on `(localdb)\MSSQLLocalDB` by default. The `-SqlServer` option selects another test server with Windows authentication and database-create permission.
- SQLite fixtures use unique temporary files with pooling disabled.

The test fixtures use no application connection settings or development data. Keep assembly-level serial execution while process environment and caches remain shared. Run focused checks while iterating and broaden for affected risks. Do not repeat a passing full suite after unrelated wording changes.

**Report coverage by stage.** Report build/restore separately from test execution. Distinguish removed overhead from excluded integration checks. Use each stage's executed test count to identify what the run covered.

Only a filtered `Full` run allows stages with no matches. At least one test must execute across that run. Every other run requires at least one executed test per stage.

For example, a filtered `Full` run can pass with only `Fast` matches. That run leaves browser and SQL Server behavior unverified. It also cannot tell you whether the browser is installed.

## Verification outcomes

Classify material verification in the existing task evidence:

- **Passed:** executed and met the expectation.
- **Failed:** executed and did not meet it; call a failure pre-existing only with baseline evidence.
- **Not required:** the affected contracts do not need it; state why.
- **Skipped:** useful but deliberately omitted; state the reason and remaining risk.
- **Blocked:** required evidence is unavailable; state the prerequisite. It remains blocking until resolved or explicitly accepted.

A reviewed test is not an executed test. An external cause does not make required evidence optional. Continue independent work, but do not declare completion while a material in-scope requirement or necessary check remains blocked.

## Resource ownership and concurrency

| Resource | Isolation / ownership rule | Cleanup rule |
| --- | --- | --- |
| Source files | A worktree isolates branches, not simultaneous edits inside one worktree. Give each concurrent editor explicit file ownership; keep shared-contract integration with one agent. | Revert nothing you did not create. Remove only task-owned disposable files. |
| Git worktrees | Use a separate worktree for a long independent branch, risky experiment, or parallel implementation whose source/build state must differ. Skip it for short sequential work or when a shared database/external dependency remains the real bottleneck. | Confirm the worktree path, branch, status, and ownership before removal. Do not remove a dirty or user-owned worktree. |
| `bin` / `obj` / build output | Each worktree has its own ordinary output, but Visual Studio/IIS can lock it. Use a unique absolute `OutDir` under `artifacts/assistant_<task>/` when needed. Never set `BaseIntermediateOutputPath` for `osafw-app`; its compile glob can include generated intermediates. | Delete only the exact ignored task output after relevant processes stop, or retain it and report the path. |
| NuGet/global caches | Normal concurrent restore against the shared read-mostly cache is acceptable. Do not clear/repair shared caches while other work may use them. Use a task-specific `NUGET_PACKAGES` path only when cache isolation is the test. | Remove only the task-specific cache. Never clean the global cache as routine closeout. |
| Test results | Give each run a unique ignored results directory under `artifacts/assistant_<task>/test-results/`. Do not introduce a shared tracked results folder. | Retain when useful and report it, or delete only that run's directory. |
| Kestrel/IIS ports and processes | Allocate a unique port/app identity per concurrent run. IIS/IIS Express and Visual Studio may share locks or configuration; do not assume process ownership from a name alone. | Record process IDs you start and stop only those exact processes. Never kill all `dotnet`, IIS, or browser processes. |
| Visual Studio state | Treat solution state, IIS Express config, debugger sessions, and file locks as user-owned. Prefer command-line checks with isolated output. | Do not close the IDE or modify its user settings unless explicitly requested. |
| SQL Server | This is the production-primary behavior/schema source. For isolated integration work, use a uniquely named disposable database only with explicit permission to create it; shared configured development databases require explicit approval before mutation. | Drop only an exact task-created database after verifying server, database name, and active connections. Never run fresh-schema/drop scripts against an existing database. |
| SQLite | Prefer a unique database file per worktree/task for disposable provider-neutral tests or optional embedded-app checks. It does not substitute for SQL Server-specific SQL, locking, types, or deployment behavior. | Close connections, then delete only the exact task-owned file and sidecars (`-wal`, `-shm`) after resolving their paths. |
| MySQL / OLE / ODBC / Access | MySQL is optional and parity is not assumed. Use a unique schema for targeted MySQL checks. Treat Access/OLE/ODBC sources as read/import-oriented unless the task proves a write contract. | Remove only task-created schemas/files with explicit authority; never modify an original import file for a read-path test. |
| Schema updates/migrations | Fresh schemas are destructive initialization inputs; updates are additive and sequential. Isolate provider/database and test the exact discovery/order path. | Preserve scripts as evidence; clean only the disposable database they were applied to. |
| `appsettings`, environment variables, user secrets | Tracked configuration is a value-free contract. Local values belong in ignored local files, environment variables, or user-secrets. User-secrets can be shared by all worktrees for one project ID, so prefer per-process environment overrides for concurrent runs. | Restore only values changed by the task; never print secrets. |
| Uploads/logs/browser state | Use worktree-local ignored upload/log paths and a task-specific browser context/profile when possible. A signed-in personal browser session is not disposable test state. | Delete only task-created uploads/logs/profile data; do not clear user browser state. |
| Queues/background services | Disable when irrelevant or give workers/queues a task-specific namespace. Prevent two instances from consuming the same real queue or running the same cron work. | Stop only task-started workers and reconcile task-created messages/jobs. |
| Containers | Use unique project/container/network/volume names and host ports. Containers do not make external databases/accounts isolated automatically. | Verify labels/names and remove only task-created resources. |
| External accounts/services | Prefer a sandbox tenant/account and unique object IDs. External writes, messages, deployment, billing, or destructive cleanup require request authority. | Delete/revert only exact task-created objects when authorized; otherwise report them for human cleanup. |
| Optional FPF cache | [First use and cache ownership](fpf.md#sync-on-first-use). Linked worktrees can share snapshots while keeping separate adoption. | [Writable Ensure](fpf.md#cache-migration-retention-and-recovery) owns recovery and pruning. Keep the cache when removing task fixtures. |

Windows with IIS is the primary real-application development/deployment path. Linux/container support is optional and must not be claimed from a successful Windows-only check. Conversely, optional-platform work must not weaken Windows/IIS behavior or DPAPI/security defaults.

## Verification entrypoints by change type

| Change surface | Minimum falsifying evidence | Add when risk warrants |
| --- | --- | --- |
| Agent/docs-only | Validate links/routes, strict UTF-8/CRLF, any required summary index entry, and representative prompt routing. Check commands/examples against real paths. | Integrating review plus the `agent-workflow` overlay for shared workflow changes; follow the capability-conditional execution in `review-routing.md`. |
| FPF guide/profile wording | Agent/docs checks above plus affected publication routes and bounded reads at the selected revision. Include ordinary direct work and a question that needs a method; check that the returned result supports its receiving use. | Review licensing/provenance when source selection or copied expression changes; inspect `PolicyChanged` and review affected policy/source compatibility under the guide's adoption procedure. Wording alone does not require cache lifecycle tests. |
| FPF source helpers/cache behavior or fixtures | Run `Test-Fpf.ps1`. Exercise legacy/current publication discovery, migration, last-good/offline behavior, adoption, zero-Git/no-write reads, checksums, bounds/continuation and paged comparisons. Test exact repository sync with newer upstream, policy drift and failed downloads, three-edition retention, expired worktree pins, object reclamation, interrupted cleanup and redirected paths using task-owned fixtures. | Copied-application/worktree recovery walkthrough for affected behavior. Unix behavior remains unverified until exercised there. |
| Learning collector or fixtures | Run `Test-LearningSignals.ps1`. It uses disposable local Git fixtures to check pinned ranges, inert notes, encoding, bounds/gaps, and continuation. | For workflow changes, walk through the affected [learning scenarios](learning-scenarios.md); these do not establish productivity gains or count as real maintenance cycles. |
| C# implementation | Focused compile/test at the nearest public controller/action/model/helper boundary. | Start with the [filtered test profile](#retained-tests-and-everyday-execution), then add affected builds or integration profiles within database authority. |
| Public/source-copy contract | Search call sites and overrides; test old and new behavior or a compatibility shim; inspect generated/template/config consumers. | Clean-output solution build, copied-app upgrade thought experiment/diff, migration note, and `docs/CHANGELOG.md`. This repository distributes source and produces no framework NuGet package, so package-compatibility checks do not apply. |
| Route/template/frontend/email | Render or exercise the affected public route and verify page-state/JSON/HTML/include selectors and important empty/error cases. | Browser/manual cross-flow check, asset build/load behavior, downstream template override search, and compatibility note. |
| Scaffold/generated output | Run the built-in CLI against an approved disposable table/database and compare generated model/controller/config/templates with canonical examples. | Repeat for an affected provider and verify regeneration does not overwrite intentional app customizations. |
| SQL/schema/provider | Compile the provider path, test fresh schema only on a new disposable database, then apply additive updates sequentially to a suitable prior schema. Verify runtime update discovery/order. | SQL Server integration for production behavior; focused SQLite via Fast; MySQL only when explicitly in scope. Verify transactions, concurrency, null/default/type/date behavior. |
| Authentication/security/privacy | Exercise positive and negative authorization at the actual row/render/serve boundary; verify POST/XSS-token, redirect, sanitization, attachment, redaction, and environment gates as triggered. | Threat-focused review, production-mode response check, IIS header/config check, and provider-backed tests. Never rely only on a happy-path unit test. |
| Project/package/config symbols | Restore/build with the exact symbol/config combination and inspect conditional references/output. | Clean-output solution build plus startup/smoke check with value-free config contract. |
| Deployment/IIS/script | Use script check/dry-run modes first and inspect resolved paths/branch/environment. | Publish to a task-owned target, validate IIS configuration/header/runtime paths, and document rollback. Deploy only when explicitly requested. |
| Documentation/example/release | Verify every edited path, command, API, config key, sample shape, and link against the current tree. | Run sample commands, perform copied-app upgrade walkthrough, and check dated changelog/migration coverage. This repository has no GitHub Actions gate; report only checks that exist. |

Changes to the instruction validator, including TOML parsing or policy, require `Test-AgentInstructionFixtures.ps1`. It tests project configuration, managed-file coverage, private-path exclusions, preserved application customizations and safe fixture isolation. Pure instruction/helper changes need no application build or database. Run actual-shell pinned reads and record platform coverage; portable code alone does not establish Unix behavior.

### Text checks and diff scope

Include task-owned new files in the applicable text and link checks. The default instruction validator deliberately excludes unrelated untracked summaries. `Normalize-TextFiles.ps1 -Check` checks encoding and line endings; it does not check trailing whitespace or extra blank lines at EOF.

On Windows, make whitespace rules explicit so local Git defaults cannot reject valid CRLF or disable these checks. Scope each command to the task's paths:

```powershell
$textWhitespace = 'blank-at-eol,blank-at-eof,space-before-tab,cr-at-eol'
git -c "core.whitespace=$textWhitespace" diff --check -- 'path/to/changed-file.md'
git -c "core.whitespace=$textWhitespace" diff --cached --check -- 'path/to/staged-file.md'
git -c "core.whitespace=$textWhitespace" diff --no-index --check -- NUL 'path/to/new-file.md'
```

The first two checks cover unstaged and staged tracked edits and require exit 0 without diagnostics. The last checks each new file without staging it. It returns 1 for a clean added file, but a missing file can also return 1 with an error. Accept only exit 0 or 1 with no diagnostics for that check. Resolve whitespace or access errors before claiming success; keep unrelated files, Git settings and the index unchanged.

## Common commands

Select relevant commands from the instruction pack’s `validation` list and the change-surface table above.

```powershell
dotnet build osafw-app/osafw-app.csproj
dotnet build osafw-asp.net-core.sln
pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~ClassName'
pwsh -NoProfile -File docs/agents/tools/Test-AgentInstructions.ps1
pwsh -NoProfile -File docs/agents/tools/Test-AgentInstructionFixtures.ps1
pwsh -NoProfile -File docs/agents/tools/Test-Fpf.ps1
pwsh -NoProfile -File docs/agents/tools/Test-LearningSignals.ps1
```

If ordinary output is locked, use an absolute task-owned output path, for example:

```powershell
$taskOut = Join-Path (Resolve-Path .).Path 'artifacts\assistant_<task>\build\'
dotnet build osafw-app/osafw-app.csproj -p:OutDir=$taskOut
```

Do not convert automation gaps into invented evidence. When a check is unavailable or disproportionate, record the prerequisite and a concise manual test that would close the risk.
