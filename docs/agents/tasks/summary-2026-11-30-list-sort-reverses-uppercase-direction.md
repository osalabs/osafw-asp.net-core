# Reverse uppercase direction tokens in configured list sorting

- List sort reversal recognizes `DESC` in a configured `list_sortmap` regardless of capitalization. The query keeps the same column order and identifier quoting. A non-reversed map retains its existing output.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~osafw.Tests.FromUtilsTests.SqlOrderByQuotesAndInverts'` reproduced uppercase `DESC` remaining descending after reversal (run `ad820fb8cde04a36aaac8a2d84d5430d`). The exact SQL assertions then passed, including mixed direction tokens and the non-reversed case (run `de576c862bfb445585316832157d3cae`).
- The Fast selection for form utilities, `FwControllerBehaviorTests`, and `CalculatedDynamicListTests` passed all 34 tests (run `267f56f271544ea2ade2db31aa3e0839`). Verification used local query-generation and controller fixtures.
