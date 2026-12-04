# Pull request code review prompt

Review `<PR URL or bounded batch>` using the repository's [PR workflow](../agents/pr-review.md). Inspect the target, commits and existing review/check state. Apply the target's policy and return a disposition with supporting evidence for each PR.

Invoking this prompt includes scoped local fixes for confirmed blocking findings and verification of the revised diff. A review-only request keeps the work read-only. Publishing a disposition, pushing fixes, submitting an approval or merging requires explicit authority for that action. Report local-only fixes separately from the disposition of the published head.

For a batch, group overlapping work and report which eligible changes can land first.
