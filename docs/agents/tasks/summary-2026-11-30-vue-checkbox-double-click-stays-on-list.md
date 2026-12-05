# Keep checkbox double-clicks on the Vue list

- Double-clicking a stock row-selection checkbox stays on the list. Single-click selection and the configured double-click action on a data cell still work.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~SelectionCheckboxDoubleClickStaysOnList'` reproduced the checkbox invoking view, edit, quick-edit, or a custom action (run `6a69011e37174cc081321cc7b2221493`, 0/4). All four modes passed after the fix (run `675373862b25489d9e8bbd450ac6035a`).
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 88 tests (run `781fafc5792c4aa3aa69ccee484e1284`). The integrator reviewed the localized event change and offline Chromium results.
