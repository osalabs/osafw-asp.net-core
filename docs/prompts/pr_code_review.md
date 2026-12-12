# Pull request code review prompt

Review `<PR URL or bounded batch>` using the repository's [PR workflow](../agents/pr-review.md). Inspect the target, commits and existing review/check state. Apply the target's policy and return a disposition with supporting evidence for each PR.

Review is read-only by default. If the request also asks for local fixes, correct confirmed blocking findings within scope and verify the revised diff. Report local changes separately from the disposition of the published head. Publishing a disposition, pushing fixes, approving or merging each requires explicit authority.

For a batch, group overlapping work and report which eligible changes can land first.
