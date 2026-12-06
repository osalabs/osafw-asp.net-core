# Use the configured model identity for batch record lookup

- `FwModel.multi()` builds the existing `IN` lookup against the model's configured `field_id`. Conventional `id` models continue to work, and an empty collection returns without querying the table.
- `pwsh -NoProfile -File scripts/test.ps1 -Profile Fast -Filter 'FullyQualifiedName~Multi_UsesTheConfiguredIdentityColumn'` reproduced an alternate-key lookup querying an absent `id` column (run `0237d92f03dc4bceb5cff261d8af84cd`, 1/2). Both standard and alternate identity cases passed afterward with a real disposable SQLite table (run `7bebc1c1a94c4173862227089153477f`).
- The Fast selection for `FwModelLookupTests`, `FwModelUserInputTests`, `FwModelDateTimeInputTests`, and `SQLiteDBTests` passed all 32 tests (run `e258be4d558c4da8b71f15d67578e605`). SQL Server execution was outside the test scope.
