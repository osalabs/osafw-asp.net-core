# Match quoted names in Classic checkbox-list search

- Classic checkbox-list search matches the literal text of choice labels, including quotation marks. The existing case folding and list scope still apply, and filtering preserves checked choices and ordinary form state.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~ClassicCheckboxListSearchMatchesQuotedNamesLiterally'` reproduced a quoted search showing the unquoted choice (run `c5c592d9a8d64f47abd6ab84c004b2ed`). The same stock template and browser handler passed after the fix, including clear, unquoted, whitespace, and independent-list controls (run `fd7af05cbf40417eb6436ab3896e10f9`).
- The Classic `UsabilityBrowserTests` selection passed all 10 tests (run `aba0270a69984ebaab22df409817daaa`). The integrator reviewed the localized handler and offline Chromium results.
