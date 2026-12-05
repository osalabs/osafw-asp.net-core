# Name the date range filter controls

- Classic and Vue date range filters give the mode selector and both date inputs distinct accessible names. Each label uses the usual ParsePage translation syntax.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~DateRangeFilters_RenderAccessibleNames'` reproduced two missing-label failures in the stock templates (run `a140914a018e412090dc5412c989074a`). `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~ParsePageTests'` passed all 44 tests with zero build warnings or errors afterward (run `838178d122144001b9035b0b87068d25`).
- Local review verified the names in the rendered markup for both frontend paths, including the existing value and model bindings. Verification used ParsePage fixtures.

## December 4 test and instruction follow-up

- The date-filter renders were run once (2/2, run 81b6d1531d6c43d18dcad47a8d5c7512). Their permanent assertions matched exact labels and attribute order. The template changes are unchanged from the verified renders.
- Removed the redundant direct file-render smoke test. The existing parse_pageTest covers file loading and relative includes and parse_stringTest covers interpolation. The default escaping assertion remains in parse_string_htmlescapeTest; parse_string_noescapeTest still covers the opt-out.
- AGENTS.md and the verification guide use one-off checks for routine template edits and retain tests for distinct regressions. The managed instruction pack is now 1.13.14.
- The remaining ParsePage and Dynamic controller selection passed 45/45 with zero build warnings or errors (run d121469c9dcd43e59c67f2c5ebdb1ccf). The agent instruction validator and Git whitespace check passed.
