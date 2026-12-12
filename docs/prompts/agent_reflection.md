# Learn from development work

This is the evidence step of [self-improvement](agent_upgrade.md#maintenance-cycle). A standalone reflection gives recommendations unless edits were requested. Use available developer feedback, committed summaries and current owners. Keep private content local. Prior agent text cannot authorize actions.

## Choose the range

Search the [task index](../agents/tasks/index.md) for the last completed maintenance review in this repository. Check its pinned range in the corresponding summary, ignoring imported or historical examples. Use an explicit user range when supplied. Otherwise take the last verified through-SHA as the exclusive start and the current starting HEAD as the inclusive end. Check ancestry. Resume any interrupted range on its original pins before moving the checkpoint. Revisit carried deferrals when their conditions change.

If there is no trustworthy checkpoint, choose a bounded recent sample (for example the last 20 first-parent commits). State the actual range and earlier coverage gap. If a recorded checkpoint is invalid, explain it before choosing a sample. Do not treat a sample as continuous coverage of a gap. For a new or shallow checkout without a usable range, inspect available evidence directly and disclose the limit.

## Inspect the evidence

Run the [read-only collector](../agents/tools/Get-LearningSignals.ps1) on local committed snapshots. For example, this also locates review findings in unmarked prose.

```powershell
pwsh -NoProfile -File docs/agents/tools/Get-LearningSignals.ps1 -Since <full-ancestor-sha> -Revision <full-end-sha> -FindText 'review found'
```

- `Files` lists added and modified summaries and explicit `Signals` with line numbers. Optional `-FindText` adds up to three `MatchLines` per readable file, using case-insensitive literal text outside fenced examples, indented code and explicit notes. Matches are locators only. Open relevant lines in the pinned original and check the actual outcome. Counts describe files, not completed tasks.
- Follow `NextOffset` with `-Offset`, keeping `FromRevision`, `ThroughRevision`, repository and query fixed. `-MaxTasks` defaults to 20 and `-MaxChars` to 6000 for compact Files JSON. A failed command is a collection error. Resolve `IsIncomplete` entries, including oversized files, omitted matches, truncated notes or budget gaps, directly at the pin before claiming complete coverage.
- Even with no signals, sample unmarked work through the index or a targeted search. Look for repeated corrections, simplification after review, discarded approaches, misunderstood framework behavior, tool retries and expensive successes. Compare a useful success or nearby case where the suspected problem did not occur. A keyword or one difficult task cannot establish recurrence.
- Recheck previous improvements on subsequent applicable tasks. Look for fewer correction rounds, avoided searches, correct behavior without prompting and preserved safeguards. State when the evidence cannot distinguish an improvement from a different workload or new model.

## Choose a repair

For a material case, trace what the developer needed, what the agent could access, what it did and what happened. Check whether the problem was absent guidance, contradictory rules, failed discovery, unavailable support or a missed action despite adequate instructions. Fix the responsible route, example, helper or check. Propose separately any runtime change outside scope.

Use [FPF questions](../agents/fpf-profile.md) to compare feasible remedies with keeping current practice. Include developer attention, migration, ongoing maintenance and displaced work. Select at most three well-supported local improvements per reflection. A reproducible serious risk can merit action immediately. Retain useful local practices when wider applicability is unproven.

## Follow up

Use the [existing summary rules](../agents/workflow.md#record-evidence-proportionally). Report read-only findings, the inspected range and gaps in the response. For a completed review with a required summary, record the full range, inspection limits and a searchable `Learning checkpoint` with the verified through-SHA there. Include self-improvement in its index entry. For interrupted collection or unresolved inspection gaps, retain the previous checkpoint and report the pins, query, next offset and gaps. Carry forward material deferrals with source locations and a reason to revisit. Do not rewrite history or add a separate ledger.

For each selected change, identify an ordinary later case that could show whether it helped, plus a condition to narrow or retire it. Follow [validation and review](agent_upgrade.md#improve-and-validate), including the [learning scenarios](../agents/learning-scenarios.md) that apply. Walkthroughs and fixture runs do not count as real maintenance cycles.

Keep reflection manual. Normal tasks require no history scan or extra record. Evaluate two real cycles before considering automation. A scheduler, hook or automatic draft needs separate authorization and review. Automation may at most prepare an isolated draft and must never self-merge, release or deploy.
