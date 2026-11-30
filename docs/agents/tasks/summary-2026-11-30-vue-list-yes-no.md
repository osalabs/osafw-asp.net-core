# Vue read-only list Yes/No opt-in

## Outcome and scope

GitHub #54's Vue list portion adds per-field `is_list_yesno: true` to explicit `type: "yesno"` form definitions. Existing list metadata enrichment carries the option to the standard `list-table-row` / `list-cell-ro` path. The default remains raw display. DemosVue opts its existing `fyesno` field into the labels.

The formatter recognizes Boolean and numeric 0/1 values, strings 0/1, and case-insensitive true/false strings, including SQL Server's `True`/`False` representation. Null/empty values remain blank; unknown values and surrounding whitespace remain unchanged. Labels use existing ParsePage translation markers. Custom cells, editable checkboxes, raw rows/API/export behavior and unrelated field types retain their existing paths. No schema, query, server, or shared database changes are needed; no breaking migration is introduced.

This packet was delegated with exclusive ownership of the list template, Vue browser test file, DemosVue opt-in, canonical documentation, and this summary/index entry. The primary owns shared-contract decisions and final independent review.

## Verification

Browser prerequisites: restored frontend assets selected with process-local `FW_BROWSER_ASSETS_ROOT`, and pinned Playwright 1.64.0 Chromium v1248 installed in ignored `artifacts/assistant_vue_list_yes_no/browsers`, selected with process-local `PLAYWRIGHT_BROWSERS_PATH`. The existing fixture runs offline against real Vue/Pinia and the repository components without application database writes.

- Passed: build/restore with zero warnings/errors for the Browser profile.
- Expected red: `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~ReadOnlyYesNoListCellsRequireOptInAndPreserveOtherValues'` failed against the original production template, which displayed raw scalars instead of Yes/No labels (`artifacts/test-runs/371e4f508fb74f03a8917e2f249636c2/Browser/results.trx`). The first corrected version passed the focused test and 85 affected browser cases.
- Expected red after extending provider-shaped inputs: the same focused command failed on capitalized Boolean strings before case-insensitive matching (`artifacts/test-runs/4efb046a1309427d9050ccab3751024a/Browser/results.trx`). The primary identified SQL Server BIT materialization as the reason these inputs belong to the accepted scalar forms.
- Final affected-class command: `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~VueInteractionBrowserTests'` passed 85/85 tests with zero skipped, failed or unavailable cases; build/restore had zero warnings/errors (`artifacts/test-runs/9fe6869ebabc4618a080d726e1788703/Browser/results.trx`).
- The retained browser test uses normal `loadIndex` metadata enrichment and `list-table-row`, checking opt-in, disabled/missing opt-in, a different field type, all supported scalar representations, null/blank/unknown/whitespace preservation, custom rendering, unchanged raw row values, editable checkbox transitions, and client errors.
- Passed: `Normalize-TextFiles.ps1 -Check` on all six changed paths, scoped `git diff --check`, a new-file `git diff --no-index --check -- NUL` for this summary, and parsing the demo configuration with `ConvertFrom-Json`. Final status contains only the five tracked task edits and this new summary.
- Database/provider integration is not required: this patch changes only client formatting; SQL Server-shaped strings are covered at the renderer boundary. No configured database was used or changed.

## Review and residual risk

The consumer-contract overlay applies to the additive template/config option. Final independent review and summary audit remain with the primary. Full application login/rendering and non-English translations were not exercised; the offline browser fixture exercises the existing ParsePage translation mechanism in English. Ignored browser/build/test output remains task-owned for inspection and reuse by the primary; no shared caches were cleaned.
