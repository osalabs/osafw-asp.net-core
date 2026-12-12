# Documentation Map

## Start by task

Use the nearest owner directly. These shortcuts connect common questions that cross files.

| I need to… | Start here |
| --- | --- |
| Find where a request is handled | [Request lifecycle](architecture.md#follow-a-request-through-the-framework) → [REST mappings](../README.md#rest-mappings) |
| Add an editable field or debug a rejected save | [Controller saves](crud.md#controller-saves) → [form issues](dynamic.md#form-issues) or [date conversion](datetime.md#converting-user-input-for-saving) |
| Change a lookup, filter or title | [Select controls](dynamic.md#type-select), [list filters](dynamic.md#list-column-filters), [CRUD headers](layout.md#crud-page-header) |
| Change client assets or the schema | [Browser asset versions](templates.md#browser-asset-versions) or [providers and updates](db.md#provider-status-fresh-schemas-and-updates) |
| Verify a fix | [Test profiles and filters](agents/verification.md#retained-tests-and-everyday-execution) → [checks by change](agents/verification.md#verification-entrypoints-by-change-type) |
| Improve the agent or upgrade a copied app | [“Self-improve”](prompts/agent_upgrade.md) reviews FPF, experience and guidance. Copied apps check upstream instructions first. [“Upgrade to latest framework”](prompts/fw_upgrade.md) updates runtime code. |
| Prepare a new app or review recurring friction | Only on request, use [application preparation](agents/new-application.md) or [manual reflection](prompts/agent_reflection.md). A first prompt alone triggers neither. |

## Framework Docs

- [architecture.md](architecture.md): framework intent and business-UI rationale, request lifecycle, responsibility boundaries and application extension choices.

- [authentication.md](authentication.md): login POST/token, persistent-cookie policy, and Windows identity migration.

- [templates.md](templates.md): ParsePage syntax, template composition, shared fragments, parser rules, and frontend component conventions.
- [dynamic.md](dynamic.md): `config.json` reference for Dynamic and Vue controllers.
- [crud.md](crud.md): `FwModel` CRUD workflows using framework collections or typed DTOs.
- [db.md](db.md): `DB` helpers, SQL patterns, provider status/setup, schemas, additive updates, and provider-specific verification.
- [settings.md](settings.md): database-backed Site Settings schema, runtime API, admin behavior, and seeding.
- [naming.md](naming.md): framework naming, result-shape, side-effect, and empty/null conventions.
- [design_system.html](design_system.html): Bootstrap-based UI conventions, themes, tokens, and components.
- [layout.md](layout.md): list/view/edit rationale, shared layout structure, CRUD headers, and theming extension points.
- [dashboard.md](dashboard.md): dashboard pane types and extension patterns.
- [assistant.md](assistant.md): optional read-only RAG assistant, configuration, indexing, retrieval, and vector backends.
- [deploy.md](deploy.md): Windows/IIS deployment prerequisites, scripts, verification, and recovery.
- [reports.md](reports.md): hardcoded and Site Admin-managed reports.
- [cron.md](cron.md): Scheduled Tasks, recurring report emails, execution results, and recovery.
- [handover.md](handover.md): preparing the integrated client handover guide and verifying the delivered PDF.
- [datetime.md](datetime.md): per-user date/time formats, timezone conversion, and save normalization.
- [feature_modules.md](feature_modules.md): module scaffolding through Developer Tools or manual setup.
- [CHANGELOG.md](CHANGELOG.md): dated breaking upgrade changes for downstream apps.

## Agent Docs

- [agents/new-application.md](agents/new-application.md): explicitly requested new-application preparation, compact intake, local bootstrap, and scoped cleanup.
- [agents/migrations/settings.md](agents/migrations/settings.md): one-time copied-app configuration and credential migration before the Settings runtime upgrade.
- [agents/workflow.md](agents/workflow.md): request validation, direct execution, delegation eligibility, permissions, summaries, and safe self-improvement.
- [agents/delegation.md](agents/delegation.md): role/profile selection, packets, file ownership, and fallback; load only for selected delegation or reviewer profile selection.
- [agents/instruction-upgrade-scenarios.md](agents/instruction-upgrade-scenarios.md): optional import/routing probes and bounded agent execution trials for varied runtimes, layouts, and local customizations.
- [agents/verification.md](agents/verification.md): proportional verification entrypoints and worktree/resource-isolation matrix.
- [agents/pr-review.md](agents/pr-review.md) covers single and batch PR review, repository policy, evidence and merge authority.
- [agents/review-routing.md](agents/review-routing.md): reviewer selection, specialist triggers, review handoff and summary audit, and local fallback.
- [agents/code_reviewer.md](agents/code_reviewer.md): review criteria, severity, one final verdict, and loop stop rule.
- [agents/reviewers/](agents/reviewers/): focused overlays loaded only for agent workflow, consumer compatibility, performance, security, or state-integrity risk.
- [agents/mcp.md](agents/mcp.md): capability-conditional optional tooling, fallback, safety, and official product references.
- [agents/fpf.md](agents/fpf.md): development-time FPF Library access, [sync on first use](agents/fpf.md#sync-on-first-use), review and licensing.
- [agents/fpf-profile.md](agents/fpf-profile.md): ordinary and larger development questions, including result sufficiency, wording, naming, checks, computation, and source access, routed to FPF Core and relevant DPFs.
- [agents/learning-scenarios.md](agents/learning-scenarios.md): manual probes for [learning from committed work](prompts/agent_reflection.md).
- [agents/model-selection.md](agents/model-selection.md): optional dated effort choices, benchmark limits and lightweight profile calibration.
- [agents/tasks/index.md](agents/tasks/index.md): compact task-history routing index; use targeted search when the index is insufficient.
- [agents/tools/](agents/tools/): scoped repository search, optional FPF source/cache access, bounded learning-signal collection, strict UTF-8/CRLF validation, and isolated instruction-inventory fixtures.
- [agents/instruction-pack.json](agents/instruction-pack.json): version and managed paths for copied applications. See the [1.16.0 upgrade notes](prompts/agent_upgrade.md#upgrading-to-1160) and [tooling prerequisites](prompts/agent_upgrade.md#development-tooling-for-1150-2026-12-12).
- [agents/domain.md](agents/domain.md): verified stable framework/domain facts.
- [agents/glossary.md](agents/glossary.md): stable project terms.
- [agents/heuristics.md](agents/heuristics.md): unique reusable working heuristics not already owned by a canonical framework doc or `AGENTS.md`.
- [prompts/README.md](prompts/README.md): recurring workflows and [framework source selection](prompts/README.md#framework-source).
