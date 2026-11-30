# Keep zero bounds in classic numeric controls

- The classic Dynamic `number` template now renders a configured `min` or `max` of zero. ParsePage checks whether the config value is empty so an omitted bound still produces no attribute.
- The new regression exercises configured integer `min: 0` and string `max: "0"` through the controller and real ParsePage field template. `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~ClassicNumber_RendersConfiguredZeroBound'` reproduced both missing attributes before the fix (run `195cd4c1e9394d2abc2497c4897525b1`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~FwDynamicControllerTests|FullyQualifiedName~ParsePage'` passed all 62 tests with zero build warnings or errors (run `3fc34525fff041c3973bb21f937c05dc`). Local review inspected the stock field output and the omitted-bound check. This change affects rendered HTML and uses no configured database.
