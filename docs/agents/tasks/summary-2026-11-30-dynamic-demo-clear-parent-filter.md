# Clear the Dynamic demo parent category filter

## Outcome

- Restored all eligible parent choices when clearing the Parent DemoDicts Filter in the classic Dynamic demo.
- The demo controller removes the display-only empty string before standard form preparation. Explicit category values, including `0`, retain the existing lookup predicate. The top-level restriction, saved parent handling, and generic `filter_by` behavior continue through the same lookup.

## Verification

- Posted ordinary form refresh fields to the stock Dynamic Demo `ShowFormAction` with a disposable SQLite database and the checked-in configuration. Before the fix only the cleared-filter case failed. The nonblank and explicit-zero cases both passed.
- `pwsh -NoProfile -File scripts/test.ps1 -Filter 'FullyQualifiedName~AdminDemosDynamicControllerTests|FullyQualifiedName~FwModelLookupTests|FullyQualifiedName~FwDynamicControllerTests'` passed all 19 SQLite-enabled Fast tests. The demo regression checks that the selected parent stays selected and that nested records remain excluded.
- The default app build completed with no warnings or errors. Browser and live SQL Server checks were outside this demo page-state change.
