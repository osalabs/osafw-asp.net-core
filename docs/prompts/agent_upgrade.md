# Agent self-improvement and instruction upgrades

“Self-improve”, “perform self-improvement” and equivalent requests authorize this maintenance cycle. Follow [workflow.md](../agents/workflow.md) and the **pre-change** review gates. Preserve application customizations, security, permissions and compatibility. Leave runtime code, templates, SQL, packages and deployment untouched.

| Request | Scope |
| --- | --- |
| Self-improve | Run the incremental cycle below. Implement worthwhile harness and developer documentation improvements. |
| Perform deep self-improvement | Run the same cycle across the whole active instruction hierarchy, profiles, helpers and framework documentation. Inspect relevant history more deeply. |
| Review self-improvement opportunities, plan or audit | Recommend only. No edits, setup, cache writes or adoption. |
| Self-improve locally only | Use local evidence and eligible local FPF material. Skip upstream access, installation and adoption. |
| Update agent instructions from framework, or import only | In a copied app do the upstream comparison, import and validation only. Preserve the app's FPF decisions. |
| Upgrade to latest framework | Use [framework upgrade](fw_upgrade.md) for runtime changes. |

Honor narrower constraints across all steps. Local-only skips the framework comparison as well as FPF discovery. An import alone needs no history review. Ordinary development never triggers this cycle.

## Maintenance cycle

1. Establish the repository role, starting HEAD, status, branch policy, local rules, actual runtime and previous [maintenance checkpoint](agent_reflection.md#choose-the-range). Recover open work and protect unrelated edits.
2. In a copied application, resolve the [framework source](README.md#framework-source) and [compare the pinned instruction pack](#import-an-instruction-pack) first. Adapt useful changes and supporting agent docs. Skip this step in the framework itself. If unavailable, report a blocked comparison and continue independent local work.
3. Follow [FPF maintenance](../agents/fpf.md#self-improvement) to check and review the latest edition where enabled. Apply the selected edition where it helps decide what to change and how to test it. Keep unsettled premises visible.
4. [Review experience](agent_reflection.md#inspect-the-evidence) since the checkpoint, including earlier fixes and current developer feedback. Audit the resulting guidance and relevant developer docs against real tasks. Diagnose the earliest supported cause before adding another rule.
5. Implement the smallest useful set. [Validate and review](#improve-and-validate) the cumulative change and record the [result and next checkpoint](agent_reflection.md#follow-up). No edits are necessary when the current approach suffices.

## Audit the target

- Trace the routes from root and nested instructions through the files an agent actually uses. Start with changed owners, their consumers and reported friction. Expand when a conflict or missing dependency crosses that boundary. For a deep audit, cover workflow, verification, review, delegation, tools, prompts, profiles, pack metadata, app-owned knowledge and the active documentation map.
- Resolve contradictions against governing decisions and current code. Remove duplicates and obsolete steps, repair missing links and keep one owner for each contract. Check recurring searches against framework examples, project paths, APIs, templates, providers and build commands. Prefer a short verified example at the topic owner when it would save repeated investigation.
- Revisit [model choices](../agents/model-selection.md) on a deep pass or when availability, cost or observed failures warrant it. Verify uncertain product behavior against current official guidance. Preserve explicit developer constraints. Do not pin the primary model or add project configuration or services without explicit authority.

## Import an instruction pack

Read `docs/agents/instruction-pack.json` at the pinned source revision. Map it to the target's actual language, layout, providers and toolchain.

1. Record the pinned source revision, target starting revision/status, source pack version and any recoverable prior import revision/version. Include uncommitted source changes only when explicitly requested and capture their snapshot or hash. Compare **base / current target / new source** for every managed path. Reuse a prior comparison when all three inputs and the applicable rules are unchanged. A version label alone is not a file baseline. If no trustworthy base exists, record that limit and use an explicit two-way classification; never invent ancestry or treat the app copy as unmodified upstream.
2. Import only reviewed instruction files listed in the pack. Reject paths outside the target or into protected content. Importing the framework upgrade prompt never runs that upgrade. Use current target facts when adapting shared instructions.
3. Apply each `upgradeMode` through that comparison: merge shared rules; merge only needed ignore rules; deliberately reconcile profile/import/metadata replacements with target customizations and explicit model/cost constraints. Preserve app-owned helpers, stronger validator checks, and additional profiles unless their replacement is justified within task scope.
4. When adopting PR review, seed a missing `docs/agents/pr-review-policy.json` and adapt it with the application owner. Preserve the existing policy on upgrade. First adoption grants review-only scope. Preserve `preserveInCopiedApplications`: local instructions, project configuration, app domain/glossary/heuristics, task history, ADRs, optional `docs/agents/fpf-app.md`, shared-profile adaptations, and `.codex-local/fpf/` adoption/cache state. Add the exact `/.codex-local/` ignore rule once if absent; preserve all other ignore rules.
   Instruction import does not itself migrate or prune that cache. Review the new tooling contract before writable Ensure: migration retains adoption, but subsequent three-edition retention can expire older task/worktree pins. Retain needed long-lived source archives separately before opting into that cleanup.
5. Keep target tool entrypoints/nested routing until replacement discovery is verified. Repair missing routes and adapt commands/validators to the target layout without suppressing safeguards to obtain a pass. A first adoption may add needed routing; it must not fabricate task history or an upstream runtime identity.
6. Validate the merged pack before advancing its version. Record source-to-target path mapping, preserved customizations, omitted/deferred paths, and applicable checks in the existing task summary. If a required managed component remains unresolved, report a partial import and do not mark the source pack version fully adopted.

For an interrupted or partial import, keep the pinned source and completed components/checks in that same summary. For each unfinished component, record its remaining action, blocker or deferral reason, and the prerequisite or trigger for retrying. On resumption, compare those notes with actual files and effects; preserve completed work and repeat only missing steps or checks whose conditions changed. Instruction adoption, optional source/cache readiness, and the application's runtime verification are separate outcomes; none establishes the others.

## Upgrading to 1.16.0

Merge the cycle and reflection routes together with the collector and its fixtures. Existing collector calls retain their default output. Confirm the app's FPF preferences before enabling edition updates. A missing checkpoint needs only a [bounded sample](agent_reflection.md#choose-the-range). No historical edits, startup scans or scheduled jobs are needed.

## Development tooling for 1.15.0 (2026-12-12)

Confirm [PowerShell 7.6+](../agents/verification.md#development-prerequisites) when first using the new development tools. Update local and automation callers to `pwsh`. Keep existing server scripts and their dependencies compatible with Windows PowerShell 5.1. Do not apply the development tools' version requirement to shared deployment code. Where the target cannot run the new tools, retain its working set and report a partial upgrade until validation can run.

## Profile migration for 1.15.0

Retarget existing consumers, including scripts and saved prompts, before retiring unmodified profiles. Preserve custom roles and constraints. Check what a fresh session actually advertises. For rollback restore the matched set of routes, profiles, validator and manifest together.

| Previous role | Current role |
| --- | --- |
| `discovery_fast`, `discovery_astra_low` | `discovery_fast` |
| `implementation_fast`, `implementation_astra_medium` | `implementation_fast` for small deterministic edits, otherwise `implementation_standard` |
| `implementation_sol_high` | `implementation_standard` |
| `implementation_astra_xhigh`, `implementation_astra_max`, `implementation_max` | `implementation_high` |
| `architect_astra_xhigh`, `architect_astra_max`, `architect_max` | `architect_high` |
| `reviewer_high`, `reviewer_max`, `reviewer_astra_high`, `reviewer_astra_xhigh`, `reviewer_astra_max` | `reviewer_high` for acceptance. The new `reviewer_fast` offers optional feedback only. |

Preserve the target's optional `docs/agents/fpf-adoption.json` or its absence. Importing instructions does not authorize source adoption. Review [sync on first use](../agents/fpf.md#sync-on-first-use) against the target policy before enabling it.

## Improve and validate

- Keep `AGENTS.md` for always-needed constraints and routing. Detailed procedures belong in one task-routed owner; use [delegation.md](../agents/delegation.md) only when delegation/profile selection is needed. Retain adequate guidance; do not rewrite every file to make an audit look complete.
- Write procedural steps as direct commands. Use consistent terms and separate independent actions. Keep prerequisites, permissions and exceptions with the step they govern. Distinguish requirements from defaults and examples. Preserve reasons that help a reader decide what to do or when to stop.
- Use [verification.md](../agents/verification.md) for text, link/route, helper, and provider-specific check selection. The manifest lists available checks, not a demand to run unrelated suites. Docs-only work needs no app build/database exercise; changed helpers need their affected checks.
- Compare baseline/candidate decisions on representative requests: an ordinary fix, a security or compatibility boundary, and a target with different runtime/layout or local instruction customizations. Verify actions, evidence, and stop conditions, including safe and rejected cases. [instruction-upgrade-scenarios.md](../agents/instruction-upgrade-scenarios.md) owns optional probes and the execution-trial procedure when observed agent behavior is needed.
- For broad workflow redesign or effectiveness claims, test on additional representative work held back from design. Use a disposable copy when testing edits. Distinguish source-size reduction, routing consistency, and measured development outcomes; validators/walkthroughs prove neither speed nor fewer bugs. Keep observational limits and a rollback or retirement condition.
- Follow [review-routing.md](../agents/review-routing.md) with the agent-workflow overlay. Supply the pre-edit instruction baseline as well as the candidate so edited policy does not judge its own safeguards; withhold the active summary until the initial verdict.

## Closeout

Use one task summary when required. Include scope, decisions, preserved app contracts, exact checks, scenario limits, unresolved imports and migration or rollback steps. Keep historical records intact. Leave changes local and uncommitted unless explicitly authorized.
