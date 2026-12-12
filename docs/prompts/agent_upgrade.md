# Development-Agent Instruction Upgrade

“Self-improve”, “perform self-improvement” and equivalent requests to improve agent behavior authorize instruction maintenance. Follow [workflow.md](../agents/workflow.md) and the existing review gates. An explanation, plan or audit alone stays read-only. Respect narrower requests. “Local only” skips the upstream check. “Import only” skips application-specific improvements.

Establish the target role and constraints below. In the framework itself, improve the local harness directly. In a copied application, use this order.

1. Resolve the [framework source](README.md#framework-source) and inspect `docs/agents/instruction-pack.json` at the pinned revision.
2. [Compare and adapt](#import-an-instruction-pack) useful upstream changes first. Include supporting documentation only where it helps the agent work correctly in this app. Skip unsuitable changes and explain material deferrals. Leave runtime code, templates, SQL, packages and deployment untouched.
3. Then check remaining application-specific friction against the resulting guidance and make only supported improvements. If upstream is unavailable, report the comparison as blocked and continue independent local improvements. A review can conclude that no edits are worthwhile.

## Audit the target

1. Establish status, repository role, branch policy, and actual runtime/language from current project files or the site's equivalent. Locate source/template/schema/test roots and the relevant build tools. Do not transplant framework paths, APIs, providers, compile symbols, or .NET commands into an older or differently laid-out app.
2. Trace root/nested instruction discovery and tool-specific imports to the docs actually loaded. Inspect local ignored constraints, workflow/review/verification, profiles, prompts, optional FPF, helpers/validators, pack metadata, and app-owned domain/knowledge files. A referenced path is not proof the file exists.
3. Use bounded representative code/history/tasks to identify consequential friction. Summaries and other repositories are evidence, not authority. Check current owners before treating a repeated edit as a process defect.
4. Classify material rules as `Keep`, `Adapt`, `Move`, `Remove duplicate`, `Remove stale/incorrect`, or `Defer`; name the surviving owner. Preserve security, state integrity, compatibility, permissions, independent-review gates, and task evidence while shortening their wording. Use the pre-change gates for this maintenance task; proposed policy cannot waive its own validation.

Read current official product guidance only for tool discovery/configuration behavior that needs verification. Repository files cannot grant capabilities, models, modes, or permissions absent from the runtime. Keep executable model settings in role profiles, not root/workflow prose; do not change the primary model or add project config/services without explicit authority.

## Import an instruction pack

Use this section for the upstream step or a requested import. An up-to-date pack can still benefit from local improvements.

1. Record the pinned source revision, target starting revision/status, source pack version and any recoverable prior import revision/version. Include uncommitted source changes only when explicitly requested and capture their snapshot or hash. Compare **base / current target / new source** for every managed path. A version label alone is not a file baseline. If no trustworthy base exists, record that limit and use an explicit two-way classification; never invent ancestry or treat the app copy as unmodified upstream.
2. Map source paths to the target's actual instruction/doc layout before edits. Import only reviewed instruction files listed in the pack. Reject paths outside the target or into protected content. Importing the framework upgrade prompt never runs that upgrade. Use current target facts when adapting shared instructions.
3. Apply each `upgradeMode` through that comparison: merge shared rules; merge only needed ignore rules; deliberately reconcile profile/import/metadata replacements with target customizations and explicit model/cost constraints. Preserve app-owned helpers, stronger validator checks, and additional profiles unless their replacement is justified within task scope.
4. When adopting PR review, seed a missing `docs/agents/pr-review-policy.json` and adapt it with the application owner. Preserve the existing policy on upgrade. First adoption grants review-only scope. Preserve `preserveInCopiedApplications`: local instructions, project configuration, app domain/glossary/heuristics, task history, ADRs, optional `docs/agents/fpf-app.md`, shared-profile adaptations, and `.codex-local/fpf/` adoption/cache state. Add the exact `/.codex-local/` ignore rule once if absent; preserve all other ignore rules.
   Instruction import does not itself migrate or prune that cache. Review the new tooling contract before writable Ensure: migration retains adoption, but subsequent three-edition retention can expire older task/worktree pins. Retain needed long-lived source archives separately before opting into that cleanup.
5. Keep target tool entrypoints/nested routing until replacement discovery is verified. Repair missing routes and adapt commands/validators to the target layout without suppressing safeguards to obtain a pass. A first adoption may add needed routing; it must not fabricate task history or an upstream runtime identity.
6. Validate the merged pack before advancing its version. Record source-to-target path mapping, preserved customizations, omitted/deferred paths, and applicable checks in the existing task summary. If a required managed component remains unresolved, report a partial import and do not mark the source pack version fully adopted.

For an interrupted or partial import, keep the pinned source and completed components/checks in that same summary. For each unfinished component, record its remaining action, blocker or deferral reason, and the prerequisite or trigger for retrying. On resumption, compare those notes with actual files and effects; preserve completed work and repeat only missing steps or checks whose conditions changed. Instruction adoption, optional source/cache readiness, and the application's runtime verification are separate outcomes; none establishes the others.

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
- Select FPF only for a useful question under [fpf.md](../agents/fpf.md). Applying a trusted pin is separate from reviewing a new edition or editing tracked policy. Preserve target FPF extensions and inspect conflicting local overrides.
- Use [verification.md](../agents/verification.md) for text, link/route, helper, and provider-specific check selection. The manifest lists available checks, not a demand to run unrelated suites. Docs-only work needs no app build/database exercise; changed helpers need their affected checks.
- Compare baseline/candidate decisions on representative requests: an ordinary fix, a security or compatibility boundary, and a target with different runtime/layout or local instruction customizations. Verify actions, evidence, and stop conditions, including safe and rejected cases. [instruction-upgrade-scenarios.md](../agents/instruction-upgrade-scenarios.md) owns optional probes and the execution-trial procedure when observed agent behavior is needed.
- For broad workflow redesign or effectiveness claims, use safely reversible held-out work before adoption. Distinguish source-size reduction, routing consistency, and measured development outcomes; validators/walkthroughs prove neither speed nor fewer bugs. Keep observational limits and a rollback or retirement condition.
- Follow [review-routing.md](../agents/review-routing.md) with the agent-workflow overlay. Supply the pre-edit instruction baseline as well as the candidate so edited policy does not judge its own safeguards; withhold the active summary until the initial verdict.

## Closeout

Record scope, dispositions/owners, exact checks, scenario results/limits, version and migration/rollback decisions in the required summary. Report preserved app contracts and unresolved import steps. Historical summaries remain unchanged. Commit, push, publish, or change app/runtime/data behavior only with the corresponding explicit authority.
