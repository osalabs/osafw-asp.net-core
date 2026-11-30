# Name the date range filter controls

- Classic and Vue date range filters give the mode selector and both date inputs distinct accessible names. Each label uses the usual ParsePage translation syntax.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~DateRangeFilters_RenderAccessibleNames'` reproduced two missing-label failures in the stock templates (run `a140914a018e412090dc5412c989074a`). `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~ParsePageTests'` passed all 44 tests with zero build warnings or errors afterward (run `838178d122144001b9035b0b87068d25`).
- Local review verified the names in the rendered markup for both frontend paths, including the existing value and model bindings. Verification used ParsePage fixtures.
