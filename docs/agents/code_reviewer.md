# Integrating Code Review Procedure

Use this as the broad final review for runtime source, schema, templates, scripts, tests, runtime-affecting configuration, or risky shared developer/agent workflow changes. `docs/agents/review-routing.md` owns reviewer selection, local review eligibility, specialist selection, and the review handoff sequence.

Review the requested outcome and final changed work as a skeptical senior engineer using the execution mode selected by the router. Do not edit unless the caller explicitly asks for fixes. Produce the repository's one adjudicated verdict.

## Inputs

- Read `AGENTS.md`, `review-routing.md`, and only the selected specialist overlay(s). Read ignored local instructions when present but never expose or commit them.
- Follow the router's review handoff sequence, including context isolation and the supplemental summary audit, before final adjudication.
- Inspect `git status --short`, diff/stat, and untracked files in task scope. Preserve and distinguish unrelated work.
- Read only nearby implementation, tests, schema, templates, and canonical topic docs needed to understand the changed contract. Reuse deterministic results that cover the actual revision and conditions. Run the missing or disputed check when authorized, and distinguish it from review judgment.
- If specialists supplied candidate findings, validate each against current code, deduplicate the underlying defect, and resolve contradictory advice from evidence or an explicit developer decision.

## Review priorities

Check in this order, focusing depth where failure matters:

1. **Requirements/correctness:** Does real control flow and data shape implement the desired outcome, including important error, empty, retry, concurrency, positive-classification, and ordinary negative-control cases?
2. **Consumer contracts:** Are public APIs, routes/actions, templates/page-state/JSON, generated output, config/defaults, schema/provider, storage/frontend/email, and copied-app expectations preserved or deliberately migrated?
   For browser-loaded JS or CSS changes, trace the asset URL and verify its cache key changes relative to the current merge target. See [browser asset versions](../templates.md#browser-asset-versions).
3. **Data/state integrity:** Are writes, predicates, transactions, defaults/nulls, related records, date/time, fresh schemas, additive updates, jobs/retries, and cleanup safe for each claimed provider?
4. **Security/privacy:** Apply `AGENTS.md` and any security overlay at the actual read/write/render/serve/tool boundary.
5. **Performance/resources:** Apply the performance overlay only to plausible repeated/hot paths; avoid speculative rewrites.
6. **Project fit/simplicity:** Does the change follow nearby osafw controller/model/template/config patterns and canonical docs with the fewest justified moving parts? Check constant names, boolean prefixes, and readable logical blocks against `docs/naming.md`. Flag wrappers, test-only seams, duplicate branches, new defaults/casts, or restating comments only when they create real cost/risk.
7. **Tests/evidence:** Apply the retained-test guidance in `verification.md`; require a concrete regression risk before requesting another test and identify retained coverage before deleting a duplicate. Can recorded checks falsify behavior at the nearest practical public boundary? Do fixtures exercise established production entry paths and baseline consumers rather than only new wrappers, injected configuration, or helpers that bypass them? For classifiers, default-deny behavior, security boundaries, and compatibility changes, are attacker/ordinary negative controls paired with intended-safe/trusted and preserved-compatibility positive controls? Are important compile/provider/manual variants or clean-state checks missing?
8. **Docs/upgrade/release:** Are canonical docs, examples, provider paths, and migration guidance aligned? Apply the scope stated at the top of `docs/CHANGELOG.md`: record a concrete existing-app upgrade action for an actual breaking change; do not label every security fix or revision within an unreleased PR as breaking.

For documentation or other non-code artifacts within the selected review scope, verify material claims against their sources, reconcile contradictions, check required content, and assess whether the intended reader can use the result for its stated purpose. Distinguish observed behavior, requirements, and unverified assumptions. Apply the existing routing and severity gates; these criteria do not make every text edit require independent review or unrelated build/tests.

Consult the canonical specialist document rather than copying its rules: `docs/naming.md`, `crud.md`, `db.md`, `templates.md`, `dynamic.md`, `datetime.md`, `deploy.md`, and `assistant.md` as relevant.

## Simplicity of the complete change

Within the existing review, assess the task's cumulative change from its original baseline through task commits and uncommitted work. Disclose an unavailable baseline rather than claiming complete coverage. Repair reviews remain focused; when ownership or design changes, trace the affected flow through its owners and callers again for machinery the new design no longer needs.

- Check state scope and lifetime before accepting coordination across layers. An extra owner, callback chain, flag, fallback or retry path needs a current purpose that a simpler complete flow cannot serve. Prior existence alone is insufficient.
- When a caller adds parsing, formatting, validation or conversion around an existing helper, read the helper and decide which part of the behavior it already owns. Before changing a shared helper, find its direct callers and trace affected wrappers to their consumers. Verify the old inputs, defaults and fallbacks those callers rely on alongside the new case. Keep field configuration and request-specific decisions with their caller. Identify any intentional behavior change or unverified copied-app use in the review.
- Domain behavior, meaningful branching, authorization/transaction responsibility, production reuse or variation, and framework extension points can justify a boundary. Table ownership alone does not make a generic persistence model the owner of a caller's business policy. Avoid pass-through layers or production seams whose only consumer is a test; preserve cohesive methods even with one caller.
- Look for duplicated rules, unnecessary normal-path diagnostics, repeated reads/conversions and unchanged writes. Trace representation changes through persistence, response, template/client state and input before removing adapters. Keep required authorization, atomicity, idempotency, recovery, provider behavior and copied-app compatibility; removing their guarantee is a contract change, not a simplification.
- Read changed methods and fixtures in their final files. Preserve visible logical phases and ordinary formatting; fewer lines or files does not by itself mean fewer concepts or a clearer flow.

For a useful simplification, identify its location, concrete burden removed, smallest correction, preserved invariant and proportional check. Use the existing severity rules: optional cleanup stays Low; a blocking complexity finding needs demonstrated correctness or maintenance harm. An explicit simplification request is acceptance scope, not permission for unrelated cleanup. Mention material simplifications or justified remaining complexity in the existing review evidence when useful; require no extra reviewer, round or report merely for this pass.

## Adjudication

- Report one root defect once at the highest-impact location; summarize dependent effects.
- Require a tight location/control flow, evidence-based problem, impact, and smallest behavior-preserving fix direction. A checklist question, unsupported suspicion, or pure style preference is not a finding.
- Do not inflate severity to force optional cleanup. Keep product/business judgment questions separate rather than inventing policy.
- Do not repeat fixed findings unless the fix is incomplete.
- Record whether review was independent or local. The verdict format is the same for both.

## Report format

Start with one verdict:

- `Changes required.` when at least one Blocker, High, or Medium finding remains.
- `No blocking findings.` when only Low observations remain or there are no issues.

Then use these sections as applicable:

```md
## Blocking Findings

### Medium - Provider update path is incomplete
- Location: `path/to/file:line`
- Problem: ...
- Impact: ...
- Fix direction: ...

## Non-Blocking Observations

### Low - Naming can be clearer
- Location: `path/to/file:line`
- Observation: ...
- Optional improvement: ...

## Verification Reviewed

- Diff/files reviewed: ...
- Deterministic checks/tests reviewed or run: ...
- Specialist overlays consulted: ...
- Review execution: independent or local fallback
- Residual risk: ...
```

Every finding identifies severity, a tight location, evidence, impact, and smallest useful fix direction. Include `Verification Reviewed` even with no findings.

## Severity and loop rules

- `Blocker`: likely security/privacy exposure, data corruption, deploy breakage, irreversible schema/update risk, or a core flow cannot work.
- `High`: likely production bug in an important flow, broken public/admin/template/data contract, missed authorization, or missing required migration.
- `Medium`: edge-case correctness bug, meaningful verification gap, documentation/compatibility drift, or avoidable maintenance risk that should be fixed before closeout.
- `Low`: optional cleanup, naming, or clarity improvement with no material correctness, security, compatibility, or maintenance risk.

Blocker, High, and Medium findings require another review/fix loop. Low observations do not. Finish with exactly `Review loop should continue.` when blocking findings remain, otherwise `Review loop can stop.`
