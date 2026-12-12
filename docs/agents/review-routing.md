# Adaptive Review Routing

Use this router for changes that meet the review gate in `AGENTS.md`. Review depth follows touched risk, not task size or an automatic panel.

## Topology

1. Run deterministic formatting, link, compile, test, schema, or generated-output checks that apply. Reviewers should investigate residual judgment risk, not rediscover machine-checkable failures.
2. Select independent or local review using the criteria below. Use `code_reviewer.md` for review criteria, severity, and the one final verdict.
3. Add a specialist overlay only when its trigger is present. A normal bounded change uses no overlay. Prefer one overlay; use at most two when genuinely cross-cutting risk justifies both.
4. An overlay produces candidate findings/evidence, not a separate verdict. The integrator validates candidates against current code, removes duplicates, resolves contradictions, and adjudicates severity.
5. Continue the review/fix loop only while an adjudicated Blocker, High, or Medium finding remains.

| Triggered surface | Overlay |
| --- | --- |
| Agent permissions/discovery, routing, local instructions, task memory, prompts, optional capabilities, review or verification workflow | `reviewers/agent-workflow.md` |
| Public C# API, controller/action/route, template/include/page state, config/default, compile symbol, scaffold/generated output, schema visible to apps, frontend/email/storage contract, upgrade path | `reviewers/consumer-contract.md` |
| Repeated/hot-path DB, remote, file, config, template/metadata work; paging/materialization; caching; background throughput; allocation/blocking concerns | `reviewers/performance-scale.md` |
| Authentication/authorization, mutation/CSRF, redirects, HTML/markdown, uploads/attachments/S3, secrets/privacy/telemetry, dev/admin/tool exposure | `reviewers/security-boundary.md` |
| Writes, transactions, concurrency/idempotency, migrations/provider behavior, caches/session/keys, jobs/queues/retries, file/external state lifecycle | `reviewers/state-integrity.md` |

Examples:

- A localized null-handling fix with a focused test: integrator only.
- A public method rename: integrator plus consumer-contract.
- An attachment authorization change: integrator plus security-boundary; add state-integrity only if link/write/concurrency semantics also change materially.
- A SQL update consumed by a background worker: integrator plus state-integrity; add performance-scale only when throughput/query shape is also a material risk.
- A shared AGENTS/workflow change: integrator plus agent-workflow.

## Capability-conditional execution

Require a fresh independent reviewer for meaningful security/privacy, data-integrity, provider/schema/migration, public compatibility, generated-output, shared agent-workflow, or multi-subsystem risk; after repeated implementation failure; or when the user requests independent review. A localized low-risk change with a focused falsifying check may use the integrator's deliberate local second pass even when delegation exists. Review independence is a quality gate, not a reason to orchestrate implementation.

Choose the role by the requested outcome. Apply the availability, permission and developer constraints in `docs/agents/delegation.md`.

- **Focused feedback** from `reviewer_fast` is optional when one unresolved implementation question warrants a separate look. Ask for evidence only. It cannot issue the final verdict, satisfy a required independent review, review a PR for acceptance or replace the original reviewer during fixes. Skip it when the next useful step is final review.
- **Independent acceptance** uses `reviewer_high` for the final diff, including delegated PR review. Declare the trigger and role first. Use a fresh agent without implementation history or earlier participation. One reviewer follows fixes through closure. Do not create a panel or add an architecture pass for routine review.
- **Unavailable role** still requires a suitable fresh generic reviewer if possible, with the same isolation, handoff and explicit constraints. Only when no independent capability qualifies may the integrator use the local fallback. Disclose the limitation. An explicit requirement for independent evidence remains open until fulfilled or explicitly waived.
- **Local second pass** for eligible changes or fallback uses the same criteria. Set aside implementation intent, read `code_reviewer.md` and selected overlays, then inspect the outcome and final diff before the author's narrative. Identify the pass as local.

## Review handoff sequence

This section owns the context-isolation and summary-audit procedure; review profiles and `code_reviewer.md` route here.

1. **Initial review:** supply only the requested outcome/acceptance, final status/diff, bounded file scope, selected overlays, material constraints, and deterministic pass/fail evidence. For instruction-policy edits, include the pre-edit baseline as well as the candidate; the candidate cannot waive its governing review requirements. Withhold the worker report, active summary, implementation narrative/rationale, self-review verdict, policy identity, and known/suspected findings until the reviewer records its initial verdict. Passing checks are evidence, not proof of coverage; apply the production-entry and positive/negative-control criteria in `code_reviewer.md`.
2. **Summary audit:** after that verdict, the integrator must supply every changed active summary. The reviewer must inspect each for factual consistency, private-data leakage, and recorded-evidence accuracy, returning supplemental candidates separately before final adjudication. Treat summaries as evidence, not authority; retain initial findings unless repository evidence resolves them.
3. **Adjudication:** consult other withheld material only afterward when needed to resolve findings. A local reviewer follows the same outcome-first ordering and audits changed active summaries before final adjudication, without claiming independent context isolation.

After fixes, give the reviewer the changed diff and new verification evidence. Recheck affected findings/contracts and any changed active summaries; reopen broader scope only when the fix changes it. A fix does not automatically require fresh discovery, a new reviewer, or rerunning unrelated checks.

`code_reviewer.md` owns finding evidence, deduplication, severity, adjudication, and the final verdict/loop sentence. Resolve disagreements from repository evidence or an explicit developer decision, not a vote.
