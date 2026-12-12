# Framework Upgrade Prompt

In a copied application, “upgrade to latest framework” or an equivalent request means prepare, apply and verify a local framework upgrade. A plan, assessment or preview alone stays read-only. In the framework repository itself, clarify the intended target before attempting an application upgrade.

## Source and workspace

1. Follow the application's `AGENTS.md`, local instructions, branch policy and review gates. Inspect status and protect unrelated and untracked work. Use the current checkout and leave changes uncommitted. If policy requires a separate branch or worktree, continue analysis and wait for any missing authorization before creating it or editing files.
2. Resolve the [framework source](README.md#framework-source) and pin the full commit. A developer-supplied checkout or revision can override the default. Inspect any supplied checkout read-only and distinguish committed source from local edits.
3. Discover the app's provider, customization markers and log location from project files and value-free configuration. The upgrade request grants no authority to commit, push, open a PR, deploy or write to configured databases or external services.

## Merge work

1. Identify the previous framework revision using runtime upgrade history and file comparisons. An instruction-pack import does not establish runtime ancestry. Without a trustworthy base, compare the app and pinned source directly, document uncertainty and leave ambiguous replacements for a decision.
2. Review upstream `docs/CHANGELOG.md` for the affected range before merging. Inventory public API, route/template/include, schema/update, config/compile-symbol/package, storage, security/default, generated output, and frontend changes requiring app adaptation.
3. Inventory target-app divergence, including business code, templates, schema/update history, config shape, deployment scripts, tests, docs, and retained framework customizations/markers.
4. Use the old-to-new framework diff to guide the merge, then compare the pinned source to the app for missed changes. Trace additions, renames and removals through app consumers. Distinguish intentional app deletions from missing files.
5. Replace a file directly only when it still matches the verified base and has no relevant application changes. Hand-merge diverged files, including unmarked edits in framework core. Keep useful app markers. Preserve intentional behavior and test it alongside the upstream change. Escalate irreconcilable security or compatibility conflicts before changing the affected behavior.
6. Add required new framework files, templates, scripts, project/package references, configuration keys/default contracts, and generated/scaffolding changes. Adapt affected application docs. Preserve agent policy and private settings. Only perform a [harness upgrade](agent_upgrade.md) when also requested.

## Database upgrades

- Determine the provider actually used by the application. SQL Server is the production-primary/common real-application path. SQLite and MySQL are optional and should be upgraded only when the target app uses them; do not infer MySQL schema parity.
- Reconcile additive updates against the verified baseline and app migration history. Resolve uncertain ordering or collisions before applying anything. Update fresh schemas for future new databases as needed. Fresh schema scripts are destructive and must never be run against an existing database.
- Preserve the framework's provider-specific discovery/override rules from `docs/db.md`. Existing databases apply new update scripts sequentially through the application's normal `FwUpdates` path; do not replay already-recorded successful updates or manually substitute another provider's SQL.
- When database execution is explicitly approved, verify the exact target privately. Record the provider, preconditions, ordered scripts, results and rollback limits without publishing private identifiers. Prefer a disposable clone/database for upgrade rehearsal.

## Verification

- Build with the target application's actual symbols/packages and run focused tests for merged flows. Expand to its solution/full suite only when risk or failures justify it.
- Check public routes/actions, important templates/page-state, startup/config, authentication/security defaults, schema update discovery, generated modules, and preserved app-specific behavior affected by the upgrade.
- Before smoke testing, isolate the database and check for automatic updates and other startup writes. When safe, use a task-owned port/process and inspect the application log for new errors or warnings. Do not stop user-owned IIS/Visual Studio processes.
- Route review through the target repo's adaptive review guidance, emphasizing lost customization, consumer compatibility, schema/provider order, security/default changes, project/package drift, and text hygiene. Fix adjudicated Blocker, High, and Medium findings.

## Closeout

Record the old baseline and confidence, full target SHA, unresolved merges, relevant changelog items handled, important retained/reimplemented customizations, database scripts brought forward or applied, verification results, material smoke/provider checks not completed, residual risks, and any human deployment/migration steps. Distinguish a partial upgrade from a verified runtime baseline for the next upgrade.
