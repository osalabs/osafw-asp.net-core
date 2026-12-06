# PR review workflow pilot

## Outcome

Prepared a review-only pilot for individual PRs and batches. The target repository supplies its policy, independent technical review follows the existing router, and publishing, approving, merging and release retain separate authority. Copied apps preserve their versioned policy. The initial limits are five runtime files and 120 added plus removed runtime lines.

## Verification

- Ran `Get-PrReviewFacts.ps1` against merged PRs #403, #377 and #308. Checked exact runtime, test and documentation counts for #403, a protected path for #377, and both limits plus SQL and new C# signals for #308.
- Checked a divergent head against its Git merge base, an empty diff, and rejection of a non-commit-ID argument. Confirmed the protected-path case under Windows PowerShell 5.1.
- Checked a binary change in `f0fa01f4` and both paths of a rename in `783000a2`. Binary line counts were null and the removed path retained its deletion signal.
- A disposable policy copy on the #403 diff confirmed an app-owned protected path, equality and one-line-over behavior at the configured limit, and rejection of an absolute path. The tool also rejected a tree object in place of a commit.
- Independent technical review used the agent-workflow overlay. The instruction-pack validator, ten-file text format check and `git diff --check` passed.
- The pilot reviewed an initial four PRs and then three localized fixes. The host audit for #343 recorded a review bypass. The owner separately authorized that exception for six named PRs. The runbook now covers this boundary and shared index conflicts.
- Feedback on #341 exposed a missed ownership check. Technical review now asks whether an existing helper owns new caller logic and requires tracing affected callers before changing that helper's behavior.
- Later in the pilot the owner authorized the required-review bypass for PRs approved for merge in this chat and authorized publication of workflow feedback on the pilot branch. The reusable runbook describes the scope of such grants. Each repository and session needs its own authority.
- Review of the #336 radio-group wrapper prompted a focused check for layout claims. The verification guide now calls for comparing geometry in the styled stock layout when alignment matters.
- Review of #393 and #369 exposed a missed browser cache update. Implementation and review instructions now require a fresh site version for each merged change to browser-loaded framework JS or CSS.
- Pilot feedback on a report filter clarified how to select edge cases. Existing caller behavior satisfied the intended use. A plausible failure that could corrupt stored data would justify additional coverage even if uncommon. The runbook now uses plausibility and impact to guide that decision. This applies FPF Library EXD.2:4.3 and SYSE.31:4.1, edition `b223469ecafb9735c1d9bac220671e3336618339` ([FPF reference](../fpf.md#attribution-and-verification)).
- Pilot review of a Vue quick-edit race established that a focused real-browser regression can be sufficient for a localized interaction fix. The runbook now asks response-order regressions to verify the active view and loading state after a stale response.
- Pilot review of a filtered test-runner fix confirmed that agents own routine test maintenance. The runbook asks test-runner changes to demonstrate a valid selection and a failure control. The policy now treats the existing test runner as test tooling while protecting deployment and database operations scripts. Changes to required verification still need owner review.
- At pilot closeout the owner asked future runs to pause for a pending human-review queue. The framework policy sets an initial cap of 10, with live inventory, reservations across workers, and explicit handling for deferred PRs. The merged PR total is independent of the pending count.
- Final instruction-pack validation and the staged diff check passed on the integrated branch. The facts tool classified the landed #359 runner edit as test tooling, kept its verification-policy edit protected, and retained owner review on actual deployment and RDS script diffs. Every current non-test script under scripts/ remains protected.
