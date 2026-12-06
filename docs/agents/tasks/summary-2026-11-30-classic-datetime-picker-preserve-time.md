# Keep the existing time when a Classic date-time picker changes the day

- The Classic date-time popup preserves the current time suffix when selecting another day. The normal change event observes the complete value. A blank date-time still uses the configured default, and date-only controls keep their existing format.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Browser -Filter 'FullyQualifiedName~ClassicDateTimePickerKeepsTimeWhenChoosingAnotherDay'` reproduced replacing the time in both 12-hour and 24-hour profiles (run `fdbff1ce09704d63bb6e37239e477d9f`, 0/2). Both cases later passed and checked original and manually entered times, the change event, and serialized form data (run `6514fea71ff54e65a6a60458aeb0a98e`).
- The Classic `UsabilityBrowserTests` selection passed all 11 tests (run `48e67afa75c9413ba5f8b429ab2cd608`). Verification used rendered stock templates and bundled picker assets in offline Chromium.
