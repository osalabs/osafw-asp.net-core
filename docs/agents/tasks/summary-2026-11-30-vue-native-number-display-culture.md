# Vue number inputs with comma-decimal values

- The Vue record edit control displays an ungrouped comma-decimal string with a decimal point, preserving all digits. The original row string stays in the form until an input edit. The existing store sends a JSON number for an edit and an empty string for a clear. Numeric constraints, text, read-only output, list cells, and view controls retain their existing paths.
- The offline Chromium fixture opens the standard edit form and checks the actual store save payload. `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~NumberEditRendersCommaDecimalsWithoutChangingSaveValues'` reproduced a blank input on the baseline and passed after the fix. The browser test stubs the API and uses no configured database.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'TestCategory=VueBrowser'` passed all 85 tests in offline Chromium.
