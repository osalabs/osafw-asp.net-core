# Save a Vue inline cell once when Enter moves focus

- Enter still commits the current inline cell and moves focus to the next row when one exists. The cell suppresses the native change event that would repeat the same save on blur. Ordinary click-away saves and later edits still emit changes.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~InlineTextEnterSavesOnceAndMovesFocus'` reproduced two PATCHes for the first row (run `fee583ca36784c24823b8a9f83adb976`). The fixed test passed and verified next-row focus, ordinary click-away, a rejected last-row save retaining focus, and retry after a fresh edit (run `065ddc8315a24898ad3bd7336d8a7eea`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 85 tests (run `9459c300eb4a4a7abbef0c5f30661d47`). The browser fixture used offline Chromium and captured requests at the stock store API boundary.
