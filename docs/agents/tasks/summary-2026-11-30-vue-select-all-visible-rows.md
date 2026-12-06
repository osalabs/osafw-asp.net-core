# Keep Vue Select All in sync with the visible checked rows

- The stock Vue list header checks Select All from the current page row IDs and their checked values.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~SelectAllReflectsOnlyCheckedVisibleRows'` reproduced Select All remaining checked after one row was unchecked (run `32e59d5633c54419ab44e90afa9f72e4`). The corrected test covers select-all, unchecking one row, and off-page selections with both incomplete and complete visible selections (run `46c34abee1d646c396848a340a01b93e`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 85 tests (run `400e078764aa456f88eb099901a531a6`). The integrator reviewed the localized display calculation and the offline Chromium results.
