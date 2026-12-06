# Give each Vue inline date selector an accessible name

- The inline date cell uses its column label plus a translated Day, Month, or Year label for each selector. The existing column name supplies a fallback when the label is empty.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~InlineDateComboGivesEachSelectADistinctAccessibleName'` reproduced the missing accessible Day name (run `45cc21d1c7944c02bacf67e2dd626e17`). The same browser test passed by finding all three selectors by their accessible names and checking their values (run `28286f31080046a3bb0c145c96c84477`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 85 tests (run `79386cd68dbb4034b6b3a02b48577035`). The integrator reviewed the localized markup and browser results.
